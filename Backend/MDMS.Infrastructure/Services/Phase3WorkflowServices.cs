using System.Data;
using System.Globalization;
using System.Text.Json;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace MDMS.Infrastructure.Services;

internal sealed record MeterPeriodUsage(
    Meter Meter,
    DateOnly MonthStart,
    decimal OpeningReading,
    decimal ClosingReading,
    decimal ConsumptionKwh,
    IReadOnlyList<MeterReading> DailyReadings);

internal static class MeterPeriodCalculator
{
    public static async Task<MeterPeriodUsage?> CalculateAsync(
        ApplicationDbContext db,
        string meterId,
        string month,
        CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var monthStart))
            return null;

        var meter = await db.Meters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == meterId, ct);
        if (meter is null) return null;

        var nextMonth = monthStart.AddMonths(1);
        var periodReadings = await db.Readings.AsNoTracking()
            .Where(r => r.MeterId == meterId && r.Date >= monthStart && r.Date < nextMonth)
            .OrderBy(r => r.Date)
            .ThenBy(r => r.Id)
            .ToListAsync(ct);
        if (periodReadings.Count == 0) return null;

        var previousReading = await db.Readings.AsNoTracking()
            .Where(r => r.MeterId == meterId && r.Date < monthStart)
            .OrderByDescending(r => r.Date)
            .ThenByDescending(r => r.Id)
            .Select(r => (double?)r.Reading)
            .FirstOrDefaultAsync(ct);

        var first = periodReadings[0];
        var opening = (decimal)(previousReading ?? (first.Reading - first.Difference));
        var closing = (decimal)periodReadings[^1].Reading;
        var consumption = closing - opening;
        if (consumption < 0m || periodReadings.Any(r => r.Difference < 0d))
            throw new InvalidOperationException("Meter readings decrease during the selected billing period.");

        return new MeterPeriodUsage(meter, monthStart, opening, closing, consumption, periodReadings);
    }
}

public sealed class BillingWorkflowService(
    ApplicationDbContext db,
    IConfiguration configuration) : IBillingWorkflowService
{
    public async Task<BillingWorkflowResultDto> GenerateBillAsync(string meterId, string month, CancellationToken ct = default)
    {
        meterId = meterId.Trim();
        if (string.IsNullOrWhiteSpace(meterId)) return Fail("Meter is required.");
        if (!DateOnly.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var period))
            return Fail("Month must use YYYY-MM format.");

        if (await db.Bills.AnyAsync(b => b.MeterId == meterId && b.Month == month, ct))
            return Fail("A bill already exists for this meter and billing period.");

        var usage = await MeterPeriodCalculator.CalculateAsync(db, meterId, month, ct);
        if (usage is null) return Fail("Meter or readings for the selected billing period were not found.");

        var tariff = configuration.GetValue<decimal>("Billing:RatePerKwh", 5m);
        if (tariff <= 0m) return Fail("Billing:RatePerKwh must be greater than zero.");

        var amount = decimal.Round(usage.ConsumptionKwh * tariff, 2, MidpointRounding.AwayFromZero);
        var bill = new Bill
        {
            Id = $"bill-{meterId}-{month}",
            UserId = usage.Meter.OwnerId,
            MeterId = meterId,
            Month = month,
            OpeningReading = usage.OpeningReading,
            ClosingReading = usage.ClosingReading,
            ConsumptionKwh = usage.ConsumptionKwh,
            TariffPerKwh = tariff,
            Amount = amount,
            DueDate = period.AddMonths(1).AddDays(9),
            Status = "Unpaid"
        };

        var now = DateTime.UtcNow;
        foreach (var reading in usage.DailyReadings)
        {
            var dailyUsage = (decimal)reading.Difference;
            db.BillDays.Add(new BillDay
            {
                Id = $"billday-{meterId}-{reading.Date:yyyy-MM-dd}",
                BillId = bill.Id,
                Date = reading.Date,
                Reading = reading.Reading,
                Consumption = reading.Difference,
                Cost = decimal.Round(dailyUsage * tariff, 2, MidpointRounding.AwayFromZero)
            });
        }

        db.Bills.Add(bill);
        try
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
                : null;

            if (usage.ConsumptionKwh > configuration.GetValue<decimal>("Alerts:HighConsumptionThresholdKwh", 200m))
            {
                var exists = await db.Alerts.AnyAsync(a => a.MeterId == meterId && a.BillingMonth == month, ct);
                if (!exists)
                {
                    db.Alerts.Add(new Alert
                    {
                        Id = $"high-consumption-{meterId}-{month}",
                        ZoneId = usage.Meter.ZoneId,
                        ZoneName = usage.Meter.ZoneName,
                        MeterId = meterId,
                        Title = "High consumption detected",
                        Severity = "High",
                        Status = "Open",
                        CreatedAt = now,
                        ConsumptionKwh = usage.ConsumptionKwh,
                        ThresholdKwh = configuration.GetValue<decimal>("Alerts:HighConsumptionThresholdKwh", 200m),
                        BillingMonth = month
                    });
                }
            }

            await db.SaveChangesAsync(ct);
            if (tx is not null) await tx.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            if (await db.Bills.AsNoTracking().AnyAsync(b => b.MeterId == meterId && b.Month == month, ct))
                return Fail("A bill already exists for this meter and billing period.");
            throw;
        }

        var billDays = usage.DailyReadings.Select(r => new BillDayDto(
            $"billday-{meterId}-{r.Date:yyyy-MM-dd}", r.Date, r.Reading, r.Difference,
            decimal.Round((decimal)r.Difference * tariff, 2, MidpointRounding.AwayFromZero))).ToArray();
        var details = new BillDetailsDto(bill.Id, bill.UserId, bill.MeterId, bill.Month, bill.Amount,
            bill.DueDate, bill.Status, bill.PaidOn, billDays, bill.OpeningReading, bill.ClosingReading,
            bill.ConsumptionKwh, bill.TariffPerKwh);

        var threshold = configuration.GetValue<decimal>("Alerts:HighConsumptionThresholdKwh", 200m);
        var created = usage.ConsumptionKwh > threshold
            && await db.Alerts.AnyAsync(a => a.MeterId == meterId && a.BillingMonth == month, ct);
        return new BillingWorkflowResultDto(true, null, details, created);
    }

    private static BillingWorkflowResultDto Fail(string error) => new(false, error, null);
}

