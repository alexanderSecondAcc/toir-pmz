using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.ReportingService;

/// <summary>Каждый видит только свои отчёты.</summary>
[ApiController, Route("api/reports"), Authorize(Roles = $"{Roles.Planners},{Roles.Master}")]
public class ReportsController(ReportingDb db, ReportQueue queue, IConfiguration config) : ControllerBase
{
    private IQueryable<Report> Mine => db.Reports.AsNoTracking().Where(r => r.UserId == User.Id());

    [HttpGet]
    public Task<List<ReportDto>> List() => ToDto(Mine.OrderByDescending(r => r.Id).Take(100)).ToListAsync();

    /// <summary>Поставить отчёт в очередь. О готовности придёт уведомление report.ready.</summary>
    [HttpPost]
    public async Task<ActionResult<ReportDto>> Create(ReportInput input)
    {
        if (input.To < input.From) throw new RuleException("Конец периода раньше начала", 400);
        if (input.To.DayNumber - input.From.DayNumber > 1100) throw new RuleException("Период не больше трёх лет", 400);
        var report = new Report
        {
            UserId = User.Id()!.Value, Type = input.Type, Format = input.Format, DateFrom = input.From, DateTo = input.To,
            WorkshopId = User.IsMaster() ? User.WorkshopId() : input.WorkshopId
        };
        db.Reports.Add(report);
        await db.SaveChangesAsync();
        queue.Add(report.Id);
        return Accepted(await ToDto(Mine.Where(r => r.Id == report.Id)).SingleAsync());
    }

    /// <summary>Данные готового отчёта для показа на экране и печати.</summary>
    [HttpGet("{id:int}/data")]
    public async Task<IActionResult> Data(int id) =>
        await Mine.Where(r => r.Id == id).Select(r => r.Data).SingleOrDefaultAsync() is { } json ? Content(json, "application/json") : NotFound();

    [HttpGet("{id:int}/file")]
    public async Task<IActionResult> Download(int id)
    {
        if (await Mine.SingleOrDefaultAsync(r => r.Id == id) is not { Content: { } content } r) return NotFound();
        var type = r.Format == "pdf" ? "application/pdf" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        return File(AesCrypto.Decrypt(content, AesCrypto.KeyFrom(config["Files:Key"]!)), type, $"{r.Type}_{r.DateFrom:yyyyMMdd}_{r.DateTo:yyyyMMdd}.{r.Format}");
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id) =>
        await db.Reports.Where(r => r.Id == id && r.UserId == User.Id()).ExecuteDeleteAsync() == 0 ? NotFound() : NoContent();

    private static IQueryable<ReportDto> ToDto(IQueryable<Report> q) => q.Select(r => new ReportDto(
        r.Id, r.Type, r.Format, r.DateFrom, r.DateTo, r.WorkshopId, r.Status, r.CreatedAt, r.CompletedAt));
}
