namespace DairyFarm.Api.Entities;

public class MilkStatement
{
    public long StatementId { get; set; }
    public int MemberId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }

    public decimal? MorningTotalLitres { get; set; }
    public decimal? EveningTotalLitres { get; set; }
    public decimal? TotalLitres { get; set; }

    public decimal? PrintedGrossAmount { get; set; }
    public decimal? CalculatedGrossAmount { get; set; }
    public decimal? PrintedTotalDeduction { get; set; }
    public decimal? PrintedNetAmount { get; set; }
    public decimal? CalculatedNetAmount { get; set; }
    public decimal? VarianceAmount { get; set; }

    public StatementStatus Status { get; set; } = StatementStatus.Uploaded;
    public string? OcrRawJson { get; set; }
    public DateTime? OcrProcessedAt { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public string? VerifiedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public byte[]? RowVersion { get; set; }

    public DairyMember? Member { get; set; }
    public ICollection<MilkStatementEntry> Entries { get; set; } = new List<MilkStatementEntry>();
    public ICollection<MilkStatementAdjustment> Adjustments { get; set; } = new List<MilkStatementAdjustment>();
    public ICollection<MilkStatementDocument> Documents { get; set; } = new List<MilkStatementDocument>();
    public ICollection<MilkStatementAuditLog> AuditLogs { get; set; } = new List<MilkStatementAuditLog>();
}
