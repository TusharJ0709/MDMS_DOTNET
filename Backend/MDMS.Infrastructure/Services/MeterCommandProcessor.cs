using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Services;

public sealed class MeterCommandProcessor(
    ApplicationDbContext db,
    ISimulatedMeterCommandHandler handler,
    ILogger<MeterCommandProcessor> logger) : IMeterCommandProcessor
{
    public async Task ProcessAsync(MeterCommandQueueMessage message, CancellationToken ct = default)
    {
        var cmd = await db.MeterCommands.FirstOrDefaultAsync(c => c.Id == message.CommandId, ct);
        if (cmd is null)
        {
            logger.LogWarning("MeterCommand {CommandId} not found in database; skipping.", message.CommandId);
            return;
        }

        // Idempotency guard: skip duplicate deliveries once already completed
        if (cmd.Status.Equals("Succeeded", StringComparison.OrdinalIgnoreCase) ||
            cmd.Status.Equals("Failed", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogInformation("MeterCommand {CommandId} already in terminal state '{Status}'; skipping duplicate message.",
                cmd.Id, cmd.Status);
            return;
        }

        cmd.Status = "Processing";
        cmd.AttemptCount += 1;
        cmd.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var (succeeded, payload, error) = await handler.ExecuteAsync(cmd.MeterId, cmd.CommandType, ct);

        cmd.Status = succeeded ? "Succeeded" : "Failed";
        cmd.ResultPayload = payload;
        cmd.ErrorMessage = error;
        cmd.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var bulk = await db.BulkCommandRequests.FirstOrDefaultAsync(b => b.Id == cmd.BulkCommandRequestId, ct);
        if (bulk is not null)
        {
            var stats = await db.MeterCommands
                .AsNoTracking()
                .Where(c => c.BulkCommandRequestId == bulk.Id)
                .GroupBy(c => c.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync(ct);

            var succeededCount = stats.Where(s => s.Status == "Succeeded").Sum(s => s.Count);
            var failedCount = stats.Where(s => s.Status == "Failed").Sum(s => s.Count);
            bulk.SucceededCount = succeededCount;
            bulk.FailedCount = failedCount;

            if (succeededCount + failedCount >= bulk.TotalCount)
            {
                bulk.CompletedAt ??= DateTime.UtcNow;
                bulk.Status = failedCount == 0
                    ? "Completed"
                    : (succeededCount == 0 ? "Failed" : "PartialFailure");
            }
            else
            {
                bulk.Status = "Processing";
            }

            await db.SaveChangesAsync(ct);
        }

        logger.LogInformation("Processed MeterCommand {CommandId} (Meter={MeterId}, Type={CommandType}) -> {Status}.",
            cmd.Id, cmd.MeterId, cmd.CommandType, cmd.Status);
    }
}
