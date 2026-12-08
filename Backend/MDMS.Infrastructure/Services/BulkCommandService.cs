using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Services;

public sealed class BulkCommandService(
    ApplicationDbContext db,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope,
    IMeterCommandQueuePublisher publisher,
    IAuditLogger auditLogger,
    ILogger<BulkCommandService> logger) : IBulkCommandService
{
    private static readonly HashSet<string> AllowedCommandTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "PingMeter", "RequestLatestReading"
    };

    public async Task<BulkCommandSubmitResultDto> SubmitBulkCommandAsync(BulkCommandSubmitRequestDto request, CancellationToken ct = default)
    {
        if (currentUser.IsEndUser)
            return new BulkCommandSubmitResultDto(false, true, "End-users cannot issue bulk meter commands.", null);

        var commandType = AllowedCommandTypes.FirstOrDefault(c => c.Equals(request.CommandType?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (commandType is null)
            return new BulkCommandSubmitResultDto(false, false, "CommandType must be 'PingMeter' or 'RequestLatestReading'.", null);

        var meterIds = (request.MeterIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (meterIds.Count == 0)
            return new BulkCommandSubmitResultDto(false, false, "Select at least one meter.", null);

        var meters = await db.Meters
            .AsNoTracking()
            .Where(m => meterIds.Contains(m.Id))
            .ToListAsync(ct);

        var missing = meterIds.Except(meters.Select(m => m.Id), StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count > 0)
            return new BulkCommandSubmitResultDto(false, false, $"Unknown meter ID(s): {string.Join(", ", missing)}.", null);

        string? scopedZoneId = null;
        if (currentUser.IsZoneAdmin)
        {
            scopedZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (string.IsNullOrWhiteSpace(scopedZoneId) ||
                meters.Any(m => !string.Equals(m.ZoneId, scopedZoneId, StringComparison.OrdinalIgnoreCase)))
            {
                return new BulkCommandSubmitResultDto(false, true, "Access denied: one or more selected meters belong to another zone.", null);
            }
        }

        var now = DateTime.UtcNow;
        var bulkRequest = new BulkCommandRequest
        {
            Id = $"BLK-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            CommandType = commandType,
            RequestedByUserId = currentUser.DomainUserId ?? currentUser.IdentityUserId ?? "system",
            RequestedByEmail = currentUser.Email ?? "admin@mdms.local",
            ZoneId = scopedZoneId,
            TotalCount = meters.Count,
            SucceededCount = 0,
            FailedCount = 0,
            Status = "Pending",
            CreatedAt = now
        };

        var commands = meters.Select(m => new MeterCommand
        {
            Id = $"CMD-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            BulkCommandRequestId = bulkRequest.Id,
            MeterId = m.Id,
            ZoneId = m.ZoneId,
            CommandType = commandType,
            Status = "Pending",
            AttemptCount = 0,
            CreatedAt = now,
            UpdatedAt = now
        }).ToList();

        db.BulkCommandRequests.Add(bulkRequest);
        db.MeterCommands.AddRange(commands);
        await db.SaveChangesAsync(ct);

        try
        {
            foreach (var cmd in commands)
            {
                await publisher.PublishAsync(
                    new MeterCommandQueueMessage(cmd.Id, bulkRequest.Id, cmd.MeterId, cmd.CommandType), ct);
                cmd.Status = "Queued";
                cmd.UpdatedAt = DateTime.UtcNow;
            }
            bulkRequest.Status = "Queued";
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to publish bulk command request {BulkRequestId} to RabbitMQ.", bulkRequest.Id);
            foreach (var cmd in commands.Where(c => c.Status == "Pending"))
            {
                cmd.Status = "Failed";
                cmd.ErrorMessage = "Failed to enqueue command to RabbitMQ.";
                cmd.UpdatedAt = DateTime.UtcNow;
            }
            bulkRequest.FailedCount = commands.Count(c => c.Status == "Failed");
            bulkRequest.Status = bulkRequest.FailedCount == commands.Count ? "Failed" : "PartialFailure";
            bulkRequest.CompletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return new BulkCommandSubmitResultDto(false, false,
                "Could not publish commands to RabbitMQ. Verify RabbitMQ is running on localhost:5672.",
                MapRequest(bulkRequest), commands.Select(MapCommand).ToList());
        }

        await auditLogger.LogAsync("SubmitBulkMeterCommand",
            $"Bulk:{bulkRequest.Id} Type:{commandType} Count:{commands.Count}", "Success", ct);

        return new BulkCommandSubmitResultDto(true, false, null, MapRequest(bulkRequest), commands.Select(MapCommand).ToList());
    }

    public async Task<IReadOnlyList<BulkCommandRequestDto>> GetBulkRequestsAsync(CancellationToken ct = default)
    {
        var query = db.BulkCommandRequests.AsNoTracking().AsQueryable();

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            query = query.Where(r => r.ZoneId == adminZoneId);
        }

        var rows = await query.OrderByDescending(r => r.CreatedAt).Take(100).ToListAsync(ct);
        return rows.Select(MapRequest).ToList();
    }

    public async Task<(bool NotFound, bool Forbidden, BulkCommandRequestDto? Request)> GetBulkRequestByIdAsync(string requestId, CancellationToken ct = default)
    {
        var req = await db.BulkCommandRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == requestId.Trim(), ct);
        if (req is null) return (true, false, null);

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (!string.Equals(req.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                return (false, true, null);
        }

        return (false, false, MapRequest(req));
    }

    public async Task<(bool NotFound, bool Forbidden, IReadOnlyList<MeterCommandDto> Items)> GetCommandsForRequestAsync(string requestId, CancellationToken ct = default)
    {
        var (notFound, forbidden, _) = await GetBulkRequestByIdAsync(requestId, ct);
        if (notFound) return (true, false, []);
        if (forbidden) return (false, true, []);

        var items = await db.MeterCommands
            .AsNoTracking()
            .Where(c => c.BulkCommandRequestId == requestId.Trim())
            .OrderBy(c => c.MeterId)
            .ToListAsync(ct);

        return (false, false, items.Select(MapCommand).ToList());
    }

    private static BulkCommandRequestDto MapRequest(BulkCommandRequest r) =>
        new(r.Id, r.CommandType, r.RequestedByUserId, r.RequestedByEmail, r.ZoneId,
            r.TotalCount, r.SucceededCount, r.FailedCount, r.Status, r.CreatedAt, r.CompletedAt);

    private static MeterCommandDto MapCommand(MeterCommand c) =>
        new(c.Id, c.BulkCommandRequestId, c.MeterId, c.ZoneId, c.CommandType,
            c.Status, c.AttemptCount, c.ResultPayload, c.ErrorMessage, c.CreatedAt, c.UpdatedAt);
}
