using MDMS.Application.Billing;
using MDMS.Application.DTOs;

namespace MDMS.Tests;

public sealed class M06TariffAndBillingUnitTests
{
    private readonly TariffCalculator _calculator = new();

    [Fact]
    public void SlabTariff_Official256KwhExample_MatchesExactSpecification()
    {
        var config = TariffCalculator.CreateOfficialSlabDefault();

        var withoutLateFee = _calculator.CalculateBreakdown(256m, config, applyLateFee: false);
        Assert.Equal(TariffMode.Slab, withoutLateFee.Mode);
        Assert.Equal(256m, withoutLateFee.Units);
        Assert.Equal(100m, withoutLateFee.Slab1Units);
        Assert.Equal(350.00m, withoutLateFee.Slab1Amount);
        Assert.Equal(100m, withoutLateFee.Slab2Units);
        Assert.Equal(480.00m, withoutLateFee.Slab2Amount);
        Assert.Equal(56m, withoutLateFee.Slab3Units);
        Assert.Equal(336.00m, withoutLateFee.Slab3Amount);
        Assert.Equal(1166.00m, withoutLateFee.EnergyCharge);
        Assert.Equal(50.00m, withoutLateFee.FixedCharge);
        Assert.Equal(60.80m, withoutLateFee.TaxAmount);
        Assert.Equal(1276.80m, withoutLateFee.InitialTotal);
        Assert.Equal(0.00m, withoutLateFee.LateFee);
        Assert.Equal(1276.80m, withoutLateFee.TotalWithLateFee);

        var withLateFee = _calculator.CalculateBreakdown(256m, config, applyLateFee: true);
        Assert.Equal(25.00m, withLateFee.LateFee);
        Assert.Equal(1301.80m, withLateFee.TotalWithLateFee);

        var interfaceResult = _calculator.Calculate(256m, config);
        Assert.Equal(1166.00m, interfaceResult.EnergyCharge);
        Assert.Equal(50.00m, interfaceResult.FixedCharge);
        Assert.Equal(60.80m, interfaceResult.TaxAmount);
        Assert.Equal(1276.80m, interfaceResult.TotalAmount);
    }

    [Theory]
    [InlineData(0, 0.00, 50.00, 2.50, 52.50)]
    [InlineData(45, 157.50, 50.00, 10.38, 217.88)]
    [InlineData(100, 350.00, 50.00, 20.00, 420.00)]
    [InlineData(150, 590.00, 50.00, 32.00, 672.00)]
    [InlineData(200, 830.00, 50.00, 44.00, 924.00)]
    [InlineData(256, 1166.00, 50.00, 60.80, 1276.80)]
    public void SlabTariff_BoundaryAndRangeCases_ReconcileExactly(
        decimal units,
        decimal expectedEnergy,
        decimal expectedFixed,
        decimal expectedTax,
        decimal expectedTotal)
    {
        var config = TariffCalculator.CreateOfficialSlabDefault();

        var result = _calculator.Calculate(units, config);

        Assert.Equal(expectedEnergy, result.EnergyCharge);
        Assert.Equal(expectedFixed, result.FixedCharge);
        Assert.Equal(expectedTax, result.TaxAmount);
        Assert.Equal(expectedTotal, result.TotalAmount);
        Assert.Equal(result.TotalAmount, result.EnergyCharge + result.FixedCharge + result.TaxAmount);
    }

    [Fact]
    public void SlabTariff_FractionalSixDecimalConsumption_PreservesPrecisionAndMidpointAwayFromZero()
    {
        var config = TariffCalculator.CreateOfficialSlabDefault();

        // 0.001429 * 3.50 = 0.0050015 -> rounds to 0.01 AwayFromZero
        // 100.123456: 100 * 3.50 (350.00) + 0.123456 * 4.80 (0.5925888) = 350.5925888 -> 350.59
        var result = _calculator.Calculate(100.123456m, config);
        Assert.Equal(350.59m, result.EnergyCharge);
        Assert.Equal(50.00m, result.FixedCharge);
        // (350.59 + 50.00) * 0.05 = 20.0295 -> 20.03
        Assert.Equal(20.03m, result.TaxAmount);
        Assert.Equal(420.62m, result.TotalAmount);
        Assert.Equal(result.TotalAmount, result.EnergyCharge + result.FixedCharge + result.TaxAmount);

        // Exact .005 midpoint test: 10.005 kWh at fixed 1.00/kWh -> 10.01 (AwayFromZero)
        var midpointFixed = _calculator.Calculate(10.005m, TariffCalculator.CreateFixedDefault(1.00m));
        Assert.Equal(10.01m, midpointFixed.EnergyCharge);
    }

