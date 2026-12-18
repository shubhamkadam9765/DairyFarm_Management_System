namespace DairyFarm.Api.Entities;

public class MilkStatementAdjustment
{
    public long AdjustmentId { get; set; }
    public long StatementId { get; set; }
    public string? LineCode { get; set; }
    public string PrintedLabel { get; set; } = "";
    public decimal Amount { get; set; }
    public AdjustmentGroup LineGroup { get; set; } = AdjustmentGroup.Unknown;
    public bool AffectsNetPayment { get; set; }

    public MilkStatement? Statement { get; set; }
}
