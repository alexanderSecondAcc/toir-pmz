using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Security.Claims;
using System.Threading.Channels;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Toir.Contracts;
using Toir.Shared;

namespace Toir.NotificationService;

/// <summary>Открытые SSE-подключения.</summary>
public class LiveConnections
{
    private readonly ConcurrentDictionary<Guid, (ClaimsPrincipal User, Channel<ToirEvent> Channel)> _items = new();

    public (Guid Id, ChannelReader<ToirEvent> Events) Add(ClaimsPrincipal user)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<ToirEvent>(new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropOldest });
        _items[id] = (user, channel);
        return (id, channel.Reader);
    }

    public void Remove(Guid id) => _items.TryRemove(id, out _);

    public void Send(ToirEvent e)
    {
        foreach (var (user, channel) in _items.Values)
            if (user.CanSee(e)) channel.Writer.TryWrite(e);
    }
}

/// <summary>Читает события из брокера и раздаёт по каналам: БД (in-app), SSE (push в клиенты), email.</summary>
public class EventConsumer(EventBus bus, LiveConnections live, IServiceScopeFactory scopes, IHttpClientFactory http,
    IConfiguration config, ILogger<EventConsumer> logger) : BackgroundService
{
    // остальные события приходят слишком часто, чтобы слать их письмом
    private static readonly HashSet<string> EmailTypes = ["request.created", "material.low", "maintenance.due", "report.ready"];
    private readonly Channel<ToirEvent> _mail = Channel.CreateUnbounded<ToirEvent>();

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await SubscribeAsync(ct);
        await foreach (var e in _mail.Reader.ReadAllAsync(ct))
        {
            try { await SendEmailAsync(e, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Письмо не отправлено"); }
        }
    }

    /// <summary>Брокер может быть ещё не готов: пробуем, пока не получится. Обрывы дальше чинит сам клиент RabbitMQ.</summary>
    private async Task SubscribeAsync(CancellationToken ct)
    {
        while (true)
        {
            try { await bus.SubscribeAsync("notifications", HandleAsync, ct); return; }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("Брокер недоступен: {Message}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
        }
    }

    private async Task HandleAsync(ToirEvent e)
    {
        if (e.Type != ToirEvent.DataChanged)
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<NotifyDb>();
            if (await db.Notifications.AnyAsync(n => n.EventId == e.Id)) return;
            db.Notifications.Add(new Notification
            {
                EventId = e.Id, Type = e.Type, Title = e.Title, Text = e.Text, EntityId = e.EntityId,
                UserId = e.UserId, WorkshopId = e.WorkshopId, BrigadeId = e.BrigadeId
            });
            await db.SaveChangesAsync();
            if (EmailTypes.Contains(e.Type)) _mail.Writer.TryWrite(e);
        }
        live.Send(e);
    }

    private async Task SendEmailAsync(ToirEvent e, CancellationToken ct)
    {
        if (config["Smtp:Host"] is not { Length: > 0 } host) return;
        var url = QueryHelpers.AddQueryString("http://auth-service:8080/internal/recipients", new Dictionary<string, string?>
        {
            // параметры со значением null в адрес не попадают
            ["userId"] = e.UserId?.ToString(), ["workshopId"] = e.WorkshopId?.ToString(), ["brigadeId"] = e.BrigadeId?.ToString()
        });
        var emails = await http.CreateClient().GetFromJsonAsync<List<string>>(url, ct) ?? [];
        if (emails.Count == 0) return;
        using var smtp = new SmtpClient(host, config.GetValue("Smtp:Port", 25));
        using var message = new MailMessage { From = new MailAddress("toir@pmz.local", "ТОиР АО «ПМЗ»"), Subject = e.Title, Body = e.Text };
        emails.ForEach(message.Bcc.Add);
        await smtp.SendMailAsync(message, ct);
    }
}
