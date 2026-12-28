using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Toir.Contracts;

namespace Toir.Shared;

/// <summary>Публикация и чтение событий RabbitMQ (Observer через брокер).</summary>
public class EventBus(IConfiguration config, ILogger<EventBus> logger) : IAsyncDisposable
{
    private const string Exchange = "toir.events";
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task PublishAsync(ToirEvent e)
    {
        await _lock.WaitAsync();
        try
        {
            var channel = await ChannelAsync();
            var props = new BasicProperties { Persistent = true };
            await channel.BasicPublishAsync(Exchange, e.Type, false, props, JsonSerializer.SerializeToUtf8Bytes(e));
        }
        catch (Exception ex)
        {
            // операция уже сохранена в БД, отказ брокера не должен её ронять
            logger.LogError(ex, "Событие {Type} не отправлено", e.Type);
        }
        finally { _lock.Release(); }
    }

    public async Task SubscribeAsync(string queue, Func<ToirEvent, Task> handler, CancellationToken ct)
    {
        var channel = await ChannelAsync();
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(queue, Exchange, "#", cancellationToken: ct);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, args) =>
        {
            try { await handler(JsonSerializer.Deserialize<ToirEvent>(args.Body.Span)!); }
            catch (Exception ex) { logger.LogError(ex, "Ошибка обработки события"); }
            await channel.BasicAckAsync(args.DeliveryTag, false);
        };
        await channel.BasicConsumeAsync(queue, autoAck: false, consumer, ct);
    }

    private async Task<IChannel> ChannelAsync()
    {
        if (_channel is { IsOpen: true }) return _channel;
        if (_connection is not { IsOpen: true })
        {
            var factory = new ConnectionFactory
            {
                HostName = config["Rabbit:Host"] ?? "localhost",
                UserName = config["Rabbit:User"] ?? "guest",
                Password = config["Rabbit:Password"] ?? "guest"
            };
            _connection = await factory.CreateConnectionAsync();
        }
        _channel = await _connection.CreateChannelAsync();
        await _channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true);
        return _channel;
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
