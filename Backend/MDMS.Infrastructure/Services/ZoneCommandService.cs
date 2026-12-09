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

        var trimmedName = request.Name.Trim();
        if (await db.Zones.AnyAsync(z => z.Name.ToLower() == trimmedName.ToLower(), ct))
            return new ZoneCommandResultDto(false, $"A zone named '{trimmedName}' already exists.", null);

        var slug = trimmedName.ToLowerInvariant().Replace(" ", "-");
        var zoneId = $"zone-{slug}-{Guid.NewGuid().ToString("N")[..4]}";

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var assignment = await ResolveAndAssignAdminAsync(zoneId, request.AdminId, ct);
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
        await auditLogger.LogAsync("CreateZone", $"Zone:{zone.Id} ({zone.Name})", "Success", ct);

        return new ZoneCommandResultDto(true, null, zone.Id);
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

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var assignment = await ResolveAndAssignAdminAsync(zone.Id, request.AdminId, ct);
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
        foreach (var m in zoneMeters)
            m.ZoneName = zone.Name;

        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ZoneCommandResultDto(false, "Zone was modified concurrently by another administrator. Please reload and retry.", zoneId);
        }

        await auditLogger.LogAsync("UpdateZone", $"Zone:{zone.Id} ({zone.Name})", "Success", ct);

        return new ZoneCommandResultDto(true, null, zone.Id);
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
        string zoneId, string? adminInput, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(adminInput))
            return (true, null, string.Empty, string.Empty);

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
}
