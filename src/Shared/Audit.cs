using System.Threading.Channels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Toir.Shared;

public record AuditEntry(int? UserId, string? UserName, string Method, string Path, int Status, string? Ip);

/// <summary>Пишет в audit.log все изменяющие запросы и отказы в доступе.</summary>
public class AuditMiddleware(RequestDelegate next, AuditLog log)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        await next(ctx);
        var changing = !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method);
        if (changing || ctx.Response.StatusCode == 403)
            log.Add(new AuditEntry(ctx.User.Id(), ctx.User.Identity?.Name, ctx.Request.Method,
                ctx.Request.Path, ctx.Response.StatusCode, ctx.Connection.RemoteIpAddress?.MapToIPv4().ToString()));
    }
}

/// <summary>Очередь и фоновая запись, чтобы аудит не задерживал ответ.</summary>
public class AuditLog(IConfiguration config, IHostEnvironment env, ILogger<AuditLog> logger) : BackgroundService
{
    private readonly Channel<AuditEntry> _queue = Channel.CreateUnbounded<AuditEntry>();

    public void Add(AuditEntry entry) => _queue.Writer.TryWrite(entry);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await using var db = NpgsqlDataSource.Create(config.GetConnectionString("Db")!);
        await foreach (var e in _queue.Reader.ReadAllAsync(ct))
        {
            logger.LogInformation("{User} {Method} {Path} → {Status}", e.UserName ?? "-", e.Method, e.Path, e.Status);
            try
            {
                await using var cmd = db.CreateCommand(
                    "INSERT INTO audit.log (service, user_id, user_name, method, path, status, ip) VALUES ($1,$2,$3,$4,$5,$6,$7)");
                foreach (var v in new object?[] { env.ApplicationName, e.UserId, e.UserName, e.Method, e.Path, e.Status, e.Ip })
                    cmd.Parameters.Add(new NpgsqlParameter { Value = v ?? DBNull.Value });
                await cmd.ExecuteNonQueryAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Не удалось записать аудит");
            }
        }
    }
}
