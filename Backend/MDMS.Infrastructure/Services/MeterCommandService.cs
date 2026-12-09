using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class MeterCommandService(
    ApplicationDbContext db,
    ICurrentUserContext currentUser,
    ZoneScopeResolver zoneScope,
    IAuditLogger auditLogger) : IMeterCommandService
{
    public async Task<EntityCommandResultDto> CreateMeterAsync(CreateMeterRequestDto request, CancellationToken ct = default)
    {
        var adminZoneId = currentUser.IsZoneAdmin ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct) : null;
        var effectiveZoneId = currentUser.IsZoneAdmin ? adminZoneId : request.ZoneId?.Trim();

        if (string.IsNullOrWhiteSpace(effectiveZoneId))
            return new EntityCommandResultDto(false, "A valid Zone is required.", null);

        if (string.IsNullOrWhiteSpace(request.OwnerId) || string.IsNullOrWhiteSpace(request.Address))
            return new EntityCommandResultDto(false, "Owner and installation address are required.", null);

        if (request.InitialReading < 0)
            return new EntityCommandResultDto(false, "Initial reading cannot be negative.", null);

        var zone = await db.Zones.FirstOrDefaultAsync(z => z.Id == effectiveZoneId, ct);
        if (zone is null)
            return new EntityCommandResultDto(false, "Selected zone does not exist.", null);

        var ownerInput = request.OwnerId.Trim();
        var owner = await db.AppUsers.FirstOrDefaultAsync(
            u => u.Id == ownerInput || u.Email.ToLower() == ownerInput.ToLower(), ct);
        if (owner is null)
            return new EntityCommandResultDto(false, "Selected customer does not exist. Register the customer in this zone first.", null);

        if (!string.Equals(owner.Role, "end-user", StringComparison.OrdinalIgnoreCase))
            return new EntityCommandResultDto(false, "A meter can only be assigned to a registered End-User customer.", null);

        if (!string.Equals(owner.Status, "Active", StringComparison.OrdinalIgnoreCase))
            return new EntityCommandResultDto(false, "The selected customer account is inactive. Activate it before provisioning a meter.", null);

        // Enforce meter-zone consistency: owner belonging to another zone cannot own a meter in a different zone
        if (string.IsNullOrWhiteSpace(owner.ZoneId) ||
            !string.Equals(owner.ZoneId, zone.Id, StringComparison.OrdinalIgnoreCase))
        {
            return new EntityCommandResultDto(false, $"Consumer '{owner.Email}' belongs to zone '{owner.ZoneId}', not '{zone.Id}'.", null);
        }

        var meterId = string.IsNullOrWhiteSpace(request.MeterId)
            ? $"MTR-{Guid.NewGuid():N}"[..16].ToUpperInvariant()
            : request.MeterId.Trim().ToUpperInvariant();

        if (await db.Meters.AnyAsync(m => m.Id == meterId, ct))
            return new EntityCommandResultDto(false, $"Meter ID '{meterId}' already exists.", null);

        var meter = new Meter
        {
            Id = meterId,
            OwnerId = owner.Id,
            OwnerName = owner.Name,
            ZoneId = zone.Id,
            ZoneName = zone.Name,
            Status = "Active",
            LastReading = request.InitialReading,
            LastReadingAt = DateTime.UtcNow,
            InstalledDate = request.InstalledDate ?? DateOnly.FromDateTime(DateTime.UtcNow),
            TariffCategory = string.IsNullOrWhiteSpace(request.TariffCategory) ? "Domestic LT-1" : request.TariffCategory.Trim(),
            Address = request.Address.Trim(),
            Version = 1
        };

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;

            db.Meters.Add(meter);
            zone.MeterCount += 1;
            owner.MeterCount = (owner.MeterCount ?? 0) + 1;

            await db.SaveChangesAsync(ct);
            if (tx is not null)
                await tx.CommitAsync(ct);

            await auditLogger.LogAsync("CreateMeter", $"Meter:{meter.Id} (Zone:{zone.Id}, Owner:{owner.Id})", "Success", ct);

            return new EntityCommandResultDto(true, null, meter.Id);
        });
    }

    public async Task<EntityCommandResultDto> UpdateMeterAsync(string meterId, UpdateMeterRequestDto request, CancellationToken ct = default)
    {
        var meter = await db.Meters.FirstOrDefaultAsync(m => m.Id == meterId, ct);
        if (meter is null)
            return new EntityCommandResultDto(false, "Meter not found.", null);

        if (request.ExpectedVersion.HasValue && meter.Version != request.ExpectedVersion.Value)
            return new EntityCommandResultDto(false, "Meter was modified by another user. Please refresh and try again.", meterId);

        var adminZoneId = currentUser.IsZoneAdmin ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct) : null;
        if (currentUser.IsZoneAdmin && (string.IsNullOrWhiteSpace(adminZoneId) ||
            !string.Equals(meter.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase)))
        {
            return new EntityCommandResultDto(false, "Access denied: meter belongs to another zone.", meterId);
        }

        var targetZoneId = currentUser.IsZoneAdmin ? meter.ZoneId : (request.ZoneId?.Trim() ?? meter.ZoneId);
        var zone = await db.Zones.FirstOrDefaultAsync(z => z.Id == targetZoneId, ct);
        if (zone is null)
            return new EntityCommandResultDto(false, "Target zone not found.", meterId);

        if (string.IsNullOrWhiteSpace(request.OwnerId))
            return new EntityCommandResultDto(false, "A registered customer must be selected.", meterId);

        var ownerInput = request.OwnerId.Trim();
        var owner = await db.AppUsers.FirstOrDefaultAsync(
            u => u.Id == ownerInput || u.Email.ToLower() == ownerInput.ToLower(), ct);
        if (owner is null)
            return new EntityCommandResultDto(false, "Selected consumer not found.", meterId);

        if (!string.Equals(owner.Role, "end-user", StringComparison.OrdinalIgnoreCase))
            return new EntityCommandResultDto(false, "Meters can only be assigned to End-User customers.", meterId);

        if (!string.Equals(owner.Status, "Active", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(owner.Id, meter.OwnerId, StringComparison.OrdinalIgnoreCase))
            return new EntityCommandResultDto(false, "Meters can only be reassigned to active customers.", meterId);

        if (string.IsNullOrWhiteSpace(owner.ZoneId) ||
            !string.Equals(owner.ZoneId, zone.Id, StringComparison.OrdinalIgnoreCase))
        {
            return new EntityCommandResultDto(false, $"Consumer '{owner.Email}' belongs to zone '{owner.ZoneId}', not '{zone.Id}'.", meterId);
        }

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(ct)
                : null;

            if (!string.Equals(meter.OwnerId, owner.Id, StringComparison.OrdinalIgnoreCase))
            {
                var prevOwner = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == meter.OwnerId, ct);
                if (prevOwner is not null && (prevOwner.MeterCount ?? 0) > 0) prevOwner.MeterCount -= 1;
                owner.MeterCount = (owner.MeterCount ?? 0) + 1;
            }

            if (!string.Equals(meter.ZoneId, zone.Id, StringComparison.OrdinalIgnoreCase))
            {
                var prevZone = await db.Zones.FirstOrDefaultAsync(z => z.Id == meter.ZoneId, ct);
                if (prevZone is not null && prevZone.MeterCount > 0) prevZone.MeterCount -= 1;
                zone.MeterCount += 1;
            }

            meter.OwnerId = owner.Id;
            meter.OwnerName = owner.Name;
            meter.ZoneId = zone.Id;
            meter.ZoneName = zone.Name;
            meter.TariffCategory = string.IsNullOrWhiteSpace(request.TariffCategory) ? meter.TariffCategory : request.TariffCategory.Trim();
            meter.Address = string.IsNullOrWhiteSpace(request.Address) ? meter.Address : request.Address.Trim();
            meter.Status = string.IsNullOrWhiteSpace(request.Status) ? meter.Status : request.Status.Trim();
            meter.Version += 1;

            try
            {
                await db.SaveChangesAsync(ct);
                if (tx is not null)
                    await tx.CommitAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return new EntityCommandResultDto(false, "Meter was modified concurrently. Please refresh and try again.", meterId);
            }

            await auditLogger.LogAsync("UpdateMeter", $"Meter:{meter.Id} (Zone:{zone.Id})", "Success", ct);

            return new EntityCommandResultDto(true, null, meter.Id);
        });
    }

    public async Task<EntityCommandResultDto> ToggleMeterStatusAsync(string meterId, CancellationToken ct = default)
    {
        var meter = await db.Meters.FirstOrDefaultAsync(m => m.Id == meterId, ct);
        if (meter is null)
            return new EntityCommandResultDto(false, "Meter not found.", null);

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (string.IsNullOrWhiteSpace(adminZoneId) ||
                !string.Equals(meter.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
            {
                return new EntityCommandResultDto(false, "Access denied: meter belongs to another zone.", meterId);
            }
        }

        meter.Status = string.Equals(meter.Status, "Active", StringComparison.OrdinalIgnoreCase)
            ? "Inactive"
            : "Active";
        meter.Version += 1;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new EntityCommandResultDto(false, "Meter was modified concurrently. Please refresh and try again.", meterId);
        }

        await auditLogger.LogAsync("ToggleMeterStatus", $"Meter:{meter.Id} -> {meter.Status}", "Success", ct);

        return new EntityCommandResultDto(true, null, meter.Id);
    }
}
