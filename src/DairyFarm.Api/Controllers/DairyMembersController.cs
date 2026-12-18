using DairyFarm.Api.Data;
using DairyFarm.Api.Dtos;
using DairyFarm.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DairyFarm.Api.Controllers;

[ApiController]
[Route("api/dairy-members")]
public class DairyMembersController(DairyDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct) =>
        Ok(await db.DairyMembers.OrderBy(x => x.MemberName).ToListAsync(ct));

    [HttpPost]
    public async Task<IActionResult> Create(CreateMemberRequest request, CancellationToken ct)
    {
        var accountNumber = request.AccountNumber.Trim();
        var memberName = request.MemberName.Trim();
        if (string.IsNullOrWhiteSpace(accountNumber) || string.IsNullOrWhiteSpace(memberName))
            return BadRequest(new { message = "खाते क्रमांक आणि सभासदाचे नाव आवश्यक आहे." });

        if (await db.DairyMembers.AnyAsync(x => x.AccountNumber == accountNumber, ct))
            return Conflict(new { message = $"खाते क्रमांक '{accountNumber}' आधीच नोंदवलेला आहे. कृपया दुसरा खाते क्रमांक वापरा किंवा खालील यादीतील सभासद संपादित करा." });

        var member = new DairyMember {
            AccountNumber = accountNumber,
            MemberName = memberName,
            BillType = request.BillType
        };
        db.DairyMembers.Add(member);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2627 || sqlEx.Number == 2601))
        {
            return Conflict(new { message = $"खाते क्रमांक '{accountNumber}' आधीच नोंदवलेला आहे. कृपया दुसरा खाते क्रमांक वापरा किंवा खालील यादीतील सभासद संपादित करा." });
        }

        return CreatedAtAction(nameof(GetAll), new { id = member.MemberId }, member);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, CreateMemberRequest request, CancellationToken ct)
    {
        var member = await db.DairyMembers.FindAsync([id], ct);
        if (member is null) return NotFound(new { message = "सभासद सापडला नाही." });

        var accountNumber = request.AccountNumber.Trim();
        var memberName = request.MemberName.Trim();
        if (string.IsNullOrWhiteSpace(accountNumber) || string.IsNullOrWhiteSpace(memberName))
            return BadRequest(new { message = "खाते क्रमांक आणि सभासदाचे नाव आवश्यक आहे." });

        if (await db.DairyMembers.AnyAsync(x => x.MemberId != id && x.AccountNumber == accountNumber, ct))
            return Conflict(new { message = $"खाते क्रमांक '{accountNumber}' आधीच दुसऱ्या सभासदासाठी नोंदवलेला आहे." });

        member.AccountNumber = accountNumber;
        member.MemberName = memberName;
        member.BillType = request.BillType;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2627 || sqlEx.Number == 2601))
        {
            return Conflict(new { message = $"खाते क्रमांक '{accountNumber}' आधीच दुसऱ्या सभासदासाठी नोंदवलेला आहे." });
        }

        return Ok(member);
    }
}