public sealed class HighConsumptionAlertService(ApplicationDbContext db, IConfiguration configuration) : IHighConsumptionAlertService
{
    public async Task<HighConsumptionEvaluationDto?> EvaluateAsync(string meterId, string month, CancellationToken ct = default)
    {
        var usage = await MeterPeriodCalculator.CalculateAsync(db, meterId.Trim(), month, ct);
        if (usage is null) return null;

        var threshold = configuration.GetValue<decimal>("Alerts:HighConsumptionThresholdKwh", 200m);
        if (usage.ConsumptionKwh <= threshold)
            return new HighConsumptionEvaluationDto(false, meterId, month, usage.ConsumptionKwh, threshold, null);

        var existing = await db.Alerts.FirstOrDefaultAsync(a => a.MeterId == meterId && a.BillingMonth == month, ct);
        if (existing is not null)
            return new HighConsumptionEvaluationDto(false, meterId, month, usage.ConsumptionKwh, threshold, existing.Id);

        var alert = new Alert
        {
            Id = $"high-consumption-{meterId}-{month}",
            ZoneId = usage.Meter.ZoneId,
            ZoneName = usage.Meter.ZoneName,
            MeterId = meterId,
            Title = "High consumption detected",
            Severity = "High",
            Status = "Open",
            CreatedAt = DateTime.UtcNow,
            ConsumptionKwh = usage.ConsumptionKwh,
            ThresholdKwh = threshold,
            BillingMonth = month
        };
        db.Alerts.Add(alert);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            var concurrent = await db.Alerts.AsNoTracking().FirstOrDefaultAsync(a => a.MeterId == meterId && a.BillingMonth == month, ct);
            if (concurrent is null) throw;
            return new HighConsumptionEvaluationDto(false, meterId, month, usage.ConsumptionKwh, threshold, concurrent.Id);
        }
        return new HighConsumptionEvaluationDto(true, meterId, month, usage.ConsumptionKwh, threshold, alert.Id);
    }

    public async Task<IReadOnlyList<HighConsumptionAlertDto>> GetAlertsAsync(string? userId, string? zoneId, CancellationToken ct = default)
    {
        var query = db.Alerts.AsNoTracking().Where(a => a.BillingMonth != null);
        if (!string.IsNullOrWhiteSpace(zoneId)) query = query.Where(a => a.ZoneId == zoneId.Trim());
        if (!string.IsNullOrWhiteSpace(userId))
            query = query.Where(a => db.Meters.Any(m => m.Id == a.MeterId && m.OwnerId == userId.Trim()));

        return await query.OrderByDescending(a => a.CreatedAt)
            .Select(a => new HighConsumptionAlertDto(a.Id, a.MeterId, a.ZoneId, a.ZoneName,
                a.BillingMonth!, a.ConsumptionKwh ?? 0m, a.ThresholdKwh ?? 0m, a.Status, a.CreatedAt))
            .ToListAsync(ct);
    }
}

