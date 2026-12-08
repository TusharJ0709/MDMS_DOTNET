using System.Text;
using System.Text.Json;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace MDMS.Infrastructure.Messaging;

public sealed class RabbitMqMeterCommandPublisher(
    IConfiguration config,
    ILogger<RabbitMqMeterCommandPublisher> logger) : IMeterCommandQueuePublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task PublishAsync(MeterCommandQueueMessage message, CancellationToken ct = default)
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

        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        await channel.ExchangeDeclareAsync(
            exchange: exchange,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            arguments: null,
            cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: ct);

        await channel.QueueBindAsync(
            queue: queue,
            exchange: exchange,
            routingKey: routingKey,
            arguments: null,
            cancellationToken: ct);

        var payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message, JsonOptions));
        var props = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json"
        };

        await channel.BasicPublishAsync(
            exchange: exchange,
            routingKey: routingKey,
            mandatory: false,
            basicProperties: props,
            body: payload,
            cancellationToken: ct);

        logger.LogInformation("Published meter command {CommandId} (Bulk={BulkRequestId}, Meter={MeterId}, Type={CommandType}) to {Exchange}/{Queue}.",
            message.CommandId, message.BulkRequestId, message.MeterId, message.CommandType, exchange, queue);
    }
}
