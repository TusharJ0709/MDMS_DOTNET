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

        var userMeters = await db.Meters
            .AsNoTracking()
            .Where(m => m.OwnerId == user.Id)
            .ToListAsync(cancellationToken);
        var meterIds = userMeters.Select(meter => meter.Id).ToList();
        List<string> metersWithDailyReadings = meterIds.Count == 0
            ? []
            : await db.Readings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId))
                .Select(reading => reading.MeterId)
                .Distinct()
                .ToListAsync(cancellationToken);
        List<string> metersWithHourlyReadings = meterIds.Count == 0
            ? []
            : await db.HourlyReadings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId))
                .Select(reading => reading.MeterId)
                .Distinct()
                .ToListAsync(cancellationToken);
        var meterIdsWithUsage = metersWithDailyReadings.Concat(metersWithHourlyReadings)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var primaryMeter = userMeters
            .OrderByDescending(meter => meterIdsWithUsage.Contains(meter.Id))
            .ThenByDescending(meter => meter.LastReading > 0)
            .ThenByDescending(meter => meter.LastReadingAt)
            .ThenBy(meter => meter.Id, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        var latestDailyDate = meterIds.Count == 0
            ? null
            : await db.Readings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId))
                .Select(reading => (DateOnly?)reading.Date)
                .MaxAsync(cancellationToken);
        var latestDailyUsage = latestDailyDate.HasValue
            ? await db.Readings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId) && reading.Date == latestDailyDate.Value)
                .SumAsync(reading => reading.Difference, cancellationToken)
            : 0d;
        var latestHourlyDate = meterIds.Count == 0
            ? null
            : await db.HourlyReadings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId))
                .Select(reading => (DateTime?)reading.Timestamp)
                .MaxAsync(cancellationToken);
        var latestHourlyUsage = latestHourlyDate.HasValue
            ? await db.HourlyReadings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId) &&
                    reading.Timestamp >= latestHourlyDate.Value.Date && reading.Timestamp < latestHourlyDate.Value.Date.AddDays(1))
                .SumAsync(reading => reading.Consumption, cancellationToken)
            : 0d;
        var dailySyncAt = latestDailyDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var hourlySyncAt = latestHourlyDate?.Date;
        var useHourlyUsage = hourlySyncAt.HasValue && (!dailySyncAt.HasValue || hourlySyncAt.Value > dailySyncAt.Value);
        var latestDataAt = useHourlyUsage ? hourlySyncAt : dailySyncAt;
        var currentConsumption = useHourlyUsage ? latestHourlyUsage : latestDailyUsage;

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
            latestDataAt ?? primaryMeter?.LastReadingAt ?? DateTime.UtcNow,
            Math.Round(currentConsumption, 2),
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
