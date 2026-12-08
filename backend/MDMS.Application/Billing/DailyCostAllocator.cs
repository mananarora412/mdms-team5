using MDMS.Application.DTOs;

namespace MDMS.Application.Billing;

/// <summary>
/// Deterministic daily cost allocation using monthly-level tariff results and
/// largest-remainder (Hamilton) paise allocation so daily costs are always non-negative
/// and reconcile exactly with the monthly pre-late-fee total (M06.1).
/// </summary>
public static class DailyCostAllocator
{
    private const decimal ConsumptionTolerance = 0.000001m;

    public static DailyCostAllocationResult Allocate(
        IReadOnlyList<DailyConsumptionSummary> days,
        TariffCalculationResult tariffResult,
        decimal lateFee = 0m)
    {
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(tariffResult);

        if (days.Count == 0)
        {
            throw new ArgumentException("At least one daily summary is required for daily cost allocation.", nameof(days));
        }

        if (lateFee < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(lateFee), lateFee, "LateFee cannot be negative.");
        }

        var sumConsumption = 0m;
        foreach (var day in days)
        {
            if (day.Consumption < 0m)
            {
                throw new ArgumentOutOfRangeException(nameof(days), day.Consumption, $"Daily consumption on {day.ReadingDate:yyyy-MM-dd} cannot be negative.");
            }

            sumConsumption += day.Consumption;
        }

        if (Math.Abs(sumConsumption - tariffResult.Units) > ConsumptionTolerance)
        {
            throw new ArgumentException(
                $"Sum of daily consumption ({sumConsumption}) does not match monthly tariff units ({tariffResult.Units}).",
                nameof(days));
        }

        var ordered = days
            .Select((d, idx) => (Day: d, OriginalIndex: idx))
            .ToList();

        var weights = new decimal[ordered.Count];
        if (sumConsumption > 0m)
        {
            for (var i = 0; i < ordered.Count; i++)
            {
                weights[i] = ordered[i].Day.Consumption / sumConsumption;
            }
        }
        else
        {
            var equalWeight = 1m / ordered.Count;
            for (var i = 0; i < ordered.Count; i++)
            {
                weights[i] = equalWeight;
            }
        }

        var energyPaise = AllocatePaise(tariffResult.EnergyCharge, weights, ordered);
        var fixedAndTaxTotal = TariffCalculator.Round2(tariffResult.FixedCharge + tariffResult.TaxAmount);
        var fixedAndTaxPaise = AllocatePaise(fixedAndTaxTotal, weights, ordered);

        var items = new DailyCostAllocationItem[ordered.Count];
        for (var i = 0; i < ordered.Count; i++)
        {
            var day = ordered[i].Day;
            var energyCost = energyPaise[i] / 100m;
            var fixedAndTaxCost = fixedAndTaxPaise[i] / 100m;
            items[i] = new DailyCostAllocationItem(
                ReadingDate: day.ReadingDate,
                Consumption: day.Consumption,
                MeterReading: day.ClosingMeterReading,
                EnergyCost: energyCost,
                FixedAndTaxCost: fixedAndTaxCost,
                Cost: energyCost + fixedAndTaxCost);
        }

        var normalizedLateFee = TariffCalculator.Round2(lateFee);
        var preLateTotal = tariffResult.TotalAmount;
        var totalWithLateFee = TariffCalculator.Round2(preLateTotal + normalizedLateFee);

        return new DailyCostAllocationResult(
            TotalConsumption: sumConsumption,
            EnergyCharge: tariffResult.EnergyCharge,
            FixedCharge: tariffResult.FixedCharge,
            TaxAmount: tariffResult.TaxAmount,
            PreLateTotal: preLateTotal,
            LateFee: normalizedLateFee,
            TotalWithLateFee: totalWithLateFee,
            Days: items);
    }

    private static long[] AllocatePaise(
        decimal totalAmount,
        decimal[] weights,
        List<(DailyConsumptionSummary Day, int OriginalIndex)> ordered)
    {
        var count = ordered.Count;
        var result = new long[count];
        var totalPaise = (long)Math.Round(totalAmount * 100m, 0, TariffCalculator.RoundingPolicy);
        if (totalPaise == 0)
        {
            return result;
        }

        var remainders = new (int Index, decimal Remainder, DateOnly ReadingDate)[count];
        long allocated = 0;

        for (var i = 0; i < count; i++)
        {
            var exact = totalPaise * weights[i];
            var floor = (long)Math.Floor(exact);
            result[i] = floor;
            allocated += floor;
            remainders[i] = (i, exact - floor, ordered[i].Day.ReadingDate);
        }

        var remainingPaise = totalPaise - allocated;
        if (remainingPaise > 0)
        {
            // Deterministic tie-breaker: largest fractional remainder, then latest ReadingDate, then highest index.
            Array.Sort(remainders, static (a, b) =>
            {
                var remCmp = b.Remainder.CompareTo(a.Remainder);
                if (remCmp != 0)
                {
                    return remCmp;
                }

                var dateCmp = b.ReadingDate.CompareTo(a.ReadingDate);
                if (dateCmp != 0)
                {
                    return dateCmp;
                }

                return b.Index.CompareTo(a.Index);
            });

            for (var i = 0; i < remainingPaise; i++)
            {
                result[remainders[i].Index]++;
            }
        }

        return result;
    }
}
