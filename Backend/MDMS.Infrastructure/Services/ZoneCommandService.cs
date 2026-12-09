using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class ZoneCommandService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    IAuditLogger auditLogger) : IZoneCommandService
{
    public async Task<ZoneCommandResultDto> CreateZoneAsync(CreateZoneRequestDto request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Location))
            return new ZoneCommandResultDto(false, "Zone name and location are required.", null);

        if (!IsValidIndiaLocation(request.Latitude, request.Longitude))
            return new ZoneCommandResultDto(false, "Select a valid place in India to set the zone map location.", null);

        var trimmedName = request.Name.Trim();
        if (await db.Zones.AnyAsync(z => z.Name.ToLower() == trimmedName.ToLower(), ct))
            return new ZoneCommandResultDto(false, $"A zone named '{trimmedName}' already exists.", null);

        var slug = trimmedName.ToLowerInvariant().Replace(" ", "-");
        var zoneId = $"zone-{slug}-{Guid.NewGuid().ToString("N")[..4]}";

        var strategy = db.Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var assignment = await ResolveAndAssignAdminAsync(zoneId, request.AdminId, null, ct);
            if (!assignment.Succeeded)
                return new ZoneCommandResultDto(false, assignment.Error, null);

            var zone = new Zone
            {
                Id = zoneId,
                Name = trimmedName,
                Location = request.Location.Trim(),
                Pincode = request.Pincode?.Trim() ?? string.Empty,
                Description = request.Description?.Trim() ?? string.Empty,
                Status = "Active",
                AdminId = assignment.AdminId,
                AdminName = assignment.AdminName,
                Latitude = request.Latitude,
                Longitude = request.Longitude,
                Version = 1
            };

            db.Zones.Add(zone);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return new ZoneCommandResultDto(true, null, zone.Id);
        });

        if (result.Succeeded)
            await auditLogger.LogAsync("CreateZone", $"Zone:{result.ZoneId} ({trimmedName})", "Success", ct);
        return result;
    }

    public async Task<ZoneCommandResultDto> UpdateZoneAsync(string zoneId, UpdateZoneRequestDto request, CancellationToken ct = default)
    {
        var zone = await db.Zones.FirstOrDefaultAsync(z => z.Id == zoneId, ct);
        if (zone is null)
            return new ZoneCommandResultDto(false, "Zone not found.", null);

        if (request.ExpectedVersion.HasValue && zone.Version != request.ExpectedVersion.Value)
            return new ZoneCommandResultDto(false, "Zone was modified by another user. Please refresh and try again.", zoneId);

        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Location))
            return new ZoneCommandResultDto(false, "Zone name and location are required.", zoneId);

        var nextLatitude = request.Latitude ?? zone.Latitude;
        var nextLongitude = request.Longitude ?? zone.Longitude;
        if (!IsValidIndiaLocation(nextLatitude, nextLongitude))
            return new ZoneCommandResultDto(false, "Select a valid place in India to set the zone map location.", zoneId);

        var strategy = db.Database.CreateExecutionStrategy();
        ZoneCommandResultDto result;
        try
        {
            result = await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                var assignment = await ResolveAndAssignAdminAsync(zone.Id, request.AdminId, zone.AdminId, ct);
                if (!assignment.Succeeded)
                    return new ZoneCommandResultDto(false, assignment.Error, zoneId);

                zone.Name = request.Name.Trim();
                zone.Location = request.Location.Trim();
                zone.Pincode = request.Pincode?.Trim() ?? zone.Pincode;
                zone.Description = request.Description?.Trim() ?? zone.Description;
                zone.Status = string.IsNullOrWhiteSpace(request.Status) ? zone.Status : request.Status.Trim();
                zone.AdminId = assignment.AdminId;
                zone.AdminName = assignment.AdminName;
                zone.Latitude = request.Latitude ?? zone.Latitude;
                zone.Longitude = request.Longitude ?? zone.Longitude;
                zone.Version += 1;

                var zoneMeters = await db.Meters.Where(m => m.ZoneId == zone.Id).ToListAsync(ct);
                foreach (var meter in zoneMeters)
                    meter.ZoneName = zone.Name;

                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return new ZoneCommandResultDto(true, null, zone.Id);
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ZoneCommandResultDto(false, "Zone was modified concurrently by another administrator. Please reload and retry.", zoneId);
        }

        if (result.Succeeded)
            await auditLogger.LogAsync("UpdateZone", $"Zone:{zone.Id} ({zone.Name})", "Success", ct);
        return result;
    }

    public async Task<ZoneCommandResultDto> ToggleZoneStatusAsync(string zoneId, CancellationToken ct = default)
    {
        var zone = await db.Zones.FirstOrDefaultAsync(z => z.Id == zoneId, ct);
        if (zone is null)
            return new ZoneCommandResultDto(false, "Zone not found.", null);

        zone.Status = string.Equals(zone.Status, "Active", StringComparison.OrdinalIgnoreCase)
            ? "Inactive"
            : "Active";
        zone.Version += 1;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ZoneCommandResultDto(false, "Zone was modified concurrently. Please reload and retry.", zoneId);
        }

        await auditLogger.LogAsync("ToggleZoneStatus", $"Zone:{zone.Id} -> {zone.Status}", "Success", ct);

        return new ZoneCommandResultDto(true, null, zone.Id);
    }

    private async Task<(bool Succeeded, string? Error, string AdminId, string AdminName)> ResolveAndAssignAdminAsync(
        string zoneId, string? adminInput, string? currentAdminId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(adminInput))
        {
            var clearResult = await ClearZoneAdminScopeAsync(currentAdminId, zoneId, ct);
            return clearResult.Succeeded
                ? (true, null, string.Empty, string.Empty)
                : (false, clearResult.Error, string.Empty, string.Empty);
        }

        var trimmed = adminInput.Trim();

        var domainUser = await db.AppUsers.FirstOrDefaultAsync(
            u => u.Id == trimmed || u.Email == trimmed, ct);

        var identityUser = await userManager.Users.FirstOrDefaultAsync(
            u => u.Id == trimmed || u.Email == trimmed ||
                 (domainUser != null && u.DomainUserId == domainUser.Id), ct);

        if (domainUser is null || identityUser is null)
            return (false, "Select an existing Zone Admin account.", string.Empty, string.Empty);

        if (!string.Equals(domainUser.Role, "zone-admin", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(identityUser.Role, "ZoneAdmin", StringComparison.OrdinalIgnoreCase))
            return (false, "Only a Zone Admin account can be assigned as the zone administrator.", string.Empty, string.Empty);

        if (!string.Equals(domainUser.Status, "Active", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(identityUser.Status, "Active", StringComparison.OrdinalIgnoreCase))
            return (false, "Only an active Zone Admin account can be assigned to a zone.", string.Empty, string.Empty);

        if (!string.IsNullOrWhiteSpace(currentAdminId) &&
            !string.Equals(currentAdminId, domainUser.Id, StringComparison.OrdinalIgnoreCase))
        {
            var clearResult = await ClearZoneAdminScopeAsync(currentAdminId, zoneId, ct);
            if (!clearResult.Succeeded)
                return (false, clearResult.Error, string.Empty, string.Empty);
        }

        var previousZones = await db.Zones
            .Where(zone => zone.Id != zoneId && zone.AdminId == domainUser.Id)
            .ToListAsync(ct);
        foreach (var previousZone in previousZones)
        {
            previousZone.AdminId = string.Empty;
            previousZone.AdminName = string.Empty;
        }

        domainUser.ZoneId = zoneId;

        identityUser.ZoneId = zoneId;
        var identityUpdate = await userManager.UpdateAsync(identityUser);
        if (!identityUpdate.Succeeded)
        {
            var errors = string.Join("; ", identityUpdate.Errors.Select(error => error.Description));
            return (false, $"Could not update the Zone Admin scope: {errors}", string.Empty, string.Empty);
        }

        return (true, null, domainUser.Id, domainUser.Name);
    }

    private async Task<(bool Succeeded, string? Error)> ClearZoneAdminScopeAsync(
        string? adminId, string zoneId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(adminId))
            return (true, null);

        var domainUser = await db.AppUsers.FirstOrDefaultAsync(user => user.Id == adminId, ct);
        if (domainUser is null)
        {
            var identityById = await userManager.Users.FirstOrDefaultAsync(user => user.Id == adminId, ct);
            if (identityById is not null)
                domainUser = await db.AppUsers.FirstOrDefaultAsync(
                    user => user.Id == identityById.DomainUserId || user.Email == identityById.Email, ct);
        }
        if (domainUser is null)
            return (true, null);

        if (string.Equals(domainUser.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase))
            domainUser.ZoneId = null;

        var identityUser = await userManager.Users.FirstOrDefaultAsync(
            user => user.DomainUserId == domainUser.Id || user.Email == domainUser.Email, ct);
        if (identityUser is not null && string.Equals(identityUser.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase))
        {
            identityUser.ZoneId = null;
            var update = await userManager.UpdateAsync(identityUser);
            if (!update.Succeeded)
                return (false, $"Could not remove the previous Zone Admin's scope: {string.Join("; ", update.Errors.Select(error => error.Description))}");
        }

        return (true, null);
    }

    private static bool IsValidIndiaLocation(double? latitude, double? longitude) =>
        latitude is >= 6.5 and <= 37.7 && longitude is >= 68.0 and <= 97.5;
}
