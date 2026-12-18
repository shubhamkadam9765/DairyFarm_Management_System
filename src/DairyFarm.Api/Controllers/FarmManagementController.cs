using DairyFarm.Api.Data;
using DairyFarm.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DairyFarm.Api.Controllers;

[ApiController]
[Route("api/animals")]
public class AnimalsController(DairyDbContext db) : ControllerBase
{
    private static string? NormalizeAnimalType(string? raw)
    {
        var value = raw?.Trim();
        return value?.ToLowerInvariant() switch
        {
            "cow" or "गाय" => "Cow",
            "buffalo" or "म्हैस" => "Buffalo",
            "calf" or "वासरू" => "Calf",
            _ => null
        };
    }

    private static string? NormalizeAcquisitionType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "NewPurchase";
        return raw.Trim().ToLowerInvariant() switch
        {
            "newpurchase" or "new" or "purchase" or "नवीन खरेदी" => "NewPurchase",
            "previous" or "existing" or "old" or "पूर्वीची" => "Previous",
            _ => null
        };
    }

    internal static async Task EnsureAcquisitionTypeColumnAsync(DairyDbContext db)
    {
        var hasColumn = await db.Database
            .SqlQueryRaw<int>("SELECT CAST(CASE WHEN COL_LENGTH(N'dbo.Animals', N'AcquisitionType') IS NULL THEN 0 ELSE 1 END AS int) AS [Value]")
            .SingleAsync();
        if (hasColumn == 1)
            return;

        await db.Database.ExecuteSqlRawAsync(@"
            ALTER TABLE dbo.Animals ADD AcquisitionType NVARCHAR(20) NOT NULL
            CONSTRAINT DF_Animals_AcquisitionType DEFAULT 'NewPurchase';");
        await db.Database.ExecuteSqlRawAsync(@"
            ALTER TABLE dbo.Animals ADD CONSTRAINT CK_Animals_AcquisitionType
            CHECK(AcquisitionType IN ('NewPurchase','Previous'));");
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? acquisitionType = null)
    {
        var query = db.Animals.AsQueryable();
        if (!string.IsNullOrWhiteSpace(acquisitionType))
        {
            var normalized = NormalizeAcquisitionType(acquisitionType);
            if (normalized is null)
                return BadRequest(new { message = "AcquisitionType हा NewPurchase किंवा Previous असावा." });
            query = query.Where(x => x.AcquisitionType == normalized);
        }
        return Ok(await query.OrderBy(x => x.AnimalCode).ToListAsync());
    }

    [HttpGet("summary")]
    public async Task<IActionResult> Summary()
    {
        var active = db.Animals.Where(x => x.Status == "Active");
        return Ok(new {
            total = await active.CountAsync(),
            newPurchases = await active.CountAsync(x => x.AcquisitionType != "Previous"),
            previousAnimals = await active.CountAsync(x => x.AcquisitionType == "Previous"),
            cows = await active.CountAsync(x => x.AnimalType == "Cow"),
            buffaloes = await active.CountAsync(x => x.AnimalType == "Buffalo"),
            calves = await active.CountAsync(x => x.AnimalType == "Calf"),
            sold = await db.Animals.CountAsync(x => x.Status == "Sold"),
            dead = await db.Animals.CountAsync(x => x.Status == "Dead"),
            pregnant = await db.BreedingRecords.CountAsync(x => x.IsPregnant == true && x.ActualCalvingDate == null)
        });
    }

    [HttpPost]
    public async Task<IActionResult> Create(Animal input)
    {
        var code = input.AnimalCode?.Trim() ?? "";
        var name = input.Name?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
            return BadRequest(new { message = "Animal ID आणि नाव आवश्यक आहे." });

        var normalizedType = NormalizeAnimalType(input.AnimalType);
        if (normalizedType is null)
            return BadRequest(new { message = "जनावराचा प्रकार गाय (Cow), म्हैस (Buffalo) किंवा वासरू (Calf) असावा." });

        var normalizedAcquisition = NormalizeAcquisitionType(input.AcquisitionType);
        if (normalizedAcquisition is null)
            return BadRequest(new { message = "नोंद प्रकार NewPurchase किंवा Previous असावा." });

        if (normalizedAcquisition == "NewPurchase" && (input.PurchaseDate is null || input.PurchasePrice is null or < 0))
            return BadRequest(new { message = "नवीन खरेदीसाठी खरेदी तारीख आणि खरेदी किंमत आवश्यक आहे." });

        if (input.PurchasePrice is < 0)
            return BadRequest(new { message = "खरेदी किंमत शून्य किंवा त्यापेक्षा जास्त असावी." });

        if (await db.Animals.AnyAsync(x => x.AnimalCode == code))
            return Conflict(new { message = $"Animal ID '{code}' आधीच नोंदवलेला आहे." });

        var initialStatus = input.Status?.Trim() == "Sold" ? "Sold" : "Active";
        if (initialStatus == "Sold" && (input.ExitDate is null || input.SalePrice is null or < 0))
            return BadRequest(new { message = "विकलेल्या जनावरासाठी विक्री तारीख आणि विक्री किंमत आवश्यक आहे." });

        input.AnimalId = 0;
        input.AnimalCode = code;
        input.Name = name;
        input.AnimalType = normalizedType;
        input.AcquisitionType = normalizedAcquisition;
        input.Breed = string.IsNullOrWhiteSpace(input.Breed) ? null : input.Breed.Trim();
        input.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
        input.Status = initialStatus;
        db.Animals.Add(input);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2627 || sqlEx.Number == 2601))
        {
            return Conflict(new { message = $"Animal ID '{code}' आधीच नोंदवलेला आहे." });
        }
        return CreatedAtAction(nameof(GetAll), new { id = input.AnimalId }, input);
    }

    [HttpPut("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] AnimalStatusUpdate input)
    {
        var animal = await db.Animals.FindAsync(id);
        if (animal is null) return NotFound(new { message = "जनावर सापडले नाही." });
        if (input.Status is not ("Active" or "Sold" or "Dead"))
            return BadRequest(new { message = "स्थिती Active, Sold किंवा Dead असावी." });
        if (input.SalePrice is < 0)
            return BadRequest(new { message = "विक्री किंमत शून्य किंवा त्यापेक्षा जास्त असावी." });
        animal.Status = input.Status;
        animal.ExitDate = input.ExitDate;
        animal.SalePrice = input.SalePrice;
        if (!string.IsNullOrWhiteSpace(input.Notes))
            animal.Notes = input.Notes.Trim();
        await db.SaveChangesAsync();
        return Ok(animal);
    }

}

[ApiController]
[Route("api/feed-expenses")]
public class FeedExpensesController(DairyDbContext db) : ControllerBase
{
    [HttpGet] public async Task<IActionResult> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to) {
        var q = db.FeedExpenses.AsQueryable(); if(from.HasValue) q=q.Where(x=>x.ExpenseDate>=from); if(to.HasValue) q=q.Where(x=>x.ExpenseDate<=to); return Ok(await q.OrderByDescending(x=>x.ExpenseDate).ToListAsync());
    }
    [HttpPost] public async Task<IActionResult> Create(FeedExpense x) {
        if (x.ExpenseDate == default) return BadRequest(new { message = "कृपया खर्चाची तारीख निवडा." });
        if (x.QuantityKg <= 0 || x.PricePerKg < 0 || string.IsNullOrWhiteSpace(x.FeedName))
            return BadRequest(new { message = "चाऱ्याचे नाव, ० पेक्षा जास्त प्रमाण (kg) आणि योग्य दर आवश्यक आहे." });
        x.FeedExpenseId = 0;
        x.FeedName = x.FeedName.Trim();
        x.Notes = string.IsNullOrWhiteSpace(x.Notes) ? null : x.Notes.Trim();
        x.TotalCost = Math.Round(x.QuantityKg * x.PricePerKg, 2);
        db.FeedExpenses.Add(x);
        await db.SaveChangesAsync();
        return Ok(x);
    }
}

