namespace DairyFarm.Api.Entities;

public class OtherExpense
{
    public long OtherExpenseId { get; set; }
    public DateOnly ExpenseDate { get; set; }
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
