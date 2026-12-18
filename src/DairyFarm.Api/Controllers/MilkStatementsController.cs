using DairyFarm.Api.Data;
using DairyFarm.Api.Dtos;
using DairyFarm.Api.Entities;
using DairyFarm.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DairyFarm.Api.Controllers;

[ApiController]
[Route("api/milk-statements")]
public class MilkStatementsController(
    DairyDbContext db,
    IStatementFileStore fileStore,
    IMilkStatementCalculator calculator,
    IStatementOcrService ocr,
    IWebHostEnvironment environment,
    IOptions<FileStorageOptions> storageOptions) : ControllerBase
{
    [HttpPost("upload")]
    [RequestSizeLimit(16_000_000)]
    public async Task<IActionResult> Upload(
        [FromForm] int memberId,
        [FromForm] DateOnly startDate,
        [FromForm] DateOnly endDate,
         IFormFile file,
        CancellationToken ct)
    {
        if (endDate < startDate) return BadRequest(new { message = "शेवटची तारीख सुरुवातीच्या तारखेनंतरची असावी." });
        if (file is null || file.Length == 0) return BadRequest(new { message = "कृपया विवरणपत्राचा फोटो किंवा PDF निवडा." });

        var member = await db.DairyMembers.FindAsync([memberId], ct);
        if (member is null) return NotFound(new { message = "डेअरी सभासद सापडला नाही." });

        var existing = await db.MilkStatements
            .Include(x => x.Documents)
            .FirstOrDefaultAsync(x => x.MemberId == memberId && x.StartDate == startDate && x.EndDate == endDate, ct);

        if (existing is not null && existing.Status == StatementStatus.Verified)
            return Conflict(new { message = $"या सभासदाचे {startDate:dd-MM-yyyy} ते {endDate:dd-MM-yyyy} कालावधीचे विवरणपत्र (#{existing.StatementId}) आधीच तपासलेले व निश्चित केलेले आहे." });

        StoredFile stored;
        try
        {
            stored = await fileStore.SaveAsync(file, ct);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }

        var doc = new MilkStatementDocument {
            OriginalFileName = stored.OriginalFileName,
            StoredFilePath = stored.RelativePath,
            ContentType = stored.ContentType,
            FileSize = stored.FileSize,
            FileHash = stored.Sha256
        };

        if (existing is not null)
        {
            existing.Documents.Add(doc);
            existing.UpdatedAt = DateTime.UtcNow;
            db.MilkStatementAuditLogs.Add(new MilkStatementAuditLog {
                StatementId = existing.StatementId,
                Action = "DocumentReuploaded",
                NewValue = stored.OriginalFileName,
                ChangedBy = User.Identity?.Name ?? "api-user"
            });
            await db.SaveChangesAsync(ct);
            return Ok(new { existing.StatementId, existing.Status, existing = true });
        }

        var statement = new MilkStatement {
            MemberId = memberId,
            StartDate = startDate,
            EndDate = endDate,
            Status = StatementStatus.Uploaded
        };
        statement.Documents.Add(doc);

        db.MilkStatements.Add(statement);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2601 || sqlEx.Number == 2627))
        {
            return Conflict(new { message = "या सभासदाचे या कालावधीचे विवरणपत्र आधीच अपलोड केलेले आहे. कृपया उजव्या बाजूच्या यादीतून 'उघडा' क्लिक करा." });
        }

        return CreatedAtAction(nameof(GetById), new { id = statement.StatementId },
            new { statement.StatementId, statement.Status, existing = false });
    }

    [HttpPost("{id:long}/process-ocr")]
    public async Task<IActionResult> ProcessOcr(long id, CancellationToken ct)
    {
        var statement = await db.MilkStatements
            .Include(x => x.Documents)
            .FirstOrDefaultAsync(x => x.StatementId == id, ct);
        if (statement is null) return NotFound();
        if (statement.Status == StatementStatus.Verified)
            return Conflict(new { message = "निश्चित (Verified) विवरणपत्रात बदल करता येत नाही." });

        var document = statement.Documents.OrderByDescending(x => x.UploadedAt).FirstOrDefault();
        if (document is null) return BadRequest("No uploaded document exists.");

        var fullPath = Path.Combine(environment.ContentRootPath, document.StoredFilePath);
        try
        {
            statement.Status = StatementStatus.OcrProcessing;
            await db.SaveChangesAsync(ct);
            var result = await ocr.ExtractAsync(fullPath, statement.StartDate, statement.EndDate, ct);
            statement.OcrRawJson = result.RawJson;
            statement.OcrProcessedAt = DateTime.UtcNow;
            statement.Status = StatementStatus.ReviewRequired;
            await db.SaveChangesAsync(ct);
            return Ok(new { statement.StatementId, statement.Status, result.Message, result.RawJson, result.Parsed });
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            statement.Status = StatementStatus.ReviewRequired;
            await db.SaveChangesAsync(ct);
            return BadRequest(new { message = ex.Message, statement.Status });
        }
    }

    [HttpGet("{id:long}/document")]
    public async Task<IActionResult> GetDocument(long id, CancellationToken ct)
    {
        var statement = await db.MilkStatements
            .AsNoTracking()
            .Include(x => x.Documents)
            .FirstOrDefaultAsync(x => x.StatementId == id, ct);
        if (statement is null) return NotFound();
        if (statement.Status == StatementStatus.Verified)
            return Conflict(new { message = "निश्चित (Verified) विवरणपत्रात बदल करता येत नाही." });

        var doc = statement.Documents.OrderByDescending(x => x.UploadedAt).FirstOrDefault();
        if (doc is null) return NotFound(new { message = "या विवरणपत्रासाठी कोणतीही फाईल सापडली नाही." });

        var fullPath = Path.Combine(environment.ContentRootPath, doc.StoredFilePath);
        if (!System.IO.File.Exists(fullPath))
            return NotFound(new { message = "अपलोड केलेली फाईल सर्व्हरवर उपलब्ध नाही." });

        var contentType = string.IsNullOrWhiteSpace(doc.ContentType) ? "application/octet-stream" : doc.ContentType;
        return PhysicalFile(fullPath, contentType);
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> GetById(long id, CancellationToken ct)
    {
        var statement = await db.MilkStatements
            .Include(x => x.Member)
            .Include(x => x.Entries.OrderBy(y => y.CollectionDate))
            .Include(x => x.Adjustments)
            .Include(x => x.Documents)
            .FirstOrDefaultAsync(x => x.StatementId == id, ct);
        return statement is null ? NotFound() : Ok(statement);
    }

    [HttpPut("{id:long}/review")]
    public async Task<IActionResult> Review(long id, ReviewStatementRequest request, CancellationToken ct)
    {
        var statement = await db.MilkStatements
            .Include(x => x.Entries)
            .Include(x => x.Adjustments)
            .FirstOrDefaultAsync(x => x.StatementId == id, ct);
        if (statement is null) return NotFound();
        if (statement.Status == StatementStatus.Verified)
            return Conflict(new { message = "निश्चित (Verified) विवरणपत्रात बदल करता येत नाही." });

        if (request.Entries.Any(x => x.CollectionDate < statement.StartDate ||
                                     x.CollectionDate > statement.EndDate))
            return BadRequest(new { message = "An entry date is outside the statement period." });

        db.MilkStatementEntries.RemoveRange(statement.Entries);
        db.MilkStatementAdjustments.RemoveRange(statement.Adjustments);
        statement.Entries.Clear();
        statement.Adjustments.Clear();

        foreach (var x in request.Entries)
        {
            statement.Entries.Add(new MilkStatementEntry {
                CollectionDate = x.CollectionDate,
                MorningLitres = x.MorningLitres, MorningFat = x.MorningFat,
                MorningSnf = x.MorningSnf, MorningRate = x.MorningRate,
                MorningAmount = x.MorningAmount, EveningLitres = x.EveningLitres,
                EveningFat = x.EveningFat, EveningSnf = x.EveningSnf,
                EveningRate = x.EveningRate, EveningAmount = x.EveningAmount,
                TotalLitres = (x.MorningLitres ?? 0m) + (x.EveningLitres ?? 0m),
                TotalAmount = (x.MorningAmount ?? 0m) + (x.EveningAmount ?? 0m)
            });
        }

        foreach (var a in request.Adjustments)
        {
            if (!Enum.TryParse<AdjustmentGroup>(a.LineGroup, true, out var group))
                group = AdjustmentGroup.Unknown;
            statement.Adjustments.Add(new MilkStatementAdjustment {
                LineCode = a.LineCode, PrintedLabel = a.PrintedLabel,
                Amount = a.Amount, LineGroup = group,
                AffectsNetPayment = a.AffectsNetPayment
            });
        }

        statement.PrintedGrossAmount = request.PrintedGrossAmount;
        statement.PrintedTotalDeduction = request.PrintedTotalDeduction;
        statement.PrintedNetAmount = request.PrintedNetAmount;
        statement.Status = StatementStatus.ReviewRequired;
        statement.UpdatedAt = DateTime.UtcNow;

        db.MilkStatementAuditLogs.Add(new MilkStatementAuditLog {
            StatementId = id, Action = "ReviewSaved", ChangedBy = "api-user"
        });

        await db.SaveChangesAsync(ct);
        return Ok(calculator.Calculate(statement));
    }

    [HttpPost("{id:long}/verify")]
    public async Task<IActionResult> Verify(long id, VerifyStatementRequest request, CancellationToken ct)
    {
        var statement = await db.MilkStatements
            .Include(x => x.Entries)
            .Include(x => x.Adjustments)
            .FirstOrDefaultAsync(x => x.StatementId == id, ct);
        if (statement is null) return NotFound();
        if (statement.Status == StatementStatus.Verified)
            return Conflict(new { message = "निश्चित (Verified) विवरणपत्रात बदल करता येत नाही." });
        if (statement.Entries.Count == 0) return BadRequest(new { message = "Add and review daily entries before verification." });

        var expectedDays = statement.EndDate.DayNumber - statement.StartDate.DayNumber + 1;
        var actualDays = statement.Entries.Select(x => x.CollectionDate).Distinct().Count();
        if (actualDays != expectedDays)
            return BadRequest(new { message = $"Expected {expectedDays} daily rows, found {actualDays}." });

        var calc = calculator.Calculate(statement);
        if (calc.Warnings.Count > 0 && !request.ConfirmPrintedFigures)
            return Conflict(new { message = "Calculation warnings require explicit confirmation.", calculation = calc });

        statement.MorningTotalLitres = calc.MorningTotalLitres;
        statement.EveningTotalLitres = calc.EveningTotalLitres;
        statement.TotalLitres = calc.TotalLitres;
        statement.CalculatedGrossAmount = calc.CalculatedGrossAmount;
        statement.CalculatedNetAmount = calc.CalculatedNetAmount;
        statement.VarianceAmount = calc.NetVariance;
        statement.Status = StatementStatus.Verified;
        statement.VerifiedAt = DateTime.UtcNow;
        statement.VerifiedBy = request.VerifiedBy;
        statement.UpdatedAt = DateTime.UtcNow;

        db.MilkStatementAuditLogs.Add(new MilkStatementAuditLog {
            StatementId = id, Action = "Verified", ChangedBy = request.VerifiedBy
        });
        await db.SaveChangesAsync(ct);
        return Ok(new { statement.StatementId, statement.Status, calculation = calc });
    }

    [HttpPost("{id:long}/reject")]
    public async Task<IActionResult> Reject(long id, [FromBody] string reason, CancellationToken ct)
    {
        var statement = await db.MilkStatements.FindAsync([id], ct);
        if (statement is null) return NotFound();
        if (statement.Status == StatementStatus.Verified)
            return Conflict(new { message = "निश्चित (Verified) विवरणपत्रात बदल करता येत नाही." });
        statement.Status = StatementStatus.Rejected;
        db.MilkStatementAuditLogs.Add(new MilkStatementAuditLog {
            StatementId = id, Action = "Rejected", NewValue = reason, ChangedBy = "api-user"
        });
        await db.SaveChangesAsync(ct);
        return Ok(new { statement.StatementId, statement.Status });
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        var statement = await db.MilkStatements
            .Include(x => x.Documents)
            .FirstOrDefaultAsync(x => x.StatementId == id, ct);
        if (statement is null)
            return NotFound(new { message = "विवरणपत्र सापडले नाही." });

        var filePaths = statement.Documents
            .Select(d => Path.Combine(environment.ContentRootPath, d.StoredFilePath))
            .ToList();

        db.MilkStatements.Remove(statement);
        await db.SaveChangesAsync(ct);

        var rootFull = Path.GetFullPath(environment.ContentRootPath);
        foreach (var path in filePaths)
        {
            try
            {
                var full = Path.GetFullPath(path);
                if (full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(full))
                    System.IO.File.Delete(full);
            }
            catch
            {
                // Ignore file cleanup errors after database deletion succeeds.
            }
        }

        return Ok(new { message = $"Statement #{id} काढून टाकले.", statementId = id });
    }

    [HttpGet]
    public async Task<IActionResult> Search([FromQuery] int? memberId,
        [FromQuery] int? month, [FromQuery] int? year, CancellationToken ct)
    {
        var query = db.MilkStatements.AsNoTracking().AsQueryable();
        if (memberId.HasValue) query = query.Where(x => x.MemberId == memberId);
        if (month.HasValue && year.HasValue)
            query = query.Where(x => x.StartDate.Month == month && x.StartDate.Year == year);
        return Ok(await query.OrderByDescending(x => x.StartDate).ToListAsync(ct));
    }
}