[ApiController]
[Route("api/veterinary-records")]
public class VeterinaryController(DairyDbContext db) : ControllerBase
{
    [HttpGet] public async Task<IActionResult> Get() => Ok(await db.VeterinaryRecords.Include(x=>x.Animal).OrderByDescending(x=>x.TreatmentDate).ToListAsync());
    [HttpPost] public async Task<IActionResult> Create(VeterinaryRecord x) {
        if (!await db.Animals.AnyAsync(a => a.AnimalId == x.AnimalId))
            return BadRequest(new { message = "कृपया वैध जनावर निवडा." });
        if (x.TreatmentDate == default)
            return BadRequest(new { message = "कृपया उपचाराची तारीख निवडा." });
        if (x.MedicineCost < 0 || x.DoctorFee < 0)
            return BadRequest(new { message = "औषध खर्च आणि डॉक्टर फी शून्य किंवा त्यापेक्षा जास्त असावी." });
        x.VeterinaryRecordId = 0;
        x.DoctorName = string.IsNullOrWhiteSpace(x.DoctorName) ? null : x.DoctorName.Trim();
        x.Diagnosis = string.IsNullOrWhiteSpace(x.Diagnosis) ? null : x.Diagnosis.Trim();
        x.MedicineDetails = string.IsNullOrWhiteSpace(x.MedicineDetails) ? null : x.MedicineDetails.Trim();
        x.Notes = string.IsNullOrWhiteSpace(x.Notes) ? null : x.Notes.Trim();
        x.TotalCost = x.MedicineCost + x.DoctorFee;
        db.VeterinaryRecords.Add(x);
        await db.SaveChangesAsync();
        return Ok(x);
    }
}

