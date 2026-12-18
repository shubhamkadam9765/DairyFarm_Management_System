namespace DairyFarm.Api.Entities;

public class MilkStatementAuditLog
{
    public long AuditId { get; set; }
    public long StatementId { get; set; }
    public string Action { get; set; } = "";
    public string? FieldName { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string ChangedBy { get; set; } = "system";
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;

    public MilkStatement? Statement { get; set; }
}
