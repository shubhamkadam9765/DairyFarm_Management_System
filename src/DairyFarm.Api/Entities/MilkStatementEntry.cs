namespace DairyFarm.Api.Entities;

public class MilkStatementEntry
{
    public long EntryId { get; set; }
    public long StatementId { get; set; }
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

    public decimal? TotalLitres { get; set; }
    public decimal? TotalAmount { get; set; }

    public MilkStatement? Statement { get; set; }
}
