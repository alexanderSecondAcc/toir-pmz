using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.CoreService;

/// <summary>Раз в час напоминает о плановых ТО, до которых осталось 3 дня или меньше.</summary>
public class MaintenanceReminder(IServiceScopeFactory scopes, EventBus bus, ILogger<MaintenanceReminder> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try { await RemindAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Ошибка напоминаний"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task RemindAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDb>();
        var limit = DateOnly.FromDateTime(DateTime.Today).AddDays(3);
        var items = await db.Schedule.Include(s => s.Equipment)
            .Where(s => s.Status == "planned" && s.RemindedAt == null && s.PlannedDate <= limit).ToListAsync(ct);
        foreach (var s in items)
        {
            await bus.PublishAsync(new ToirEvent("maintenance.due", $"{s.TypeCode} {s.PlannedDate:dd.MM.yyyy}",
                $"Приближается плановое ТО: {s.Equipment.InventoryNumber} {s.Equipment.Name} {s.Equipment.Model}",
                s.Id, s.Equipment.WorkshopId, s.BrigadeId));
            s.RemindedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
    }
}