    [Fact]
    public void FixedTariff_CalculatesWithoutSlabFixedOrTax_AndSupportsSeparateLateFee()
    {
        var defaultFixed = TariffCalculator.CreateFixedDefault();
        var resDefault = _calculator.CalculateBreakdown(256m, defaultFixed, applyLateFee: true);

        Assert.Equal(TariffMode.Fixed, resDefault.Mode);
        Assert.Equal(1280.00m, resDefault.EnergyCharge);
        Assert.Equal(0.00m, resDefault.FixedCharge);
        Assert.Equal(0.00m, resDefault.TaxAmount);
        Assert.Equal(1280.00m, resDefault.InitialTotal);
        Assert.Equal(25.00m, resDefault.LateFee);
        Assert.Equal(1305.00m, resDefault.TotalWithLateFee);

        var zeroFixed = _calculator.Calculate(0m, TariffCalculator.CreateFixedDefault(6.25m));
        Assert.Equal(0.00m, zeroFixed.TotalAmount);
    }

    [Fact]
    public void TariffCalculator_RejectsNegativeUnitsOverflowAndInvalidConfig()
    {
        var slab = TariffCalculator.CreateOfficialSlabDefault();

        Assert.Throws<ArgumentOutOfRangeException>(() => _calculator.Calculate(-0.000001m, slab));
        Assert.Throws<ArgumentOutOfRangeException>(() => _calculator.Calculate(10_000_000_000m, slab));
        Assert.Throws<ArgumentOutOfRangeException>(() => _calculator.Calculate(10m, TariffCalculator.CreateFixedDefault(0m)));
        Assert.Throws<ArgumentOutOfRangeException>(() => _calculator.Calculate(10m, TariffCalculator.CreateFixedDefault(-1m)));
        Assert.Throws<ArgumentOutOfRangeException>(() => _calculator.Calculate(10m, slab with { Slab1Rate = -0.1m }));
        Assert.Throws<ArgumentOutOfRangeException>(() => _calculator.Calculate(10m, slab with { TaxRate = 1.5m }));
        Assert.Throws<ArgumentOutOfRangeException>(() => _calculator.Calculate(10m, slab with { LateFee = -5m }));
    }

    [Fact]
    public void TariffSnapshotDocument_SerializesAndRoundTripsBothCurrentAndLegacyPayloads()
    {
        var slab = TariffCalculator.CreateOfficialSlabDefault(fixedTariffRate: 5.50m);
        var json = TariffSnapshotDocument.Serialize(slab, "INR");
        var parsed = TariffSnapshotDocument.Deserialize(json);

        Assert.Equal("Slab", parsed.Mode);
        Assert.Equal("INR", parsed.Currency);
        Assert.Equal(100m, parsed.Slab1LimitKwh);
        Assert.Equal(200m, parsed.Slab2LimitKwh);
        Assert.Equal(slab, parsed.ToSnapshot());

        const string legacySeedJson = """{"mode":"Fixed","fixedRatePerKwh":5.00,"lateFee":25.00}""";
        var parsedLegacy = TariffSnapshotDocument.Deserialize(legacySeedJson);
        Assert.Equal("Fixed", parsedLegacy.Mode);
        Assert.Equal("INR", parsedLegacy.Currency);
        Assert.Equal(5.00m, parsedLegacy.FixedRatePerKwh);
        Assert.Equal(25.00m, parsedLegacy.LateFee);
    }

