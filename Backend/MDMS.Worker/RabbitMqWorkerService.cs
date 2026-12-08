using System.Text;
using System.Text.Json;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace MDMS.Worker;

public sealed class RabbitMqWorkerService(
    IServiceScopeFactory scopeFactory,
    IConfiguration config,
    ILogger<RabbitMqWorkerService> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };
    private const int MaxAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var host = config["RabbitMq:HostName"] ?? "localhost";
        var port = int.TryParse(config["RabbitMq:Port"], out var p) ? p : 5672;
        var user = config["RabbitMq:UserName"] ?? "guest";
        var pass = config["RabbitMq:Password"] ?? "guest";
        var exchange = config["RabbitMq:ExchangeName"] ?? "mdms.commands.exchange";
        var queue = config["RabbitMq:QueueName"] ?? "mdms.meter.commands";
        var routingKey = config["RabbitMq:RoutingKey"] ?? "meter.command";

        var factory = new ConnectionFactory
        {
            HostName = host,
            Port = port,
            UserName = user,
            Password = pass
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                await channel.ExchangeDeclareAsync(
                    exchange: exchange,
                    type: ExchangeType.Direct,
                    durable: true,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: queue,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: stoppingToken);

                await channel.QueueBindAsync(
                    queue: queue,
                    exchange: exchange,
                    routingKey: routingKey,
                    arguments: null,
                    cancellationToken: stoppingToken);

                await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    await HandleMessageAsync(channel, ea, stoppingToken);
                };

                await channel.BasicConsumeAsync(
                    queue: queue,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                logger.LogInformation("MDMS.Worker connected to RabbitMQ ({Host}:{Port}) and listening on queue '{Queue}'.",
                    host, port, queue);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "RabbitMQ connection failed ({Host}:{Port}); retrying in 5 seconds...", host, port);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async Task HandleMessageAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken ct)
    {
        MeterCommandQueueMessage? message = null;
        try
        {
            var json = Encoding.UTF8.GetString(ea.Body.Span);
            message = JsonSerializer.Deserialize<MeterCommandQueueMessage>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Invalid JSON payload on delivery tag {Tag}; acknowledging to discard.", ea.DeliveryTag);
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ct);
            return;
        }

        if (message is null || string.IsNullOrWhiteSpace(message.CommandId))
        {
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ct);
            return;
        }

        logger.LogInformation("Received RabbitMQ message for MeterCommand {CommandId} (Bulk={BulkRequestId}, Meter={MeterId}, Type={CommandType}).",
            message.CommandId, message.BulkRequestId, message.MeterId, message.CommandType);

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<IMeterCommandProcessor>();
                await processor.ProcessAsync(message, ct);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ct);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Attempt {Attempt}/{MaxAttempts} failed for MeterCommand {CommandId}.",
                    attempt, MaxAttempts, message.CommandId);
                if (attempt == MaxAttempts)
                {
                    logger.LogError(ex, "Max attempts reached for MeterCommand {CommandId}; acknowledging to prevent infinite loop.",
                        message.CommandId);
                    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ct);
                    return;
                }
                await Task.Delay(TimeSpan.FromMilliseconds(300 * attempt), ct);
            }
        }
    }
}
