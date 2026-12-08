using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;

namespace MDMS.Application.Billing;

/// <summary>
/// Pure, deterministic tariff calculation engine supporting the official progressive
/// 3-slab tariff and configurable fixed-rate alternative (M06.1).
/// </summary>
public sealed class TariffCalculator : ITariffCalculator
{
    public const decimal OfficialSlab1LimitKwh = 100m;
    public const decimal OfficialSlab2LimitKwh = 200m;
    public const decimal OfficialSlab1Rate = 3.50m;
    public const decimal OfficialSlab2Rate = 4.80m;
    public const decimal OfficialSlab3Rate = 6.00m;
    public const decimal OfficialFixedCharge = 50.00m;
    public const decimal OfficialTaxRate = 0.05m;
    public const decimal OfficialLateFee = 25.00m;
    public const decimal DefaultFixedTariffRate = 5.00m;

    public const decimal MaxConsumptionDecimal16Scale6 = 9_999_999_999.999999m;
    public const decimal MaxMonetaryDecimal12Scale2 = 9_999_999_999.99m;
    public const MidpointRounding RoundingPolicy = MidpointRounding.AwayFromZero;

    public static TariffConfigSnapshot CreateOfficialSlabDefault(decimal fixedTariffRate = DefaultFixedTariffRate) =>
        new(
            Mode: TariffMode.Slab,
            Slab1Rate: OfficialSlab1Rate,
            Slab2Rate: OfficialSlab2Rate,
            Slab3Rate: OfficialSlab3Rate,
            FixedCharge: OfficialFixedCharge,
            TaxRate: OfficialTaxRate,
            LateFee: OfficialLateFee,
            FixedTariffRatePerKwh: fixedTariffRate);

    public static TariffConfigSnapshot CreateFixedDefault(decimal fixedTariffRate = DefaultFixedTariffRate) =>
        new(
            Mode: TariffMode.Fixed,
            Slab1Rate: OfficialSlab1Rate,
            Slab2Rate: OfficialSlab2Rate,
            Slab3Rate: OfficialSlab3Rate,
            FixedCharge: 0m,
            TaxRate: 0m,
            LateFee: OfficialLateFee,
            FixedTariffRatePerKwh: fixedTariffRate);

    public TariffCalculationResult Calculate(decimal units, TariffConfigSnapshot config)
    {
        var breakdown = CalculateBreakdown(units, config, applyLateFee: false);

        return new TariffCalculationResult(
            Mode: breakdown.Mode,
            Units: breakdown.Units,
            EnergyCharge: breakdown.EnergyCharge,
            FixedCharge: breakdown.FixedCharge,
            TaxAmount: breakdown.TaxAmount,
            TotalAmount: breakdown.InitialTotal);
    }

