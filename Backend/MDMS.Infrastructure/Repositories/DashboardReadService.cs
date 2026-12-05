using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class DashboardReadService(ApplicationDbContext db) : IDashboardReadService
{
    public async Task<EndUserDashboardDto?> GetEndUserDashboardAsync(
        string? userId = null,
        CancellationToken cancellationToken = default)
    {
        // Default to the first seeded end-user when no userId is passed in Phase 1 preview
        var user = !string.IsNullOrWhiteSpace(userId)
            ? await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId.Trim(), cancellationToken)
            : await db.AppUsers.AsNoTracking().OrderBy(u => u.Id).FirstOrDefaultAsync(u => u.Role == "end-user", cancellationToken);

        if (user is null)
            return null;

        var zone = user.ZoneId is not null
            ? await db.Zones.AsNoTracking().FirstOrDefaultAsync(z => z.Id == user.ZoneId, cancellationToken)
            : null;

        var primaryMeter = await db.Meters
            .AsNoTracking()
            .Where(m => m.OwnerId == user.Id)
            .OrderBy(m => m.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var bills = await db.Bills
            .AsNoTracking()
            .Where(b => b.UserId == user.Id)
            .OrderByDescending(b => b.Month)
            .ToListAsync(cancellationToken);

        var latestBill = bills.FirstOrDefault();
        var outstandingBalance = bills
            .Where(b => !b.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase))
            .Sum(b => b.Amount);
        var lastPaidBill = bills
            .FirstOrDefault(b => b.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase));

        var series = await db.ChartSeries
            .AsNoTracking()
            .Where(c => c.Scope == "user" && (c.ScopeId == user.Id || c.ScopeId == "default"))
            .ToListAsync(cancellationToken);

        List<ChartPointDto> MapRange(string range) => series
            .Where(c => c.Range.Equals(range, StringComparison.OrdinalIgnoreCase))
            .Select(c => new ChartPointDto(c.Period, c.Value, c.Previous, c.ZoneName))
            .ToList();

        return new EndUserDashboardDto(
            user.Id,
            user.Name,
            zone?.Name ?? primaryMeter?.ZoneName ?? "Assigned Zone",
            primaryMeter?.Id ?? "N/A",
            primaryMeter?.LastReadingAt ?? DateTime.UtcNow,
            primaryMeter?.LastReading ?? 0,
            latestBill?.Amount ?? 0m,
            latestBill?.DueDate,
            outstandingBalance,
            lastPaidBill?.Amount ?? 0m,
            lastPaidBill?.PaidOn,
            MapRange("day"),
            MapRange("week"),
            MapRange("month"),
            MapRange("year"));
    }

//    public async Task<ZoneDashboardDto?> GetZoneDashboardAsync(
//         string? zoneId = null,
//         CancellationToken cancellationToken = default)
//     {
//         var zone = !string.IsNullOrWhiteSpace(zoneId)
//             ? await db.Zones.AsNoTracking().FirstOrDefaultAsync(z => z.Id == zoneId.Trim(), cancellationToken)
//             : await db.Zones.AsNoTracking().OrderBy(z => z.Id).FirstOrDefaultAsync(cancellationToken);

//         if (zone is null)
//             return null;

//         var zoneMeters = await db.Meters
//             .AsNoTracking()
//             .Where(m => m.ZoneId == zone.Id)
//             .ToListAsync(cancellationToken);

//         var activeMeters = zoneMeters.Count(m =>
//             string.Equals(m.Status, "Active", StringComparison.OrdinalIgnoreCase));

//         var avgUsage = zoneMeters.Count > 0
//             ? Math.Round(zoneMeters.Average(m => m.LastReading), 2)
//             : 0;

//         var pendingAlertsCount = await db.Alerts
//             .AsNoTracking()
//             .CountAsync(a => a.ZoneId == zone.Id && a.Status != "Resolved", cancellationToken);

//         var series = await db.ChartSeries
//             .AsNoTracking()
//             .Where(c => c.Scope == "zone" && (c.ScopeId == zone.Id || c.ScopeId == "default"))
//             .ToListAsync(cancellationToken);

//         List<ChartPointDto> MapRange(string range) => series
//             .Where(c => string.Equals(c.Range, range, StringComparison.OrdinalIgnoreCase))
//             .Select(c => new ChartPointDto(c.Period, c.Value, c.Previous, c.ZoneName))
//             .ToList();

//         return new ZoneDashboardDto(
//             zone.Id,
//             zone.Name,
//             activeMeters,
//             zoneMeters.Count,
//             avgUsage,
//             Math.Round(avgUsage * 0.94, 2),
//             pendingAlertsCount,
//             MapRange("week"),
//             MapRange("month"));
//     }

