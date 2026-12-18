namespace DairyFarm.Api.Entities;

public class MonthlyProfitLoss
{
    public long MonthlyProfitLossId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public decimal MilkIncome { get; set; }
    public decimal AnimalSaleIncome { get; set; }
    public decimal FeedExpense { get; set; }
    public decimal VeterinaryExpense { get; set; }
    public decimal OtherExpense { get; set; }
    public decimal AnimalPurchaseExpense { get; set; }
    public decimal NetMilkProfit { get; set; }
    public decimal TotalIncome { get; set; }
    public decimal TotalExpenses { get; set; }
    public decimal OverallProfitOrLoss { get; set; }
    public string? Notes { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