[ApiController]
[Route("api/breeding-records")]
public class BreedingController(DairyDbContext db) : ControllerBase
{
    [HttpGet] public async Task<IActionResult> Get() => Ok(await db.BreedingRecords.Include(x=>x.Animal).OrderByDescending(x=>x.AiDate).ToListAsync());
    [HttpPost] public async Task<IActionResult> Create(BreedingRecord x) {
        if (!await db.Animals.AnyAsync(a => a.AnimalId == x.AnimalId))
            return BadRequest(new { message = "कृपया वैध जनावर निवडा." });
        if (x.AiDate == default)
            return BadRequest(new { message = "कृपया कृत्रिम रेतन तारीख निवडा." });
        x.BreedingRecordId = 0;
        x.SemenCompany = string.IsNullOrWhiteSpace(x.SemenCompany) ? null : x.SemenCompany.Trim();
        x.BullId = string.IsNullOrWhiteSpace(x.BullId) ? null : x.BullId.Trim();
        x.SemenBatchNumber = string.IsNullOrWhiteSpace(x.SemenBatchNumber) ? null : x.SemenBatchNumber.Trim();
        x.CalvingNotes = string.IsNullOrWhiteSpace(x.CalvingNotes) ? null : x.CalvingNotes.Trim();
        db.BreedingRecords.Add(x);
        await db.SaveChangesAsync();
        return Ok(x);
    }
}

[ApiController]
[Route("api/other-expenses")]
public class OtherExpensesController(DairyDbContext db) : ControllerBase
{
    [HttpGet] public async Task<IActionResult> Get() => Ok(await db.OtherExpenses.OrderByDescending(x=>x.ExpenseDate).ToListAsync());
    [HttpPost] public async Task<IActionResult> Create(OtherExpense x) {
        if (x.ExpenseDate == default)
            return BadRequest(new { message = "कृपया खर्चाची तारीख निवडा." });
        if (x.Amount < 0 || string.IsNullOrWhiteSpace(x.Category))
            return BadRequest(new { message = "खर्चाचा प्रकार आणि शून्य किंवा त्यापेक्षा जास्त रक्कम आवश्यक आहे." });
        x.OtherExpenseId = 0;
        x.Category = x.Category.Trim();
        x.Description = x.Description?.Trim() ?? "";
        x.Notes = string.IsNullOrWhiteSpace(x.Notes) ? null : x.Notes.Trim();
        db.OtherExpenses.Add(x);
        await db.SaveChangesAsync();
        return Ok(x);
    }
}