    public TariffBreakdownResult CalculateBreakdown(
        decimal units,
        TariffConfigSnapshot config,
        bool applyLateFee = false)
    {
        ArgumentNullException.ThrowIfNull(config);
        ValidateInputs(units, config);

        var normalizedLateFee = Round2(config.LateFee);
        var appliedLateFee = applyLateFee ? normalizedLateFee : 0.00m;

        if (config.Mode == TariffMode.Fixed)
        {
            var fixedModeEnergyCharge = Round2(units * config.FixedTariffRatePerKwh);
            EnsureWithinMonetaryPrecision(fixedModeEnergyCharge, nameof(fixedModeEnergyCharge));
            EnsureWithinMonetaryPrecision(fixedModeEnergyCharge + normalizedLateFee, "TotalWithLateFee");

            return new TariffBreakdownResult(
                Mode: TariffMode.Fixed,
                Units: units,
                Slab1Units: 0m,
                Slab1Amount: 0.00m,
                Slab2Units: 0m,
                Slab2Amount: 0.00m,
                Slab3Units: 0m,
                Slab3Amount: 0.00m,
                EnergyCharge: fixedModeEnergyCharge,
                FixedCharge: 0.00m,
                TaxAmount: 0.00m,
                InitialTotal: fixedModeEnergyCharge,
                LateFee: appliedLateFee,
                TotalWithLateFee: Round2(fixedModeEnergyCharge + appliedLateFee));
        }

        if (config.Mode == TariffMode.Slab)
        {
            var slab1Units = Math.Min(units, OfficialSlab1LimitKwh);
            var slab2Units = Math.Min(Math.Max(units - OfficialSlab1LimitKwh, 0m), OfficialSlab2LimitKwh - OfficialSlab1LimitKwh);
            var slab3Units = Math.Max(units - OfficialSlab2LimitKwh, 0m);

            var slab1Raw = slab1Units * config.Slab1Rate;
            var slab2Raw = slab2Units * config.Slab2Rate;
            var slab3Raw = slab3Units * config.Slab3Rate;

            var slab1Amount = Round2(slab1Raw);
            var slab2Amount = Round2(slab2Raw);
            var slab3Amount = Round2(slab3Raw);
            var energyCharge = Round2(slab1Raw + slab2Raw + slab3Raw);
            var fixedCharge = Round2(config.FixedCharge);
            var taxAmount = Round2((energyCharge + fixedCharge) * config.TaxRate);
            var initialTotal = Round2(energyCharge + fixedCharge + taxAmount);

            EnsureWithinMonetaryPrecision(energyCharge, nameof(energyCharge));
            EnsureWithinMonetaryPrecision(fixedCharge, nameof(fixedCharge));
            EnsureWithinMonetaryPrecision(taxAmount, nameof(taxAmount));
            EnsureWithinMonetaryPrecision(initialTotal, nameof(initialTotal));
            EnsureWithinMonetaryPrecision(initialTotal + normalizedLateFee, "TotalWithLateFee");

            return new TariffBreakdownResult(
                Mode: TariffMode.Slab,
                Units: units,
                Slab1Units: slab1Units,
                Slab1Amount: slab1Amount,
                Slab2Units: slab2Units,
                Slab2Amount: slab2Amount,
                Slab3Units: slab3Units,
                Slab3Amount: slab3Amount,
                EnergyCharge: energyCharge,
                FixedCharge: fixedCharge,
                TaxAmount: taxAmount,
                InitialTotal: initialTotal,
                LateFee: appliedLateFee,
                TotalWithLateFee: Round2(initialTotal + appliedLateFee));
        }

        throw new ArgumentOutOfRangeException(nameof(config), config.Mode, $"Unsupported tariff mode '{config.Mode}'.");
    }

    public static decimal Round2(decimal value) =>
        Math.Round(value, 2, RoundingPolicy);

    private static void ValidateInputs(decimal units, TariffConfigSnapshot config)
    {
        if (units < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(units), units, "Consumption units cannot be negative.");
        }

        if (units > MaxConsumptionDecimal16Scale6)
        {
            throw new ArgumentOutOfRangeException(nameof(units), units, "Consumption units exceed decimal(16,6) precision.");
        }

        if (config.LateFee < 0m || config.LateFee > MaxMonetaryDecimal12Scale2)
        {
            throw new ArgumentOutOfRangeException(nameof(config), config.LateFee, "LateFee must be non-negative and within decimal(12,2) precision.");
        }

        if (config.Mode == TariffMode.Fixed)
        {
            if (config.FixedTariffRatePerKwh <= 0m || config.FixedTariffRatePerKwh > MaxMonetaryDecimal12Scale2)
            {
                throw new ArgumentOutOfRangeException(nameof(config), config.FixedTariffRatePerKwh, "FixedTariffRatePerKwh must be greater than zero and within supported precision.");
            }
        }
        else if (config.Mode == TariffMode.Slab)
        {
            if (config.Slab1Rate < 0m || config.Slab1Rate > MaxMonetaryDecimal12Scale2 ||
                config.Slab2Rate < 0m || config.Slab2Rate > MaxMonetaryDecimal12Scale2 ||
                config.Slab3Rate < 0m || config.Slab3Rate > MaxMonetaryDecimal12Scale2)
            {
                throw new ArgumentOutOfRangeException(nameof(config), "Slab rates must be non-negative and within supported precision.");
            }

            if (config.FixedCharge < 0m || config.FixedCharge > MaxMonetaryDecimal12Scale2)
            {
                throw new ArgumentOutOfRangeException(nameof(config), config.FixedCharge, "FixedCharge must be non-negative and within supported precision.");
            }

            if (config.TaxRate < 0m || config.TaxRate > 1m)
            {
                throw new ArgumentOutOfRangeException(nameof(config), config.TaxRate, "TaxRate must be between 0 and 1.");
            }
        }
    }

    private static void EnsureWithinMonetaryPrecision(decimal amount, string fieldName)
    {
        if (amount > MaxMonetaryDecimal12Scale2)
        {
            throw new ArgumentOutOfRangeException(fieldName, amount, $"{fieldName} exceeds decimal(12,2) precision.");
        }
    }
}