public sealed class MockPaymentGateway(IConfiguration configuration) : IMockPaymentGateway
{
    public Task<bool> AttemptAsync(string method, decimal amount, CancellationToken cancellationToken = default)
    {
        var failureRate = Math.Clamp(configuration.GetValue<double>("Payments:MockFailureRate", 0.15), 0d, 1d);
        return Task.FromResult(Random.Shared.NextDouble() >= failureRate);
    }
}

public sealed class PaymentWorkflowService(
    ApplicationDbContext db,
    IMockPaymentGateway gateway) : IPaymentWorkflowService
{
    private static readonly HashSet<string> AllowedMethods = new(StringComparer.OrdinalIgnoreCase) { "UPI", "Card", "Net Banking" };

    public async Task<MockPaymentResultDto> PayAsync(string billId, string userId, string method, CancellationToken ct = default)
    {
        method = method.Trim();
        if (!AllowedMethods.Contains(method)) return Failed("Select UPI, Card, or Net Banking.", "Unpaid");

        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var bill = await db.Bills.FirstOrDefaultAsync(b => b.Id == billId && b.UserId == userId, ct);
        if (bill is null) return Failed("Bill was not found for this account.", "Unpaid");

        var succeeded = await db.PaymentTransactions.AnyAsync(p => p.BillId == billId && p.Status == "Succeeded", ct);
        if (succeeded || string.Equals(bill.Status, "Paid", StringComparison.OrdinalIgnoreCase))
            return Failed("This bill has already been paid.", bill.Status);

        var success = await gateway.AttemptAsync(method, bill.Amount, ct);
        var transaction = new PaymentTransaction
        {
            BillId = bill.Id,
            UserId = userId,
            ReferenceNumber = $"MDMS-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}",
            Amount = bill.Amount,
            Method = AllowedMethods.First(m => string.Equals(m, method, StringComparison.OrdinalIgnoreCase)),
            Status = success ? "Succeeded" : "Failed",
            CreatedAt = DateTime.UtcNow
        };
        db.PaymentTransactions.Add(transaction);
        bill.Status = success ? "Paid" : "Unpaid";
        bill.PaidOn = success ? DateOnly.FromDateTime(DateTime.UtcNow) : null;
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        var dto = new PaymentTransactionDto(transaction.Id, bill.Id, transaction.ReferenceNumber,
            transaction.Amount, transaction.Method, transaction.Status, transaction.CreatedAt);
        return new MockPaymentResultDto(success, success ? null : "The simulated payment was declined. The bill remains unpaid.", dto, bill.Status);
    }

    public async Task<IReadOnlyList<PaymentTransactionDto>> GetTransactionsAsync(string billId, CancellationToken ct = default) =>
        await db.PaymentTransactions.AsNoTracking().Where(p => p.BillId == billId)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new PaymentTransactionDto(p.Id, p.BillId, p.ReferenceNumber, p.Amount, p.Method, p.Status, p.CreatedAt))
            .ToListAsync(ct);

    private static MockPaymentResultDto Failed(string error, string status) => new(false, error, null, status);
}

public sealed class RabbitMqCommandPublisher(IConfiguration configuration, ILogger<RabbitMqCommandPublisher> logger) : IMeterCommandPublisher
{
    public async Task PublishAsync(string commandId, int retryCount = 0, CancellationToken ct = default)
    {
        var host = configuration["RabbitMq:Host"] ?? "localhost";
        var factory = new ConnectionFactory
        {
            HostName = host,
            Port = configuration.GetValue("RabbitMq:Port", 5672),
            UserName = configuration["RabbitMq:User"] ?? "guest",
            Password = configuration["RabbitMq:Password"] ?? "guest",
            AutomaticRecoveryEnabled = true
        };
        var exchange = configuration["RabbitMq:Exchange"] ?? "mdms.meter.commands";
        var queue = configuration["RabbitMq:Queue"] ?? "mdms.meter.commands";
        var routingKey = configuration["RabbitMq:RoutingKey"] ?? "meter.command";
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: ct);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: ct);

        var message = new MeterCommandMessageDto(commandId, retryCount);
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = commandId
        };
        await channel.BasicPublishAsync(exchange, routingKey, mandatory: true, basicProperties: properties, body, ct);
        logger.LogInformation("Published meter command {CommandId} (attempt {RetryCount}) to RabbitMQ.", commandId, retryCount);
    }
}

