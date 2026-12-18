using DairyFarm.Api.Entities;
using DairyFarm.Api.Dtos;

namespace DairyFarm.Api.Services;

public interface IMilkStatementCalculator
{
    CalculationResultDto Calculate(MilkStatement statement);
}

public class MilkStatementCalculator : IMilkStatementCalculator
{
    public CalculationResultDto Calculate(MilkStatement statement)
    {
        var rows = statement.Entries.ToList();
        var morningLitres = rows.Sum(x => x.MorningLitres ?? 0m);
        var eveningLitres = rows.Sum(x => x.EveningLitres ?? 0m);
        var gross = rows.Sum(x => (x.MorningAmount ?? 0m) + (x.EveningAmount ?? 0m));

        // Net is calculated only from adjustments explicitly marked as affecting payment.
        var deductions = statement.Adjustments
            .Where(x => x.AffectsNetPayment)
            .Sum(x => x.Amount);

        var result = new CalculationResultDto
        {
            MorningTotalLitres = morningLitres,
            EveningTotalLitres = eveningLitres,
            TotalLitres = morningLitres + eveningLitres,
            CalculatedGrossAmount = gross
        };

        if (statement.PrintedTotalDeduction.HasValue)
            result.CalculatedNetAmount = gross - deductions;

        if (statement.PrintedGrossAmount.HasValue)
            result.GrossVariance = gross - statement.PrintedGrossAmount.Value;

        if (statement.PrintedNetAmount.HasValue && result.CalculatedNetAmount.HasValue)
            result.NetVariance = result.CalculatedNetAmount.Value - statement.PrintedNetAmount.Value;

        if (rows.Count != statement.EndDate.DayNumber - statement.StartDate.DayNumber + 1)
            result.Warnings.Add("The number of daily entries does not match the statement date range.");

        if (result.GrossVariance.HasValue && result.GrossVariance.Value != 0m)
            result.Warnings.Add("Calculated gross amount differs from the printed gross amount.");

        if (result.NetVariance.HasValue && result.NetVariance.Value != 0m)
            result.Warnings.Add("Calculated net amount differs from the printed net amount.");

        return result;
    }
}