    [Fact]
    public void BillingPeriodHelper_HandlesMonthYearLeapAndBusinessTimezoneTransitions()
    {
        var ist = BillingPeriodHelper.DefaultIstTimeZone;

        // Leap year February 2024 (29 days)
        var febLeap = BillingPeriodHelper.GetPeriod(new DateOnly(2024, 2, 1), ist);
        Assert.Equal(new DateOnly(2024, 2, 29), febLeap.PeriodEndDate);
        Assert.Equal(new DateOnly(2024, 3, 1), febLeap.ScheduledGenerationDate);
        Assert.Equal(new DateOnly(2024, 3, 12), febLeap.DueDate);
        Assert.Equal(new DateTime(2024, 1, 31, 18, 30, 0, DateTimeKind.Utc), febLeap.PeriodStartUtc);
        Assert.Equal(new DateTime(2024, 2, 29, 18, 30, 0, DateTimeKind.Utc), febLeap.PeriodEndExclusiveUtc);

        // Non-leap February 2026 (28 days)
        var febNonLeap = BillingPeriodHelper.GetPeriod("2026-02", ist);
        Assert.Equal(new DateOnly(2026, 2, 28), febNonLeap.PeriodEndDate);
        Assert.Equal(new DateOnly(2026, 3, 12), febNonLeap.DueDate);

        // December to January year transition
        var dec = BillingPeriodHelper.GetPeriod("2025-12", ist);
        Assert.Equal(new DateOnly(2025, 12, 1), dec.PeriodStartDate);
        Assert.Equal(new DateOnly(2025, 12, 31), dec.PeriodEndDate);
        Assert.Equal(new DateOnly(2026, 1, 1), dec.ScheduledGenerationDate);
        Assert.Equal(new DateOnly(2026, 1, 12), dec.DueDate);
        Assert.Equal(new DateTime(2025, 11, 30, 18, 30, 0, DateTimeKind.Utc), dec.PeriodStartUtc);
        Assert.Equal(new DateTime(2025, 12, 31, 18, 30, 0, DateTimeKind.Utc), dec.PeriodEndExclusiveUtc);
    }

    [Fact]
    public void DailyCostAllocator_ReconcilesExactlyAcrossSlabsResidualsAndZeroConsumptionPeriods()
    {
        var config = TariffCalculator.CreateOfficialSlabDefault();

        // 30 days with 8.533333 kWh/day => 255.999990 kWh total (crosses all 3 slabs at monthly level)
        var days = Enumerable.Range(1, 30)
            .Select(d => new DailyConsumptionSummary(
                new DateOnly(2026, 11, d),
                8.533333m,
                1000m + d * 8.533333m,
                true,
                1))
            .ToList();
        var monthlyTotal = days.Sum(d => d.Consumption);
        var tariffResult = _calculator.Calculate(monthlyTotal, config);

        var allocation = DailyCostAllocator.Allocate(days, tariffResult, config.LateFee);

        Assert.Equal(tariffResult.TotalAmount, allocation.PreLateTotal);
        Assert.Equal(config.LateFee, allocation.LateFee);
        Assert.Equal(tariffResult.TotalAmount + config.LateFee, allocation.TotalWithLateFee);
        Assert.Equal(allocation.PreLateTotal, allocation.Days.Sum(d => d.Cost));
        Assert.Equal(allocation.EnergyCharge, allocation.Days.Sum(d => d.EnergyCost));
        Assert.Equal(allocation.FixedCharge + allocation.TaxAmount, allocation.Days.Sum(d => d.FixedAndTaxCost));
        Assert.All(allocation.Days, d => Assert.True(d.Cost >= 0m));

        // Zero-consumption period in Slab mode (FixedCharge 50.00 + Tax 2.50 = 52.50 across 30 days)
        var zeroDays = Enumerable.Range(1, 30)
            .Select(d => new DailyConsumptionSummary(new DateOnly(2026, 11, d), 0m, 1000m, true, 1))
            .ToList();
        var zeroTariff = _calculator.Calculate(0m, config);
        var zeroAllocation = DailyCostAllocator.Allocate(zeroDays, zeroTariff, lateFee: 0m);

        Assert.Equal(52.50m, zeroAllocation.PreLateTotal);
        Assert.Equal(52.50m, zeroAllocation.Days.Sum(d => d.Cost));
        Assert.All(zeroAllocation.Days, d => Assert.Equal(1.75m, d.Cost));
    }

    [Fact]
    public void DailyCostAllocator_ZeroConsumptionDayInsideActiveMonth_GetsZeroWithoutNegativeRemainder()
    {
        var config = TariffCalculator.CreateOfficialSlabDefault();
        var days = new List<DailyConsumptionSummary>
        {
            new(new DateOnly(2026, 11, 1), 33.333333m, 1033.333333m, true, 1),
            new(new DateOnly(2026, 11, 2), 33.333333m, 1066.666666m, true, 1),
            new(new DateOnly(2026, 11, 3), 33.333334m, 1100.000000m, true, 1),
            new(new DateOnly(2026, 11, 4), 0m, 1100.000000m, false, 0)
        };

        var tariff = _calculator.Calculate(days.Sum(d => d.Consumption), config);
        var allocation = DailyCostAllocator.Allocate(days, tariff, lateFee: 25m);

        Assert.Equal(0.00m, allocation.Days[3].Cost);
        Assert.Equal(tariff.TotalAmount, allocation.Days.Sum(d => d.Cost));
        Assert.Equal(tariff.TotalAmount + 25.00m, allocation.TotalWithLateFee);
    }
}
