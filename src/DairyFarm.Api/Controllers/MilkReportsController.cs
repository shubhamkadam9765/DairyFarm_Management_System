using DairyFarm.Api.Data;
using DairyFarm.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DairyFarm.Api.Controllers;

[ApiController]
[Route("api/milk-reports")]
public class MilkReportsController(DairyDbContext db) : ControllerBase
{
    [HttpGet("monthly")]
    public async Task<IActionResult> Monthly([FromQuery] int month, [FromQuery] int year,
        [FromQuery] int? memberId, CancellationToken ct)
    {
        if (month < 1 || month > 12 || year < 2000 || year > 2100)
            return BadRequest("Provide a valid month and year.");

        var query = db.MilkStatements.AsNoTracking()
            .Where(x => x.Status == StatementStatus.Verified &&
                        x.StartDate.Month == month && x.StartDate.Year == year);
        if (memberId.HasValue) query = query.Where(x => x.MemberId == memberId);

        var statements = await query.OrderBy(x => x.StartDate).ToListAsync(ct);
        var periodRows = statements.Select(s => new {
            s.StatementId,
            Period = $"{s.StartDate:dd-MM} to {s.EndDate:dd-MM}",
            s.TotalLitres,
            s.PrintedGrossAmount,
            s.PrintedTotalDeduction,
            s.PrintedNetAmount,
            s.Status
        }).ToList();

        return Ok(new {
            month, year, periods = periodRows,
            monthlyTotalLitres = statements.Sum(x => x.TotalLitres ?? 0m),
            monthlyGrossAmount = statements.Sum(x => x.PrintedGrossAmount ?? 0m),
            monthlyDeductions = statements.Sum(x => x.PrintedTotalDeduction ?? 0m),
            monthlyNetAmount = statements.Sum(x => x.PrintedNetAmount ?? 0m)
        });
    }
}