[ApiController]
[Route("api/finance")]
public class FinanceController(DairyDbContext db) : ControllerBase
{
    [HttpGet("monthly")]
    public async Task<IActionResult> Monthly([FromQuery] int month, [FromQuery] int year)
    {
        if (month is < 1 or > 12 || year < 2000 || year > 2100)
            return BadRequest(new { message = "कृपया वैध महिना आणि वर्ष निवडा." });
        var from = new DateOnly(year, month, 1);
        var to = from.AddMonths(1).AddDays(-1);
        return Ok(await BuildSummaryAsync(from, to, month, year));
    }

    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.Today);
        var start = from ?? end.AddDays(-29);
        if (end < start)
            return BadRequest(new { message = "शेवटची तारीख सुरुवातीच्या तारखेनंतरची असावी." });

        return Ok(await BuildSummaryAsync(start, end, null, null));
    }

    [HttpGet("monthly-records")]
    public async Task<IActionResult> GetMonthlyRecords() =>
        Ok(await db.MonthlyProfitLosses
            .AsNoTracking()
            .OrderByDescending(x => x.Year)
            .ThenByDescending(x => x.Month)
            .ToListAsync());

    [HttpPost("monthly-records")]
    public async Task<IActionResult> SaveMonthlyRecord(SaveMonthlyProfitLossRequest request)
    {
        if (request.Month is < 1 or > 12 || request.Year is < 2000 or > 2100)
            return BadRequest(new { message = "कृपया वैध महिना आणि वर्ष निवडा." });

        var numbers = ComputePeriodNumbers(
            request.MilkIncome,
            request.AnimalSaleIncome,
            request.FeedExpense,
            request.VeterinaryExpense,
            request.OtherExpense,
            request.AnimalPurchaseExpense);
        var note = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        var item = await UpsertMonthlyRecordAsync(db, request.Year, request.Month, numbers, note);
        await db.SaveChangesAsync();
        return Ok(item);
    }

    [HttpPost("monthly-records/sync")]
    public async Task<IActionResult> SyncMonthlyRecords()
    {
        await SyncAllMonthsFromDbAsync(db);
        return Ok(await db.MonthlyProfitLosses
            .AsNoTracking()
            .OrderByDescending(x => x.Year)
            .ThenByDescending(x => x.Month)
            .ToListAsync());
    }

    [HttpDelete("monthly-records/{id:long}")]
    public async Task<IActionResult> DeleteMonthlyRecord(long id)
    {
        var item = await db.MonthlyProfitLosses.FindAsync(id);
        if (item is null)
            return NotFound(new { message = "मासिक नफा / तोटा नोंद सापडली नाही." });
        db.MonthlyProfitLosses.Remove(item);
        await db.SaveChangesAsync();
        return Ok(new { message = "मासिक नफा / तोटा नोंद काढली आहे.", monthlyProfitLossId = id });
    }

    internal static async Task EnsureMonthlyLedgerTableAsync(DairyDbContext db)
    {
        var exists = await db.Database
            .SqlQueryRaw<int>("SELECT CAST(CASE WHEN OBJECT_ID(N'dbo.MonthlyProfitLosses', N'U') IS NULL THEN 0 ELSE 1 END AS int) AS [Value]")
            .SingleAsync();
        if (exists == 1)
            return;

        await db.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE dbo.MonthlyProfitLosses (
                MonthlyProfitLossId BIGINT IDENTITY(1,1) PRIMARY KEY,
                [Year] INT NOT NULL,
                [Month] INT NOT NULL,
                MilkIncome DECIMAL(14,2) NOT NULL DEFAULT 0,
                AnimalSaleIncome DECIMAL(14,2) NOT NULL DEFAULT 0,
                FeedExpense DECIMAL(14,2) NOT NULL DEFAULT 0,
                VeterinaryExpense DECIMAL(14,2) NOT NULL DEFAULT 0,
                OtherExpense DECIMAL(14,2) NOT NULL DEFAULT 0,
                AnimalPurchaseExpense DECIMAL(14,2) NOT NULL DEFAULT 0,
                NetMilkProfit DECIMAL(14,2) NOT NULL DEFAULT 0,
                TotalIncome DECIMAL(14,2) NOT NULL DEFAULT 0,
                TotalExpenses DECIMAL(14,2) NOT NULL DEFAULT 0,
                OverallProfitOrLoss DECIMAL(14,2) NOT NULL DEFAULT 0,
                Notes NVARCHAR(500) NULL,
                UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                CONSTRAINT CK_MonthlyProfitLosses_Month CHECK([Month] BETWEEN 1 AND 12),
                CONSTRAINT CK_MonthlyProfitLosses_Year CHECK([Year] BETWEEN 2000 AND 2100),
                CONSTRAINT UX_MonthlyProfitLosses_Year_Month UNIQUE([Year], [Month])
            );");
        await SyncAllMonthsFromDbAsync(db);
    }

    private sealed record PeriodNumbers(
        decimal MilkIncome,
        decimal AnimalSaleIncome,
        decimal FeedExpense,
        decimal VeterinaryExpense,
        decimal OtherExpense,
        decimal AnimalPurchaseExpense,
        decimal NetMilkProfit,
        decimal TotalIncome,
        decimal TotalExpenses,
        decimal OverallProfitOrLoss);

    private static PeriodNumbers ComputePeriodNumbers(
        decimal milkIncome,
        decimal animalSales,
        decimal feed,
        decimal vet,
        decimal other,
        decimal animalPurchases)
    {
        var netMilkProfit = milkIncome - (feed + vet);
        var totalIncome = milkIncome + animalSales;
        var totalExpenses = feed + vet + other + animalPurchases;
        return new PeriodNumbers(
            milkIncome,
            animalSales,
            feed,
            vet,
            other,
            animalPurchases,
            netMilkProfit,
            totalIncome,
            totalExpenses,
            totalIncome - totalExpenses);
    }

    private static async Task<PeriodNumbers> CalculatePeriodNumbersAsync(
        DairyDbContext db,
        DateOnly from,
        DateOnly to,
        decimal? milkIncomeOverride = null)
    {
        var milkIncome = milkIncomeOverride ?? await db.MilkStatements
            .AsNoTracking()
            .Where(x => x.Status == StatementStatus.Verified && x.EndDate >= from && x.StartDate <= to)
            .SumAsync(x => x.PrintedNetAmount ?? x.PrintedGrossAmount ?? 0m);
        var feed = await db.FeedExpenses
            .Where(x => x.ExpenseDate >= from && x.ExpenseDate <= to)
            .SumAsync(x => x.TotalCost);
        var vet = await db.VeterinaryRecords
            .Where(x => x.TreatmentDate >= from && x.TreatmentDate <= to)
            .SumAsync(x => x.TotalCost);
        var other = await db.OtherExpenses
            .Where(x => x.ExpenseDate >= from && x.ExpenseDate <= to)
            .SumAsync(x => x.Amount);
        // Exclude previous/already-owned animals so only new purchases count as purchase expenses.
        var animalPurchases = await db.Animals
            .Where(x => x.AcquisitionType != "Previous" && x.PurchaseDate >= from && x.PurchaseDate <= to)
            .SumAsync(x => x.PurchasePrice ?? 0m);
        var animalSales = await db.Animals
            .Where(x => x.Status == "Sold" && x.ExitDate >= from && x.ExitDate <= to)
            .SumAsync(x => x.SalePrice ?? 0m);

        return ComputePeriodNumbers(milkIncome, animalSales, feed, vet, other, animalPurchases);
    }

    private static async Task<MonthlyProfitLoss> UpsertMonthlyRecordAsync(
        DairyDbContext db,
        int year,
        int month,
        PeriodNumbers numbers,
        string? notes,
        bool preserveExistingNotes = false)
    {
        var item = await db.MonthlyProfitLosses
            .FirstOrDefaultAsync(x => x.Year == year && x.Month == month);
        if (item is null)
        {
            item = new MonthlyProfitLoss { Year = year, Month = month };
            db.MonthlyProfitLosses.Add(item);
        }

        item.MilkIncome = numbers.MilkIncome;
        item.AnimalSaleIncome = numbers.AnimalSaleIncome;
        item.FeedExpense = numbers.FeedExpense;
        item.VeterinaryExpense = numbers.VeterinaryExpense;
        item.OtherExpense = numbers.OtherExpense;
        item.AnimalPurchaseExpense = numbers.AnimalPurchaseExpense;
        item.NetMilkProfit = numbers.NetMilkProfit;
        item.TotalIncome = numbers.TotalIncome;
        item.TotalExpenses = numbers.TotalExpenses;
        item.OverallProfitOrLoss = numbers.OverallProfitOrLoss;
        if (!preserveExistingNotes || string.IsNullOrWhiteSpace(item.Notes))
            item.Notes = notes;
        item.UpdatedAt = DateTime.UtcNow;
        return item;
    }

    private static async Task SyncAllMonthsFromDbAsync(DairyDbContext db)
    {
        var dates = new List<DateOnly>();
        dates.AddRange(await db.MilkStatements.AsNoTracking().Where(x => x.Status == StatementStatus.Verified).Select(x => x.StartDate).ToListAsync());
        dates.AddRange(await db.FeedExpenses.AsNoTracking().Select(x => x.ExpenseDate).ToListAsync());
        dates.AddRange(await db.VeterinaryRecords.AsNoTracking().Select(x => x.TreatmentDate).ToListAsync());
        dates.AddRange(await db.OtherExpenses.AsNoTracking().Select(x => x.ExpenseDate).ToListAsync());
        dates.AddRange(await db.Animals.AsNoTracking().Where(x => x.AcquisitionType != "Previous" && x.PurchaseDate != null).Select(x => x.PurchaseDate!.Value).ToListAsync());
        dates.AddRange(await db.Animals.AsNoTracking().Where(x => x.Status == "Sold" && x.ExitDate != null).Select(x => x.ExitDate!.Value).ToListAsync());

        foreach (var ym in dates.Select(d => (d.Year, d.Month)).Distinct().OrderByDescending(x => x.Year).ThenByDescending(x => x.Month))
        {
            var from = new DateOnly(ym.Year, ym.Month, 1);
            var to = from.AddMonths(1).AddDays(-1);
            var numbers = await CalculatePeriodNumbersAsync(db, from, to);
            await UpsertMonthlyRecordAsync(db, ym.Year, ym.Month, numbers, "DB नोंदीनुसार मासिक गणना", preserveExistingNotes: true);
        }

        await db.SaveChangesAsync();
    }

    private static (decimal s1, decimal s2, decimal s3, string l1, string l2, string l3) BucketIntoThree10DaySlots(
        List<MilkStatement> statements)
    {
        decimal s1 = 0m, s2 = 0m, s3 = 0m;
        var l1 = new List<string>();
        var l2 = new List<string>();
        var l3 = new List<string>();

        foreach (var s in statements.OrderBy(x => x.StartDate))
        {
            var amt = s.PrintedNetAmount ?? s.PrintedGrossAmount ?? 0m;
            var label = $"{s.StartDate:dd-MM} ते {s.EndDate:dd-MM}";
            if (s.StartDate.Day <= 10)
            {
                s1 += amt;
                l1.Add(label);
            }
            else if (s.StartDate.Day <= 20)
            {
                s2 += amt;
                l2.Add(label);
            }
            else
            {
                s3 += amt;
                l3.Add(label);
            }
        }

        return (
            s1, s2, s3,
            string.Join(", ", l1.Distinct()),
            string.Join(", ", l2.Distinct()),
            string.Join(", ", l3.Distinct())
        );
    }

    private async Task<object> BuildSummaryAsync(DateOnly from, DateOnly to, int? month, int? year)
    {
        var verifiedStatements = await db.MilkStatements
            .AsNoTracking()
            .Where(x => x.Status == StatementStatus.Verified && x.EndDate >= from && x.StartDate <= to)
            .OrderBy(x => x.StartDate)
            .ToListAsync();

        // Milk income uses PrintedNetAmount (after deductions), falling back to PrintedGrossAmount if unset.
        var milkIncome = verifiedStatements.Sum(x => x.PrintedNetAmount ?? x.PrintedGrossAmount ?? 0m);
        var milkStatementCount = verifiedStatements.Count;
        var (slot1, slot2, slot3, slot1Label, slot2Label, slot3Label) = BucketIntoThree10DaySlots(verifiedStatements);

        var latestVerified = await db.MilkStatements
            .AsNoTracking()
            .Where(x => x.Status == StatementStatus.Verified)
            .OrderByDescending(x => x.StartDate)
            .FirstOrDefaultAsync();

        object? latestMilkCycle = null;
        if (latestVerified is not null)
        {
            var cycleYear = latestVerified.StartDate.Year;
            var cycleMonth = latestVerified.StartDate.Month;
            var cycleFrom = new DateOnly(cycleYear, cycleMonth, 1);
            var cycleTo = cycleFrom.AddMonths(1).AddDays(-1);
            var cycleStatements = await db.MilkStatements
                .AsNoTracking()
                .Where(x => x.Status == StatementStatus.Verified &&
                            x.StartDate >= cycleFrom && x.StartDate <= cycleTo)
                .OrderBy(x => x.StartDate)
                .ToListAsync();
            var (cs1, cs2, cs3, cl1, cl2, cl3) = BucketIntoThree10DaySlots(cycleStatements);
            latestMilkCycle = new
            {
                month = cycleMonth,
                year = cycleYear,
                fromDate = cycleFrom,
                toDate = cycleTo,
                statementCount = cycleStatements.Count,
                slot1Amount = cs1,
                slot2Amount = cs2,
                slot3Amount = cs3,
                slot1Label = cl1,
                slot2Label = cl2,
                slot3Label = cl3,
                totalAmount = cs1 + cs2 + cs3
            };
        }

        var milkPeriods = verifiedStatements.Select(s => new
        {
            s.StatementId,
            period = $"{s.StartDate:dd-MM-yyyy} ते {s.EndDate:dd-MM-yyyy}",
            grossAmount = s.PrintedGrossAmount ?? 0m,
            netAmount = s.PrintedNetAmount ?? 0m
        }).ToList();

        var numbers = await CalculatePeriodNumbersAsync(db, from, to, milkIncome);
        var days = to.DayNumber - from.DayNumber + 1;
        var feedAndVetExpenses = numbers.FeedExpense + numbers.VeterinaryExpense;

        return new
        {
            month,
            year,
            fromDate = from,
            toDate = to,
            days,
            milkStatementCount,
            slot1Amount = slot1,
            slot2Amount = slot2,
            slot3Amount = slot3,
            slot1Label,
            slot2Label,
            slot3Label,
            latestMilkCycle,
            milkPeriods,
            milkIncome = numbers.MilkIncome,
            animalSaleIncome = numbers.AnimalSaleIncome,
            feedExpense = numbers.FeedExpense,
            veterinaryExpense = numbers.VeterinaryExpense,
            otherExpense = numbers.OtherExpense,
            animalPurchaseExpense = numbers.AnimalPurchaseExpense,
            feedAndVetExpenses,
            netMilkProfit = numbers.NetMilkProfit,
            totalIncome = numbers.TotalIncome,
            totalExpenses = numbers.TotalExpenses,
            profitOrLoss = numbers.NetMilkProfit,
            overallProfitOrLoss = numbers.OverallProfitOrLoss
        };
    }
}

public record AnimalStatusUpdate(string Status, DateOnly? ExitDate, decimal? SalePrice, string? Notes = null);
public record SaveMonthlyProfitLossRequest(
    int Year,
    int Month,
    decimal MilkIncome,
    decimal AnimalSaleIncome,
    decimal FeedExpense,
    decimal VeterinaryExpense,
    decimal OtherExpense,
    decimal AnimalPurchaseExpense,
    string? Notes);
