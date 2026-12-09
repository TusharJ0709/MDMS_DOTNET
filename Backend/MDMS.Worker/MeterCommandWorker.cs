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

public sealed class MeterCommandWorker(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<MeterCommandWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMq:Host"] ?? "localhost",
            Port = configuration.GetValue("RabbitMq:Port", 5672),
            UserName = configuration["RabbitMq:User"] ?? "guest",
            Password = configuration["RabbitMq:Password"] ?? "guest",
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
        };
        var exchange = configuration["RabbitMq:Exchange"] ?? "mdms.meter.commands";
        var queue = configuration["RabbitMq:Queue"] ?? "mdms.meter.commands";
        var routingKey = configuration["RabbitMq:RoutingKey"] ?? "meter.command";
        var maxRetries = Math.Clamp(configuration.GetValue("RabbitMq:MaxRetries", 3), 0, 10);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await channel.ExchangeDeclareAsync(exchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: stoppingToken);
                await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
                await channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: stoppingToken);
                await channel.BasicQosAsync(0, 1, global: false, cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, delivery) =>
                {
                    var tag = delivery.DeliveryTag;
                    var payload = Encoding.UTF8.GetString(delivery.Body.Span);
                    MeterCommandMessageDto? message;
                    try { message = JsonSerializer.Deserialize<MeterCommandMessageDto>(payload); }
                    catch (JsonException ex)
                    {
                        logger.LogError(ex, "Discarding malformed meter command message.");
                        await channel.BasicAckAsync(tag, multiple: false, stoppingToken);
                        return;
                    }

                    if (message is null || string.IsNullOrWhiteSpace(message.CommandId))
                    {
                        logger.LogWarning("Discarding meter command message without a command ID.");
                        await channel.BasicAckAsync(tag, multiple: false, stoppingToken);
                        return;
                    }

                    try
                    {
                        using var scope = scopeFactory.CreateScope();
                        var processor = scope.ServiceProvider.GetRequiredService<IMeterCommandProcessor>();
                        await processor.ProcessAsync(message.CommandId, stoppingToken);
                        await channel.BasicAckAsync(tag, multiple: false, stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Meter command {CommandId} processing failed on retry {RetryCount}.", message.CommandId, message.RetryCount);
                        try
                        {
                            if (message.RetryCount < maxRetries)
                            {
                                await Task.Delay(TimeSpan.FromMilliseconds(500 * (message.RetryCount + 1)), stoppingToken);
                                using var retryScope = scopeFactory.CreateScope();
                                var publisher = retryScope.ServiceProvider.GetRequiredService<IMeterCommandPublisher>();
                                await publisher.PublishAsync(message.CommandId, message.RetryCount + 1, stoppingToken);
                            }
                            else
                            {
                                using var failScope = scopeFactory.CreateScope();
                                var processor = failScope.ServiceProvider.GetRequiredService<IMeterCommandProcessor>();
                                await processor.FailAsync(message.CommandId, "Command processing failed after the allowed retries.", stoppingToken);
                            }

                            await channel.BasicAckAsync(tag, multiple: false, stoppingToken);
                        }
                        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception retryError)
                        {
                            logger.LogError(retryError, "Could not persist or requeue meter command {CommandId}; returning message to queue.", message.CommandId);
                            await channel.BasicNackAsync(tag, multiple: false, requeue: true, stoppingToken);
                            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                        }
                    }
                };

                await channel.BasicConsumeAsync(queue, autoAck: false, consumer, stoppingToken);
                logger.LogInformation("MDMS.Worker is consuming queue {Queue}.", queue);
                await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "RabbitMQ connection or consumer failed; retrying in five seconds.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