//     public async Task<EnterpriseDashboardDto> GetEnterpriseDashboardAsync(
//         CancellationToken cancellationToken = default)
//     {
//         var totalZones = await db.Zones.AsNoTracking().CountAsync(cancellationToken);
//         var totalMeters = await db.Meters.AsNoTracking().CountAsync(cancellationToken);
//         var criticalAlertsCount = await db.Alerts
//             .AsNoTracking()
//             .CountAsync(a => a.Severity.Equals("Critical", StringComparison.OrdinalIgnoreCase), cancellationToken);

//         var avgPerZone = await db.Meters
//             .AsNoTracking()
//             .GroupBy(m => m.ZoneName)
//             .Select(g => new ChartPointDto(
//                 g.Key,
//                 Math.Round(g.Average(m => m.LastReading), 2),
//                 0,
//                 g.Key))
//             .ToListAsync(cancellationToken);

//         var recentCriticalAlerts = await db.Alerts
//             .AsNoTracking()
//             .Where(a => a.Severity.Equals("Critical", StringComparison.OrdinalIgnoreCase))
//             .OrderByDescending(a => a.CreatedAt)
//             .Take(5)
//             .Select(a => new AlertDto(
//                 a.Id,
//                 a.ZoneId,
//                 a.ZoneName,
//                 a.MeterId,
//                 a.Title,
//                 a.Severity,
//                 a.Status,
//                 a.CreatedAt))
//             .ToListAsync(cancellationToken);

//         return new EnterpriseDashboardDto(
//             totalZones,
//             totalMeters,
//             criticalAlertsCount,
//             avgPerZone,
//             recentCriticalAlerts);
//     }
public async Task<ZoneDashboardDto?> GetZoneDashboardAsync(
        string? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var zone = !string.IsNullOrWhiteSpace(zoneId)
            ? await db.Zones.AsNoTracking().FirstOrDefaultAsync(z => z.Id == zoneId.Trim(), cancellationToken)
            : await db.Zones.AsNoTracking().OrderBy(z => z.Id).FirstOrDefaultAsync(cancellationToken);

        if (zone is null)
            return null;

        var zoneMeters = await db.Meters
            .AsNoTracking()
            .Where(m => m.ZoneId == zone.Id)
            .ToListAsync(cancellationToken);

        var activeMeters = zoneMeters.Count(m => m.Status.ToLower() == "active");
        var avgUsage = zoneMeters.Count > 0 ? Math.Round(zoneMeters.Average(m => m.LastReading), 2) : 0;

        var pendingAlertsCount = await db.Alerts
            .AsNoTracking()
            .CountAsync(a => a.ZoneId == zone.Id && a.Status.ToLower() != "resolved", cancellationToken);

        var series = await db.ChartSeries
            .AsNoTracking()
            .Where(c => c.Scope == "zone" && (c.ScopeId == zone.Id || c.ScopeId == "default"))
            .ToListAsync(cancellationToken);

        List<ChartPointDto> MapRange(string range) => series
            .Where(c => c.Range.Equals(range, StringComparison.OrdinalIgnoreCase))
            .Select(c => new ChartPointDto(c.Period, c.Value, c.Previous, c.ZoneName))
            .ToList();

        return new ZoneDashboardDto(
            zone.Id,
            zone.Name,
            activeMeters,
            zoneMeters.Count,
            avgUsage,
            Math.Round(avgUsage * 0.94, 2),
            pendingAlertsCount,
            MapRange("week"),
            MapRange("month"));
    }

    public async Task<EnterpriseDashboardDto> GetEnterpriseDashboardAsync(
        CancellationToken cancellationToken = default)
    {
        var totalZones = await db.Zones.AsNoTracking().CountAsync(cancellationToken);
        var totalMeters = await db.Meters.AsNoTracking().CountAsync(cancellationToken);
        var criticalAlertsCount = await db.Alerts
            .AsNoTracking()
            .CountAsync(a => a.Severity.ToLower() == "critical", cancellationToken);

        var avgPerZone = await db.Meters
            .AsNoTracking()
            .GroupBy(m => m.ZoneName)
            .Select(g => new ChartPointDto(
                g.Key,
                Math.Round(g.Average(m => m.LastReading), 2),
                0,
                g.Key))
            .ToListAsync(cancellationToken);

        var recentCriticalAlerts = await db.Alerts
            .AsNoTracking()
            .Where(a => a.Severity.ToLower() == "critical")
            .OrderByDescending(a => a.CreatedAt)
            .Take(5)
            .Select(a => new AlertDto(
                a.Id,
                a.ZoneId,
                a.ZoneName,
                a.MeterId,
                a.Title,
                a.Severity,
                a.Status,
                a.CreatedAt))
            .ToListAsync(cancellationToken);

        return new EnterpriseDashboardDto(
            totalZones,
            totalMeters,
            criticalAlertsCount,
            avgPerZone,
            recentCriticalAlerts);
    }
}