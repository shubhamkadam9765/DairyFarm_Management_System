namespace DairyFarm.Api.Entities;

public class DairyMember
{
    public int MemberId { get; set; }
    public string AccountNumber { get; set; } = "";
    public string MemberName { get; set; } = "";
    public string? BillType { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<MilkStatement> Statements { get; set; } = new List<MilkStatement>();
}
