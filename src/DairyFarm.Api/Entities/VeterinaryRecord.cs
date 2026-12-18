namespace DairyFarm.Api.Entities;

public class VeterinaryRecord
{
    public long VeterinaryRecordId { get; set; }
    public int AnimalId { get; set; }
    public DateOnly TreatmentDate { get; set; }
    public string? DoctorName { get; set; }
    public string? Diagnosis { get; set; }
    public string? MedicineDetails { get; set; }
    public decimal MedicineCost { get; set; }
    public decimal DoctorFee { get; set; }
    public decimal TotalCost { get; set; }
    public string? Notes { get; set; }
    public Animal? Animal { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