public sealed class BulkMeterCommandService(
    ApplicationDbContext db,
    IMeterCommandPublisher publisher,
    ILogger<BulkMeterCommandService> logger) : IBulkMeterCommandService
{
    private static readonly HashSet<string> CommandTypes = new(StringComparer.OrdinalIgnoreCase)
        { "Ping Meter", "Request Latest Reading" };

    public async Task<BulkCommandSubmissionResultDto> SubmitAsync(
        IReadOnlyList<string> meterIds, string commandType, string requestedBy, string? zoneId, CancellationToken ct = default)
    {
        var ids = meterIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (ids.Length is < 1 or > 200) return Fail("Select between 1 and 200 meters.");
        if (!CommandTypes.Contains(commandType)) return Fail("Select Ping Meter or Request Latest Reading.");

        var meters = await db.Meters.AsNoTracking().Where(m => ids.Contains(m.Id)).ToListAsync(ct);
        if (meters.Count != ids.Length) return Fail("One or more selected meters were not found.");
        if (meters.Any(m => !string.Equals(m.Status, "Active", StringComparison.OrdinalIgnoreCase)))
            return Fail("All selected meters must be active.");
        if (!string.IsNullOrWhiteSpace(zoneId) && meters.Any(m => !string.Equals(m.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase)))
            return Fail("A selected meter is outside the assigned zone.");

        var normalizedType = CommandTypes.First(x => string.Equals(x, commandType, StringComparison.OrdinalIgnoreCase));
        var request = new BulkCommandRequest
        {
            RequestedBy = requestedBy,
            ZoneId = zoneId,
            CommandType = normalizedType,
            Status = "Pending",
            CommandCount = ids.Length,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        var commands = meters.Select(m => new MeterCommand
        {
            BulkCommandRequestId = request.Id,
            MeterId = m.Id,
            CommandType = normalizedType,
            Status = "Pending",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        }).ToList();
        db.BulkCommandRequests.Add(request);
        db.MeterCommands.AddRange(commands);
        await db.SaveChangesAsync(ct);

        string? publishError = null;
        foreach (var command in commands)
        {
            try
            {
                await publisher.PublishAsync(command.Id, cancellationToken: ct);
                await db.MeterCommands.Where(c => c.Id == command.Id && c.Status == "Pending")
                    .ExecuteUpdateAsync(update => update.SetProperty(c => c.Status, "Queued")
                        .SetProperty(c => c.UpdatedAt, DateTime.UtcNow), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Could not publish meter command {CommandId}.", command.Id);
                publishError = "The request was saved, but RabbitMQ could not queue every command. Retry the pending commands when messaging is available.";
                break;
            }
        }

        await RefreshRequestStatusAsync(request.Id, ct);
        var result = await GetRequestAsync(request.Id, ct);
        return new BulkCommandSubmissionResultDto(publishError is null, publishError, result);
    }

    public Task<BulkCommandRequestResultDto?> GetRequestAsync(string requestId, CancellationToken ct = default) =>
        BuildRequestAsync(requestId, ct);

    public async Task<IReadOnlyList<MeterCommandResultDto>?> GetCommandsAsync(string requestId, CancellationToken ct = default)
    {
        if (!await db.BulkCommandRequests.AnyAsync(r => r.Id == requestId, ct)) return null;
        return await db.MeterCommands.AsNoTracking().Where(c => c.BulkCommandRequestId == requestId)
            .OrderBy(c => c.MeterId)
            .Select(c => new MeterCommandResultDto(c.Id, c.MeterId, c.CommandType, c.Status,
                c.AttemptCount, c.Result, c.CreatedAt, c.UpdatedAt, c.CompletedAt))
            .ToListAsync(ct);
    }

    public async Task<(bool Succeeded, string? Error)> RetryPendingAsync(string requestId, string? zoneId, CancellationToken ct = default)
    {
        var request = await db.BulkCommandRequests.FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null) return (false, "Command request was not found.");
        if (!string.IsNullOrWhiteSpace(zoneId) && !string.Equals(request.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase))
            return (false, "Command request is outside the assigned zone.");

        var pending = await db.MeterCommands.Where(c => c.BulkCommandRequestId == requestId && c.Status == "Pending")
            .ToListAsync(ct);
        foreach (var command in pending)
        {
            try
            {
                await publisher.PublishAsync(command.Id, cancellationToken: ct);
                await db.MeterCommands.Where(c => c.Id == command.Id && c.Status == "Pending")
                    .ExecuteUpdateAsync(update => update.SetProperty(c => c.Status, "Queued")
                        .SetProperty(c => c.UpdatedAt, DateTime.UtcNow), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Could not republish pending meter command {CommandId}.", command.Id);
                return (false, "RabbitMQ could not queue all pending commands. Try again when messaging is available.");
            }
        }
        await RefreshRequestStatusAsync(requestId, ct);
        return (true, null);
    }

    private async Task<BulkCommandRequestResultDto?> BuildRequestAsync(string requestId, CancellationToken ct)
    {
        var request = await db.BulkCommandRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null) return null;
        var commands = await GetCommandsAsync(requestId, ct) ?? [];
        return new BulkCommandRequestResultDto(request.Id, request.CommandType, request.Status, request.CommandCount,
            commands.Count(c => c.Status == "Succeeded"), commands.Count(c => c.Status == "Failed"),
            request.CreatedAt, request.UpdatedAt, commands);
    }

    private async Task RefreshRequestStatusAsync(string requestId, CancellationToken ct)
    {
        var statuses = await db.MeterCommands.AsNoTracking().Where(c => c.BulkCommandRequestId == requestId)
            .Select(c => c.Status).ToListAsync(ct);
        var status = statuses.All(s => s == "Succeeded") ? "Succeeded"
            : statuses.All(s => s == "Failed") ? "Failed"
            : statuses.Any(s => s == "Processing") ? "Processing"
            : statuses.Any(s => s == "Pending") ? "Pending"
            : statuses.Any(s => s == "Queued") ? "Queued" : "Failed";
        await db.BulkCommandRequests.Where(r => r.Id == requestId)
            .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, status)
                .SetProperty(r => r.UpdatedAt, DateTime.UtcNow), ct);
    }

    private static BulkCommandSubmissionResultDto Fail(string error) => new(false, error, null);
}

