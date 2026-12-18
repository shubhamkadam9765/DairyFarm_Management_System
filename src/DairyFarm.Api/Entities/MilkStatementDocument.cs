namespace DairyFarm.Api.Entities;

public class MilkStatementDocument
{
    public long DocumentId { get; set; }
    public long StatementId { get; set; }
    public string OriginalFileName { get; set; } = "";
    public string StoredFilePath { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long FileSize { get; set; }
    public string? FileHash { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

    public MilkStatement? Statement { get; set; }
}
