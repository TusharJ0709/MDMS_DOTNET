using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class ZoneReadService(ApplicationDbContext db) : IZoneReadService
{
    public Task<IReadOnlyList<ZoneDto>> GetAllAsync(CancellationToken ct = default)
        => GetZonesAsync(ct);

    public async Task<IReadOnlyList<ZoneDto>> GetZonesAsync(CancellationToken ct = default)
    {
        return await db.Zones
            .AsNoTracking()
            .OrderBy(z => z.Name)
            .Select(z => new ZoneDto(
                z.Id,
                z.Name,
                z.Location,
                z.Pincode,
                z.Description,
                z.AdminId,
                z.AdminName,
                z.Status,
                db.Meters.Count(m => m.ZoneId == z.Id),
                z.Latitude,
                z.Longitude))
            .ToListAsync(ct);
    }

    public async Task<ZoneDto?> GetZoneByIdAsync(string zoneId, CancellationToken ct = default)
    {
        return await db.Zones
            .AsNoTracking()
            .Where(z => z.Id == zoneId)
            .Select(z => new ZoneDto(
                z.Id,
                z.Name,
                z.Location,
                z.Pincode,
                z.Description,
                z.AdminId,
                z.AdminName,
                z.Status,
                db.Meters.Count(m => m.ZoneId == z.Id),
                z.Latitude,
                z.Longitude))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PagedResultDto<ZoneDto>> GetZonesPagedAsync(
        string? search = null,
        string? status = null,
        string? scopedZoneId = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Zones.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(scopedZoneId))
            query = query.Where(z => z.Id == scopedZoneId.Trim());

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(z => z.Status.ToLower() == status.Trim().ToLower());

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(z =>
                z.Name.ToLower().Contains(term) ||
                z.Location.ToLower().Contains(term) ||
                z.Id.ToLower().Contains(term) ||
                z.Pincode.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);
        var desc = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase);

        query = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "location" => desc ? query.OrderByDescending(z => z.Location) : query.OrderBy(z => z.Location),
            "status" => desc ? query.OrderByDescending(z => z.Status) : query.OrderBy(z => z.Status),
            "metercount" => desc
                ? query.OrderByDescending(z => db.Meters.Count(m => m.ZoneId == z.Id))
                : query.OrderBy(z => db.Meters.Count(m => m.ZoneId == z.Id)),
            _ => desc ? query.OrderByDescending(z => z.Name) : query.OrderBy(z => z.Name)
        };

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(z => new ZoneDto(
                z.Id,
                z.Name,
                z.Location,
                z.Pincode,
                z.Description,
                z.AdminId,
                z.AdminName,
                z.Status,
                db.Meters.Count(m => m.ZoneId == z.Id),
                z.Latitude,
                z.Longitude))
            .ToListAsync(ct);

        return new PagedResultDto<ZoneDto>(items, page, pageSize, totalCount);
    }

    public async Task<IReadOnlyList<ZoneMapMarkerDto>> GetZoneMapSummariesAsync(
        string? scopedZoneId = null,
        CancellationToken ct = default)
    {
        var zonesQuery = db.Zones.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(scopedZoneId))
            zonesQuery = zonesQuery.Where(z => z.Id == scopedZoneId.Trim());

        var zones = await zonesQuery.OrderBy(z => z.Name).ToListAsync(ct);
        var meters = await db.Meters.AsNoTracking().ToListAsync(ct);
        var users = await db.AppUsers.AsNoTracking()
            .Where(u => u.Role.ToLower() == "end-user")
            .ToListAsync(ct);
        var alerts = await db.Alerts.AsNoTracking()
            .Where(a => a.Severity.ToLower() == "critical" && a.Status.ToLower() != "resolved")
            .ToListAsync(ct);

        var thirtyDaysAgo = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-30));
        var recentReadings = await db.Readings.AsNoTracking()
            .Where(r => r.Date >= thirtyDaysAgo)
            .ToListAsync(ct);

        var fallbackCoords = new Dictionary<string, (double Lat, double Lng)>(StringComparer.OrdinalIgnoreCase)
        {
            ["zone-mangalore"] = (12.9141, 74.8560),
            ["zone-udupi"] = (13.3409, 74.7421),
            ["zone-surathkal"] = (13.0068, 74.7937),
            ["zone-mulki"] = (13.0913, 74.7945)
        };

        var result = new List<ZoneMapMarkerDto>(zones.Count);
        for (var i = 0; i < zones.Count; i++)
        {
            var z = zones[i];
            var zoneMeters = meters.Where(m => string.Equals(m.ZoneId, z.Id, StringComparison.OrdinalIgnoreCase)).ToList();
            var zoneMeterIds = zoneMeters.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var monthlyKwh = recentReadings
                .Where(r => zoneMeterIds.Contains(r.MeterId))
                .Sum(r => r.Difference);

            if (monthlyKwh <= 0 && zoneMeters.Count > 0)
                monthlyKwh = Math.Round(zoneMeters.Sum(m => m.LastReading), 2);
            else
                monthlyKwh = Math.Round(monthlyKwh, 2);

            var customerCount = users.Count(u => string.Equals(u.ZoneId, z.Id, StringComparison.OrdinalIgnoreCase));
            var criticalAlerts = alerts.Count(a => string.Equals(a.ZoneId, z.Id, StringComparison.OrdinalIgnoreCase));

            var lat = z.Latitude ?? (fallbackCoords.TryGetValue(z.Id, out var c) ? c.Lat : 12.95 + i * 0.08);
            var lng = z.Longitude ?? (fallbackCoords.TryGetValue(z.Id, out var c2) ? c2.Lng : 74.80 + i * 0.05);

            result.Add(new ZoneMapMarkerDto(
                z.Id,
                z.Name,
                z.Location,
                z.Status,
                lat,
                lng,
                customerCount,
                zoneMeters.Count,
                monthlyKwh,
                criticalAlerts));
        }

        return result;
    }
}