public sealed class MeterCommandProcessor(ApplicationDbContext db, ILogger<MeterCommandProcessor> logger) : IMeterCommandProcessor
{
    public async Task ProcessAsync(string commandId, CancellationToken ct = default)
    {
        var command = await db.MeterCommands.FirstOrDefaultAsync(c => c.Id == commandId, ct);
        if (command is null || command.Status is "Succeeded" or "Failed") return;

        command.Status = "Processing";
        command.AttemptCount++;
        command.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var meter = await db.Meters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == command.MeterId, ct);
        if (meter is null)
        {
            Complete(command, false, "Meter was not found.");
        }
        else if (command.CommandType == "Ping Meter")
        {
            Complete(command, string.Equals(meter.Status, "Active", StringComparison.OrdinalIgnoreCase),
                string.Equals(meter.Status, "Active", StringComparison.OrdinalIgnoreCase)
                    ? "Meter is reachable." : "Meter is offline.");
        }
        else if (command.CommandType == "Request Latest Reading")
        {
            Complete(command, true, $"Latest stored reading: {meter.LastReading:0.###} kWh at {meter.LastReadingAt:O}.");
        }
        else
        {
            Complete(command, false, "Unsupported command type.");
        }

        await db.SaveChangesAsync(ct);
        await RefreshRequestStatusAsync(command.BulkCommandRequestId, ct);
        logger.LogInformation("Processed meter command {CommandId} with status {Status}.", command.Id, command.Status);
    }

    public async Task FailAsync(string commandId, string error, CancellationToken ct = default)
    {
        var command = await db.MeterCommands.FirstOrDefaultAsync(c => c.Id == commandId, ct);
        if (command is null || command.Status is "Succeeded" or "Failed") return;
        Complete(command, false, error);
        await db.SaveChangesAsync(ct);
        await RefreshRequestStatusAsync(command.BulkCommandRequestId, ct);
    }

    private static void Complete(MeterCommand command, bool succeeded, string result)
    {
        command.Status = succeeded ? "Succeeded" : "Failed";
        command.Result = result;
        command.UpdatedAt = DateTime.UtcNow;
        command.CompletedAt = DateTime.UtcNow;
    }

    private async Task RefreshRequestStatusAsync(string requestId, CancellationToken ct)
    {
        var request = await db.BulkCommandRequests.FirstOrDefaultAsync(r => r.Id == requestId, ct);
        if (request is null) return;
        var statuses = await db.MeterCommands.AsNoTracking().Where(c => c.BulkCommandRequestId == requestId)
            .Select(c => c.Status).ToListAsync(ct);
        request.Status = statuses.All(s => s == "Succeeded") ? "Succeeded"
            : statuses.All(s => s == "Failed") ? "Failed"
            : statuses.Any(s => s == "Processing") ? "Processing"
            : statuses.Any(s => s == "Pending") ? "Pending"
            : statuses.Any(s => s == "Queued") ? "Queued" : "Failed";
        request.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
