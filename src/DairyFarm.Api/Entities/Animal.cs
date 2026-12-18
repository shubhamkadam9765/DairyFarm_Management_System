namespace DairyFarm.Api.Entities;

public class Animal
{
    public int AnimalId { get; set; }
    public string AnimalCode { get; set; } = "";
    public string Name { get; set; } = "";
    public string AnimalType { get; set; } = "Cow"; // Cow, Buffalo, Calf
    public string AcquisitionType { get; set; } = "NewPurchase"; // NewPurchase, Previous
    public string? Breed { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public DateOnly? PurchaseDate { get; set; }
    public decimal? PurchasePrice { get; set; }
    public string Status { get; set; } = "Active"; // Active, Sold, Dead
    public DateOnly? ExitDate { get; set; }
    public decimal? SalePrice { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
