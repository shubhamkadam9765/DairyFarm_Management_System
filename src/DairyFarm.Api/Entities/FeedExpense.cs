namespace DairyFarm.Api.Entities;

public class FeedExpense
{
    public long FeedExpenseId { get; set; }
    public DateOnly ExpenseDate { get; set; }
    public string FeedName { get; set; } = "";
    public decimal QuantityKg { get; set; }
    public decimal PricePerKg { get; set; }
    public decimal TotalCost { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
