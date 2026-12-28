using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.CoreService.Controllers;

[ApiController, Route("api/dashboard"), Authorize]
public class DashboardController(CoreDb db) : ControllerBase
{
    private record DowntimeRow(string Workshop, string Reason, decimal Hours);

    /// <summary>KPI в пределах видимости роли, простои за последние 30 дней.</summary>
    [HttpGet]
    public async Task<DashboardDto> Get()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var from = today.AddDays(-30);
        int? workshop = User.IsMaster() || User.IsBrigade() ? User.WorkshopId() : null;
        var downtime = await db.Database.SqlQuery<DowntimeRow>($"""
            SELECT workshop, reason, hours
            FROM core.report_downtime({from}, {today}, {workshop})
            """).ToListAsync();

        var open = db.Requests.AsNoTracking().VisibleTo(User)
            .Where(r => r.Status != RequestStatus.Closed && r.Status != RequestStatus.Cancelled);
        var byStatus = await open.GroupBy(r => r.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var equipment = db.Equipment.VisibleTo(User).Where(e => e.Status != "decommissioned");
        string[] order = [RequestStatus.New, RequestStatus.Assigned, RequestStatus.InProgress, RequestStatus.Waiting, RequestStatus.Done];

        return new DashboardDto(
            byStatus.Sum(x => x.Count),
            await open.CountAsync(r => r.Type == "emergency"),
            await equipment.CountAsync(e => e.Status == "active"),
            await equipment.CountAsync(),
            downtime.Sum(d => d.Hours),
            await db.Materials.CountAsync(m => m.Stock <= m.MinStock),
            order.Select(s => new ChartItem(s, byStatus.FirstOrDefault(x => x.Key == s)?.Count ?? 0)).ToList(),
            downtime.GroupBy(d => d.Workshop).Select(g => new ChartItem(g.Key, g.Sum(d => d.Hours))).OrderByDescending(x => x.Value).ToList(),
            downtime.GroupBy(d => d.Reason).Select(g => new ChartItem(g.Key, g.Sum(d => d.Hours))).OrderByDescending(x => x.Value).ToList(),
            await db.Schedule.AsNoTracking().VisibleTo(User).Where(s => s.Status == "planned")
                .OrderBy(s => s.PlannedDate).Take(5).ToDto(db).ToListAsync());
    }
}
