using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.ReportingService;

public class ReportQueue
{
    private readonly Channel<int> _channel = Channel.CreateUnbounded<int>();
    public void Add(int id) => _channel.Writer.TryWrite(id);
    public IAsyncEnumerable<int> ReadAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>Формирует отчёты в фоне. Незавершённые после перезапуска ставятся в очередь заново.</summary>
public class ReportWorker(ReportQueue queue, IServiceScopeFactory scopes, IEnumerable<IReportBuilder> builders,
    EventBus bus, IConfiguration config, ILogger<ReportWorker> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using (var scope = scopes.CreateScope())
            foreach (var id in await scope.ServiceProvider.GetRequiredService<ReportingDb>().Reports
                         .Where(r => r.Status == "queued" || r.Status == "processing").Select(r => r.Id).ToListAsync(ct))
                queue.Add(id);

        await foreach (var id in queue.ReadAsync(ct))
        {
            using var scope = scopes.CreateScope();
            await ProcessAsync(scope.ServiceProvider.GetRequiredService<ReportingDb>(), id);
        }
    }

    private async Task ProcessAsync(ReportingDb db, int id)
    {
        if (await db.Reports.FindAsync(id) is not { } report) return;
        ToirEvent done;
        try
        {
            report.Status = "processing";
            await db.SaveChangesAsync();

            var workshop = report.WorkshopId is null ? "Все цеха"
                : await db.Database.SqlQuery<string>($"SELECT name AS \"Value\" FROM core.workshops WHERE id = {report.WorkshopId}").SingleAsync();
            var data = await builders.Single(b => b.Type == report.Type).BuildAsync(db, report, workshop);
            var file = report.Format == "pdf" ? PdfExporter.Export(data) : XlsxExporter.Export(data);
            report.Data = JsonSerializer.Serialize(data, Json);
            report.Content = AesCrypto.Encrypt(file, AesCrypto.KeyFrom(config["Files:Key"]!));
            report.Status = "ready";
            done = new ToirEvent("report.ready", "Отчёт готов", $"{data.Title}, {data.Period}", id, UserId: report.UserId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Отчёт {Id} не сформирован", id);
            report.Status = "failed";
            done = new ToirEvent("report.failed", "Не удалось сформировать отчёт", $"Отчёт № {id}", id, UserId: report.UserId);
        }
        report.CompletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await bus.PublishAsync(done);
    }
}
