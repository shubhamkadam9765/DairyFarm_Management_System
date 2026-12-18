using System.ComponentModel.DataAnnotations;

namespace DairyFarm.Api.Dtos;

public class CreateMemberRequest
{
    [Required, MaxLength(30)] public string AccountNumber { get; set; } = "";
    [Required, MaxLength(150)] public string MemberName { get; set; } = "";
    [MaxLength(30)] public string? BillType { get; set; }
}

public class ReviewStatementRequest
{
    public List<ReviewEntryDto> Entries { get; set; } = new();
    public List<ReviewAdjustmentDto> Adjustments { get; set; } = new();
    public decimal? PrintedGrossAmount { get; set; }
    public decimal? PrintedTotalDeduction { get; set; }
    public decimal? PrintedNetAmount { get; set; }
}

public class ReviewEntryDto
{
    public DateOnly CollectionDate { get; set; }
    public decimal? MorningLitres { get; set; }
    public decimal? MorningFat { get; set; }
    public decimal? MorningSnf { get; set; }
    public decimal? MorningRate { get; set; }
    public decimal? MorningAmount { get; set; }
    public decimal? EveningLitres { get; set; }
    public decimal? EveningFat { get; set; }
    public decimal? EveningSnf { get; set; }
    public decimal? EveningRate { get; set; }
    public decimal? EveningAmount { get; set; }
}

public class ReviewAdjustmentDto
{
    public string? LineCode { get; set; }
    [Required] public string PrintedLabel { get; set; } = "";
    public decimal Amount { get; set; }
    public string LineGroup { get; set; } = "Unknown";
    public bool AffectsNetPayment { get; set; }
}

public class VerifyStatementRequest
{
    [Required] public string VerifiedBy { get; set; } = "";
    public bool ConfirmPrintedFigures { get; set; }
}

public class CalculationResultDto
{
    public decimal MorningTotalLitres { get; set; }
    public decimal EveningTotalLitres { get; set; }
    public decimal TotalLitres { get; set; }
    public decimal CalculatedGrossAmount { get; set; }
    public decimal? CalculatedNetAmount { get; set; }
    public decimal? GrossVariance { get; set; }
    public decimal? NetVariance { get; set; }
    public List<string> Warnings { get; set; } = new();
}

public class ParsedMilkStatementDto
{
    public List<ReviewEntryDto> Entries { get; set; } = new();
    public decimal? PrintedGrossAmount { get; set; }
    public decimal? PrintedTotalDeduction { get; set; }
    public decimal? PrintedNetAmount { get; set; }
    public int FilledCells { get; set; }
    public int TotalCells { get; set; }
    public List<string> Warnings { get; set; } = new();
}
