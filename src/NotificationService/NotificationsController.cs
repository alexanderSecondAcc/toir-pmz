using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.NotificationService;

[ApiController, Route("api/notifications"), Authorize]
public class NotificationsController(NotifyDb db, LiveConnections live) : ControllerBase
{
    [HttpGet]
    public Task<List<NotificationDto>> List(bool unreadOnly = false, int afterId = 0)
    {
        var userId = User.Id()!.Value;
        return db.Notifications.AsNoTracking().VisibleTo(User).Where(n => n.Id > afterId)
            .Select(n => new { n, IsRead = db.Reads.Any(r => r.NotificationId == n.Id && r.UserId == userId) })
            .Where(x => !unreadOnly || !x.IsRead)
            .OrderByDescending(x => x.n.Id).Take(50)
            .Select(x => new NotificationDto(x.n.Id, x.n.Type, x.n.Title, x.n.Text, x.n.EntityId, x.n.CreatedAt, x.IsRead)).ToListAsync();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll()
    {
        var userId = User.Id()!.Value;
        var ids = await db.Notifications.VisibleTo(User)
            .Where(n => !db.Reads.Any(r => r.NotificationId == n.Id && r.UserId == userId)).Select(n => n.Id).ToListAsync();
        foreach (var id in ids)
            await db.Database.ExecuteSqlAsync($"INSERT INTO notify.notification_reads VALUES ({id}, {userId}) ON CONFLICT DO NOTHING");
        return NoContent();
    }

    /// <summary>Поток Server-Sent Events: события в реальном времени.</summary>
    [HttpGet("stream")]
    public async Task Stream(CancellationToken ct)
    {
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers["X-Accel-Buffering"] = "no";
        var (id, events) = live.Add(User);
        // поток живёт не дольше токена, потом клиент переподключается с новым
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(55));
        try
        {
            await WriteAsync(": ok\n\n", limit.Token);
            while (true)
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
                wait.CancelAfter(TimeSpan.FromSeconds(20));
                try
                {
                    var e = await events.ReadAsync(wait.Token);
                    await WriteAsync($"data: {JsonSerializer.Serialize(e, JsonSerializerOptions.Web)}\n\n", limit.Token);
                }
                catch (OperationCanceledException) when (!limit.IsCancellationRequested)
                {
                    await WriteAsync(": ping\n\n", limit.Token);   // держит соединение открытым
                }
            }
        }
        catch (OperationCanceledException) { /* клиент отключился */ }
        finally { live.Remove(id); }
    }

    private async Task WriteAsync(string text, CancellationToken ct)
    {
        await Response.WriteAsync(text, ct);
        await Response.Body.FlushAsync(ct);
    }
}
