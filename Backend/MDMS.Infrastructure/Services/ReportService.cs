using System.Globalization;
using System.Text;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class ReportService(
    ApplicationDbContext db,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope,
    IAuditLogger auditLogger) : IReportService
{
    public async Task<(ConsumptionReportDto? Report, bool Forbidden)> GetConsumptionReportAsync(
        string scope,
        string period,
        string? zoneId,
        string? meterId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        var normalizedScope = (scope ?? "zone").Trim().ToLowerInvariant();
        var normalizedPeriod = (period ?? "month").Trim().ToLowerInvariant();

        // Enforce role & resource/zone scope before querying
        string? effectiveZoneId = zoneId?.Trim();
        string? effectiveMeterId = meterId?.Trim();

        if (currentUser.IsEndUser)
        {
            if (normalizedScope is "enterprise" or "zone")
                return (null, true);

            if (!string.IsNullOrWhiteSpace(effectiveMeterId))
            {
                var meter = await db.Meters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == effectiveMeterId, ct);
                if (meter is null) return (null, false);
                if (!string.Equals(meter.OwnerId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
                    return (null, true);
                effectiveZoneId = meter.ZoneId;
            }
            else
            {
                var firstMeter = await db.Meters.AsNoTracking()
                    .Where(m => m.OwnerId == currentUser.DomainUserId)
                    .OrderByDescending(m => db.Readings.Any(reading => reading.MeterId == m.Id) ||
                                            db.HourlyReadings.Any(reading => reading.MeterId == m.Id))
                    .ThenByDescending(m => m.LastReadingAt)
                    .ThenBy(m => m.Id)
                    .FirstOrDefaultAsync(ct);
                effectiveMeterId = firstMeter?.Id;
                effectiveZoneId = firstMeter?.ZoneId;
            }
            normalizedScope = "meter";
        }
        else if (currentUser.IsZoneAdmin)
        {
            if (normalizedScope == "enterprise")
                return (null, true);

            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (string.IsNullOrWhiteSpace(adminZoneId))
                return (null, true);

            if (!string.IsNullOrWhiteSpace(effectiveZoneId) &&
                !string.Equals(effectiveZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                return (null, true);

            effectiveZoneId = adminZoneId;

            if (!string.IsNullOrWhiteSpace(effectiveMeterId))
            {
                var meter = await db.Meters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == effectiveMeterId, ct);
                if (meter is null) return (null, false);
                if (!string.Equals(meter.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                    return (null, true);
            }
        }

        var metersQuery = db.Meters.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(effectiveZoneId))
            metersQuery = metersQuery.Where(m => m.ZoneId == effectiveZoneId);
        if (!string.IsNullOrWhiteSpace(effectiveMeterId))
            metersQuery = metersQuery.Where(m => m.Id == effectiveMeterId);

        var scopedMeters = await metersQuery.ToListAsync(ct);
        var meterIds = scopedMeters.Select(m => m.Id).ToList();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var toDate = to ?? today;
        if (!from.HasValue && !to.HasValue && normalizedScope == "meter" && meterIds.Count > 0)
        {
            var latestDailyDate = await db.Readings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId))
                .Select(reading => (DateOnly?)reading.Date)
                .MaxAsync(ct);
            var latestHourlyDate = await db.HourlyReadings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId))
                .Select(reading => (DateTime?)reading.Timestamp)
                .MaxAsync(ct);
            var latestUsageDate = latestDailyDate;
            if (latestHourlyDate.HasValue)
            {
                var hourlyDate = DateOnly.FromDateTime(latestHourlyDate.Value);
                if (!latestUsageDate.HasValue || hourlyDate > latestUsageDate.Value)
                    latestUsageDate = hourlyDate;
            }

            if (latestUsageDate.HasValue && latestUsageDate.Value < toDate)
                toDate = latestUsageDate.Value;
        }

        var fromDate = from ?? normalizedPeriod switch
        {
            "day" => toDate,
            "week" => toDate.AddDays(-6),
            "year" => toDate.AddMonths(-11).AddDays(-(toDate.Day - 1)),
            _ => new DateOnly(toDate.Year, toDate.Month, 1)
        };

        string? zoneName = !string.IsNullOrWhiteSpace(effectiveZoneId)
            ? await db.Zones.AsNoTracking().Where(z => z.Id == effectiveZoneId).Select(z => z.Name).FirstOrDefaultAsync(ct)
            : null;

        List<ConsumptionReportPointDto> series;
        string title;

        if (normalizedScope == "enterprise")
        {
            title = $"Enterprise Cross-Zone Consumption Comparison ({normalizedPeriod})";
            var zones = await db.Zones.AsNoTracking().OrderBy(z => z.Name).ToListAsync(ct);
            var readingsInRange = await db.Readings.AsNoTracking()
                .Where(r => r.Date >= fromDate && r.Date <= toDate)
                .ToListAsync(ct);

            var spanDays = Math.Max(1, toDate.DayNumber - fromDate.DayNumber + 1);
            var prevFrom = fromDate.AddDays(-spanDays);
            var prevTo = fromDate.AddDays(-1);
            var prevReadings = await db.Readings.AsNoTracking()
                .Where(r => r.Date >= prevFrom && r.Date <= prevTo)
                .ToListAsync(ct);

            series = [];
            foreach (var z in zones)
            {
                var zMeters = scopedMeters.Where(m => m.ZoneId == z.Id).Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var currentVal = readingsInRange.Where(r => zMeters.Contains(r.MeterId)).Sum(r => r.Difference);
                var prevVal = prevReadings.Where(r => zMeters.Contains(r.MeterId)).Sum(r => r.Difference);

                if (currentVal <= 0 && zMeters.Count > 0)
                    currentVal = scopedMeters.Where(m => m.ZoneId == z.Id).Sum(m => m.LastReading);

                series.Add(new ConsumptionReportPointDto(z.Name, Math.Round(currentVal, 2), Math.Round(prevVal, 2)));
            }
        }
        else
        {
            title = normalizedScope == "meter" && !string.IsNullOrWhiteSpace(effectiveMeterId)
                ? $"Meter Consumption Report — {effectiveMeterId} ({normalizedPeriod})"
                : $"Zone Consumption Report — {zoneName ?? "All Zones"} ({normalizedPeriod})";

            series = await BuildTimeSeriesAsync(normalizedPeriod, meterIds, fromDate, toDate, ct);
        }

        var total = Math.Round(series.Sum(s => s.Value), 2);
        var avg = series.Count > 0 ? Math.Round(series.Average(s => s.Value), 2) : 0;

        var report = new ConsumptionReportDto(
            title,
            normalizedScope,
            normalizedPeriod,
            zoneName,
            effectiveMeterId,
            fromDate,
            toDate,
            DateTime.UtcNow,
            total,
            avg,
            series);

        return (report, false);
    }

    public async Task<(byte[]? Bytes, string FileName, bool Forbidden)> ExportConsumptionReportCsvAsync(
        string scope,
        string period,
        string? zoneId,
        string? meterId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        var (report, forbidden) = await GetConsumptionReportAsync(scope, period, zoneId, meterId, from, to, ct);
        if (forbidden || report is null)
            return (null, string.Empty, forbidden);

        var sb = new StringBuilder();
        sb.AppendLine($"# {SafeCsv(report.Title)}");
        sb.AppendLine($"# Period: {report.FromDate:yyyy-MM-dd} to {report.ToDate:yyyy-MM-dd} | Generated UTC: {report.GeneratedAtUtc:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine("Bucket,CurrentConsumptionKwh,PreviousPeriodKwh");
        foreach (var pt in report.Series)
        {
            sb.AppendLine($"{SafeCsv(pt.Label)},{pt.Value.ToString("F2", CultureInfo.InvariantCulture)},{pt.PreviousValue.ToString("F2", CultureInfo.InvariantCulture)}");
        }

        await auditLogger.LogAsync("ExportConsumptionCsv", $"{report.Scope}:{report.ZoneName ?? report.MeterId ?? "all"}", "Success", ct);
        var fileName = $"mdms-consumption-{report.Scope}-{report.Period}-{DateTime.UtcNow:yyyyMMdd}.csv";
        return (Encoding.UTF8.GetBytes(sb.ToString()), fileName, false);
    }

    public async Task<(byte[]? Bytes, string FileName, bool Forbidden)> ExportConsumptionReportPdfAsync(
        string scope,
        string period,
        string? zoneId,
        string? meterId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default)
    {
        var (report, forbidden) = await GetConsumptionReportAsync(scope, period, zoneId, meterId, from, to, ct);
        if (forbidden || report is null)
            return (null, string.Empty, forbidden);

        var meta = new List<string>
        {
            $"Scope: {report.Scope.ToUpperInvariant()} | Aggregation: {report.Period.ToUpperInvariant()}",
            $"Selected Period: {report.FromDate:yyyy-MM-dd} to {report.ToDate:yyyy-MM-dd}",
            $"Context: {(report.ZoneName is not null ? $"Zone {report.ZoneName}" : "Organisation-Wide")}{(report.MeterId is not null ? $" | Meter {report.MeterId}" : "")}",
            $"Generated UTC: {report.GeneratedAtUtc:yyyy-MM-dd HH:mm:ss}"
        };

        var rows = report.Series
            .Select(s => (IReadOnlyList<string>)
            [
                s.Label,
                $"{s.Value:N2} kWh",
                $"{s.PreviousValue:N2} kWh"
            ])
            .ToList();

        var footer = new List<string>
        {
            $"Total Consumption: {report.TotalConsumptionKwh:N2} kWh   |   Average per Bucket: {report.AverageConsumptionKwh:N2} kWh"
        };

        var pdf = SimplePdfBuilder.BuildTableReport(
            report.Title,
            meta,
            ["Period / Bucket", "Current (kWh)", "Previous (kWh)"],
            rows,
            footer);

        await auditLogger.LogAsync("ExportConsumptionPdf", $"{report.Scope}:{report.ZoneName ?? report.MeterId ?? "all"}", "Success", ct);
        var fileName = $"mdms-consumption-{report.Scope}-{report.Period}-{DateTime.UtcNow:yyyyMMdd}.pdf";
        return (pdf, fileName, false);
    }

    public async Task<byte[]> ExportAuditLogsPdfAsync(
        string? user = null,
        string? action = null,
        string? resource = null,
        string? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken ct = default)
    {
        var query = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(user))
        {
            var t = user.Trim().ToLower();
            query = query.Where(l => l.UserName.ToLower().Contains(t) || l.UserId.ToLower().Contains(t));
        }
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(l => l.Action.ToLower().Contains(action.Trim().ToLower()));
        if (!string.IsNullOrWhiteSpace(resource)) query = query.Where(l => l.Resource.ToLower().Contains(resource.Trim().ToLower()));
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(l => l.Status.ToLower() == status.Trim().ToLower());
        if (from.HasValue)
        {
            var start = DateTime.SpecifyKind(from.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            query = query.Where(l => l.Timestamp >= start);
        }
        if (to.HasValue)
        {
            var end = DateTime.SpecifyKind(to.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc).AddDays(1);
            query = query.Where(l => l.Timestamp < end);
        }

        var logs = await query.OrderByDescending(l => l.Timestamp).Take(500).ToListAsync(ct);

        var meta = new List<string>
        {
            $"Period Filter: {(from?.ToString("yyyy-MM-dd") ?? "Start")} to {(to?.ToString("yyyy-MM-dd") ?? "Present")}",
            $"Filters: User={user ?? "All"} | Status={status ?? "All"}",
            $"Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} | Records: {logs.Count}"
        };

        var rows = logs.Select(l => (IReadOnlyList<string>)
        [
            l.Timestamp.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            l.UserName,
            l.Action,
            l.Resource,
            l.Status
        ]).ToList();

        return SimplePdfBuilder.BuildTableReport(
            "MDMS System Audit Log Report",
            meta,
            ["Timestamp (UTC)", "User", "Action", "Resource", "Status"],
            rows);
    }

    public async Task<(byte[]? Bytes, string FileName, bool NotFound, bool Forbidden)> GenerateBillPdfAsync(
        string billId,
        CancellationToken ct = default)
    {
        var bill = await db.Bills.AsNoTracking().FirstOrDefaultAsync(b => b.Id == billId.Trim(), ct);
        if (bill is null)
            return (null, string.Empty, true, false);

        if (currentUser.IsEndUser && !string.Equals(bill.UserId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return (null, string.Empty, false, true);

        var meter = await db.Meters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == bill.MeterId, ct);
        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (meter is null || !string.Equals(meter.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
                return (null, string.Empty, false, true);
        }

        var customer = await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == bill.UserId, ct);
        var days = await db.BillDays.AsNoTracking()
            .Where(d => d.BillId == bill.Id)
            .OrderBy(d => d.Date)
            .ToListAsync(ct);

        var meta = new List<string>
        {
            $"Bill ID: {bill.Id} | Billing Month: {bill.Month} | Status: {bill.Status}",
            $"Customer: {customer?.Name ?? bill.UserId} ({customer?.Email ?? ""})",
            $"Meter: {bill.MeterId} | Zone: {meter?.ZoneName ?? "N/A"} | Tariff: {meter?.TariffCategory ?? "N/A"}",
            $"Due Date: {bill.DueDate:yyyy-MM-dd} | Paid On: {(bill.PaidOn.HasValue ? bill.PaidOn.Value.ToString("yyyy-MM-dd") : "Unpaid")} | Generated UTC: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}"
        };

        var rows = days.Select(d => (IReadOnlyList<string>)
        [
            d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            $"{d.Reading:N2}",
            $"{d.Consumption:N2} kWh",
            $"INR {d.Cost:N2}"
        ]).ToList();

        if (rows.Count == 0)
        {
            rows.Add(["Summary", "-", "-", $"INR {bill.Amount:N2}"]);
        }

        var footer = new List<string>
        {
            $"Total Billed Amount: INR {bill.Amount:N2} (Stored bill data; no recalculation applied)"
        };

        var pdf = SimplePdfBuilder.BuildTableReport(
            $"MDMS Electricity Bill Statement - {bill.Month}",
            meta,
            ["Date", "Reading", "Consumption", "Cost"],
            rows,
            footer);

        return (pdf, $"bill-{bill.Id}-{bill.Month}.pdf", false, false);
    }

    private async Task<List<ConsumptionReportPointDto>> BuildTimeSeriesAsync(
        string period,
        List<string> meterIds,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct)
    {
        if (meterIds.Count == 0)
            return [];

        if (period == "day")
        {
            var startUtc = DateTime.SpecifyKind(toDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            var endUtc = startUtc.AddDays(1);
            var hourly = await db.HourlyReadings.AsNoTracking()
                .Where(h => meterIds.Contains(h.MeterId) && h.Timestamp >= startUtc && h.Timestamp < endUtc)
                .ToListAsync(ct);

            if (hourly.Count == 0)
            {
                // Use latest available day of hourly readings for these meters if exact date has none
                var latestTs = await db.HourlyReadings.AsNoTracking()
                    .Where(h => meterIds.Contains(h.MeterId))
                    .OrderByDescending(h => h.Timestamp)
                    .Select(h => (DateTime?)h.Timestamp)
                    .FirstOrDefaultAsync(ct);

                if (latestTs.HasValue)
                {
                    var latestDayStart = latestTs.Value.Date;
                    hourly = await db.HourlyReadings.AsNoTracking()
                        .Where(h => meterIds.Contains(h.MeterId) && h.Timestamp >= latestDayStart && h.Timestamp < latestDayStart.AddDays(1))
                        .ToListAsync(ct);
                }
            }

            if (hourly.Count == 0)
            {
                var latestDailyDate = await db.Readings.AsNoTracking()
                    .Where(reading => meterIds.Contains(reading.MeterId) && reading.Date <= toDate)
                    .Select(reading => (DateOnly?)reading.Date)
                    .MaxAsync(ct);
                if (latestDailyDate.HasValue)
                {
                    var previousDate = latestDailyDate.Value.AddDays(-1);
                    var dailyTotals = await db.Readings.AsNoTracking()
                        .Where(reading => meterIds.Contains(reading.MeterId) &&
                            (reading.Date == latestDailyDate.Value || reading.Date == previousDate))
                        .ToListAsync(ct);
                    var currentTotal = dailyTotals.Where(reading => reading.Date == latestDailyDate.Value)
                        .Sum(reading => reading.Difference);
                    var previousTotal = dailyTotals.Where(reading => reading.Date == previousDate)
                        .Sum(reading => reading.Difference);
                    return [new ConsumptionReportPointDto(
                        latestDailyDate.Value.ToString("dd MMM", CultureInfo.InvariantCulture),
                        Math.Round(currentTotal, 2), Math.Round(previousTotal, 2))];
                }
            }

            var prevDayStart = startUtc.AddDays(-1);
            var prevHourly = await db.HourlyReadings.AsNoTracking()
                .Where(h => meterIds.Contains(h.MeterId) && h.Timestamp >= prevDayStart && h.Timestamp < startUtc)
                .ToListAsync(ct);

            var points = new List<ConsumptionReportPointDto>(24);
            for (var hr = 0; hr < 24; hr++)
            {
                var cur = hourly.Where(h => h.Timestamp.Hour == hr).Sum(h => h.Consumption);
                var prev = prevHourly.Where(h => h.Timestamp.Hour == hr).Sum(h => h.Consumption);
                points.Add(new ConsumptionReportPointDto($"{hr:00}:00", Math.Round(cur, 2), Math.Round(prev, 2)));
            }
            return points;
        }

        var readings = await db.Readings.AsNoTracking()
            .Where(r => meterIds.Contains(r.MeterId) && r.Date >= fromDate && r.Date <= toDate)
            .ToListAsync(ct);

        var spanDays = Math.Max(1, toDate.DayNumber - fromDate.DayNumber + 1);
        var prevFrom = fromDate.AddDays(-spanDays);
        var prevTo = fromDate.AddDays(-1);
        var prevReadings = await db.Readings.AsNoTracking()
            .Where(r => meterIds.Contains(r.MeterId) && r.Date >= prevFrom && r.Date <= prevTo)
            .ToListAsync(ct);

        if (period == "week")
        {
            var points = new List<ConsumptionReportPointDto>(7);
            for (var offset = 6; offset >= 0; offset--)
            {
                var d = toDate.AddDays(-offset);
                var pd = d.AddDays(-7);
                var cur = readings.Where(r => r.Date == d).Sum(r => r.Difference);
                var prev = prevReadings.Where(r => r.Date == pd).Sum(r => r.Difference);
                points.Add(new ConsumptionReportPointDto(d.ToString("ddd dd", CultureInfo.InvariantCulture), Math.Round(cur, 2), Math.Round(prev, 2)));
            }
            return points;
        }

        if (period == "year")
        {
            var points = new List<ConsumptionReportPointDto>(12);
            var startMonth = new DateOnly(toDate.Year, toDate.Month, 1).AddMonths(-11);
            var allYearReadings = await db.Readings.AsNoTracking()
                .Where(r => meterIds.Contains(r.MeterId) && r.Date >= startMonth.AddYears(-1) && r.Date <= toDate)
                .ToListAsync(ct);

            for (var m = 0; m < 12; m++)
            {
                var curMonth = startMonth.AddMonths(m);
                var prevMonth = curMonth.AddYears(-1);
                var cur = allYearReadings.Where(r => r.Date.Year == curMonth.Year && r.Date.Month == curMonth.Month).Sum(r => r.Difference);
                var prev = allYearReadings.Where(r => r.Date.Year == prevMonth.Year && r.Date.Month == prevMonth.Month).Sum(r => r.Difference);
                points.Add(new ConsumptionReportPointDto(curMonth.ToString("MMM yy", CultureInfo.InvariantCulture), Math.Round(cur, 2), Math.Round(prev, 2)));
            }
            return points;
        }

        // Default: month -> Week 1 to Week 5
        var weekPoints = new List<ConsumptionReportPointDto>(5);
        for (var w = 1; w <= 5; w++)
        {
            var minDay = (w - 1) * 7 + 1;
            var maxDay = w == 5 ? 31 : w * 7;
            var cur = readings.Where(r => r.Date.Day >= minDay && r.Date.Day <= maxDay).Sum(r => r.Difference);
            var prev = prevReadings.Where(r => r.Date.Day >= minDay && r.Date.Day <= maxDay).Sum(r => r.Difference);
            weekPoints.Add(new ConsumptionReportPointDto($"Week {w}", Math.Round(cur, 2), Math.Round(prev, 2)));
        }
        return weekPoints;
    }

    private static string SafeCsv(string value)
    {
        var v = value ?? string.Empty;
        if (v.Length > 0 && (v[0] == '=' || v[0] == '+' || v[0] == '-' || v[0] == '@' || v[0] == '\t' || v[0] == '\r'))
            v = "'" + v;
        if (v.Contains(',') || v.Contains('"') || v.Contains('\n') || v.Contains('\r'))
            return $"\"{v.Replace("\"", "\"\"")}\"";
        return v;
    }
}
