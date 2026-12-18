using DairyFarm.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace DairyFarm.Api.Data;

public class DairyDbContext(DbContextOptions<DairyDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<DairyMember> DairyMembers => Set<DairyMember>();
    public DbSet<Animal> Animals => Set<Animal>();
    public DbSet<FeedExpense> FeedExpenses => Set<FeedExpense>();
    public DbSet<VeterinaryRecord> VeterinaryRecords => Set<VeterinaryRecord>();
    public DbSet<BreedingRecord> BreedingRecords => Set<BreedingRecord>();
    public DbSet<OtherExpense> OtherExpenses => Set<OtherExpense>();
    public DbSet<MonthlyProfitLoss> MonthlyProfitLosses => Set<MonthlyProfitLoss>();
    public DbSet<MilkStatement> MilkStatements => Set<MilkStatement>();
    public DbSet<MilkStatementEntry> MilkStatementEntries => Set<MilkStatementEntry>();
    public DbSet<MilkStatementAdjustment> MilkStatementAdjustments => Set<MilkStatementAdjustment>();
    public DbSet<MilkStatementDocument> MilkStatementDocuments => Set<MilkStatementDocument>();
    public DbSet<MilkStatementAuditLog> MilkStatementAuditLogs => Set<MilkStatementAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUser>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasIndex(x => x.Username).IsUnique();
            e.HasIndex(x => x.MobileNumber).IsUnique();
            e.HasIndex(x => x.Email).IsUnique().HasFilter("[Email] IS NOT NULL");
            e.Property(x => x.FullName).HasMaxLength(150).IsRequired();
            e.Property(x => x.Username).HasMaxLength(80).IsRequired();
            e.Property(x => x.MobileNumber).HasMaxLength(15).IsRequired();
            e.Property(x => x.Email).HasMaxLength(150);
            e.Property(x => x.PasswordSalt).HasMaxLength(64).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(128).IsRequired();
            e.Property(x => x.Role).HasMaxLength(30).IsRequired();
        });

        modelBuilder.Entity<OtherExpense>(e =>
        {
            e.HasKey(x => x.OtherExpenseId);
            e.Property(x => x.Category).HasMaxLength(80).IsRequired();
            e.Property(x => x.Description).HasMaxLength(250).IsRequired();
            e.Property(x => x.Amount).HasPrecision(14, 2);
        });
        modelBuilder.Entity<Animal>(e =>
        {
            e.HasKey(x => x.AnimalId);
            e.HasIndex(x => x.AnimalCode).IsUnique();
            e.Property(x => x.AnimalCode).HasMaxLength(40).IsRequired();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.AnimalType).HasMaxLength(20).IsRequired();
            e.Property(x => x.AcquisitionType).HasMaxLength(20).HasDefaultValue("NewPurchase").IsRequired();
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.Property(x => x.PurchasePrice).HasPrecision(14, 2);
            e.Property(x => x.SalePrice).HasPrecision(14, 2);
        });
        modelBuilder.Entity<FeedExpense>(e =>
        {
            e.HasKey(x => x.FeedExpenseId);
            e.Property(x => x.FeedName).HasMaxLength(120).IsRequired();
            e.Property(x => x.QuantityKg).HasPrecision(12, 2);
            e.Property(x => x.PricePerKg).HasPrecision(12, 2);
            e.Property(x => x.TotalCost).HasPrecision(14, 2);
        });
        modelBuilder.Entity<VeterinaryRecord>(e =>
        {
            e.HasKey(x => x.VeterinaryRecordId);
            e.Property(x => x.DoctorName).HasMaxLength(120);
            e.Property(x => x.MedicineCost).HasPrecision(14, 2);
            e.Property(x => x.DoctorFee).HasPrecision(14, 2);
            e.Property(x => x.TotalCost).HasPrecision(14, 2);
            e.HasOne(x => x.Animal).WithMany().HasForeignKey(x => x.AnimalId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<BreedingRecord>(e =>
        {
            e.HasKey(x => x.BreedingRecordId);
            e.Property(x => x.SemenCompany).HasMaxLength(120);
            e.Property(x => x.BullId).HasMaxLength(80);
            e.Property(x => x.SemenBatchNumber).HasMaxLength(80);
            e.HasOne(x => x.Animal).WithMany().HasForeignKey(x => x.AnimalId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DairyMember>(e =>
        {
            e.HasKey(x => x.MemberId);
            e.HasIndex(x => x.AccountNumber).IsUnique();
            e.Property(x => x.AccountNumber).HasMaxLength(30).IsRequired();
            e.Property(x => x.MemberName).HasMaxLength(150).IsRequired();
            e.Property(x => x.BillType).HasMaxLength(30);
        });

        modelBuilder.Entity<MilkStatement>(e =>
        {
            e.HasKey(x => x.StatementId);
            e.HasIndex(x => new { x.MemberId, x.StartDate, x.EndDate }).IsUnique();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.Property(x => x.OcrRawJson).HasColumnType("nvarchar(max)");
            e.HasOne(x => x.Member).WithMany(x => x.Statements)
                .HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Entries).WithOne(x => x.Statement)
                .HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Adjustments).WithOne(x => x.Statement)
                .HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Documents).WithOne(x => x.Statement)
                .HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.AuditLogs).WithOne(x => x.Statement)
                .HasForeignKey(x => x.StatementId).OnDelete(DeleteBehavior.Cascade);
        });

        foreach (var entity in new[] {
            typeof(MilkStatement), typeof(MilkStatementEntry), typeof(MilkStatementAdjustment)
        })
        {
            // Decimal precision is explicitly configured below for predictable SQL Server storage.
        }

        modelBuilder.Entity<MilkStatementEntry>(e =>
        {
            e.HasKey(x => x.EntryId);
            e.HasIndex(x => new { x.StatementId, x.CollectionDate }).IsUnique();
            foreach (var p in new[] { "MorningLitres", "EveningLitres", "TotalLitres" })
                e.Property<decimal?>(p).HasPrecision(12, 2);
            foreach (var p in new[] { "MorningFat", "MorningSnf", "EveningFat", "EveningSnf" })
                e.Property<decimal?>(p).HasPrecision(5, 2);
            foreach (var p in new[] { "MorningRate", "EveningRate" })
                e.Property<decimal?>(p).HasPrecision(10, 2);
            foreach (var p in new[] { "MorningAmount", "EveningAmount", "TotalAmount" })
                e.Property<decimal?>(p).HasPrecision(14, 2);
        });

        modelBuilder.Entity<MilkStatement>(e =>
        {
            foreach (var p in new[] { "MorningTotalLitres", "EveningTotalLitres", "TotalLitres" })
                e.Property<decimal?>(p).HasPrecision(12, 2);
            foreach (var p in new[] { "PrintedGrossAmount", "CalculatedGrossAmount",
                "PrintedTotalDeduction", "PrintedNetAmount", "CalculatedNetAmount", "VarianceAmount" })
                e.Property<decimal?>(p).HasPrecision(14, 2);
        });

        modelBuilder.Entity<MilkStatementAdjustment>(e =>
        {
            e.HasKey(x => x.AdjustmentId);
            e.Property(x => x.PrintedLabel).HasMaxLength(100).IsRequired();
            e.Property(x => x.LineCode).HasMaxLength(50);
            e.Property(x => x.LineGroup).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Amount).HasPrecision(14, 2);
        });

        modelBuilder.Entity<MilkStatementDocument>(e =>
        {
            e.HasKey(x => x.DocumentId);
            e.Property(x => x.OriginalFileName).HasMaxLength(255).IsRequired();
            e.Property(x => x.StoredFilePath).HasMaxLength(500).IsRequired();
            e.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
            e.Property(x => x.FileHash).HasMaxLength(128);
        });

        modelBuilder.Entity<MilkStatementAuditLog>(e =>
        {
            e.HasKey(x => x.AuditId);
            e.Property(x => x.Action).HasMaxLength(50).IsRequired();
            e.Property(x => x.FieldName).HasMaxLength(100);
            e.Property(x => x.ChangedBy).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<MonthlyProfitLoss>(e =>
        {
            e.HasKey(x => x.MonthlyProfitLossId);
            e.HasIndex(x => new { x.Year, x.Month }).IsUnique();
            e.Property(x => x.Notes).HasMaxLength(500);
            foreach (var p in new[] {
                "MilkIncome", "AnimalSaleIncome", "FeedExpense", "VeterinaryExpense",
                "OtherExpense", "AnimalPurchaseExpense", "NetMilkProfit",
                "TotalIncome", "TotalExpenses", "OverallProfitOrLoss"
            })
                e.Property<decimal>(p).HasPrecision(14, 2);
        });
    }
}
