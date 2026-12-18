namespace DairyFarm.Api.Entities;

public class BreedingRecord
{
    public long BreedingRecordId { get; set; }
    public int AnimalId { get; set; }
    public DateOnly AiDate { get; set; }
    public string? SemenCompany { get; set; }
    public string? BullId { get; set; }
    public string? SemenBatchNumber { get; set; }
    public bool? IsPregnant { get; set; }
    public DateOnly? PregnancyConfirmedDate { get; set; }
    public DateOnly? ExpectedCalvingDate { get; set; }
    public DateOnly? ActualCalvingDate { get; set; }
    public string? CalvingNotes { get; set; }
    public Animal? Animal { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
