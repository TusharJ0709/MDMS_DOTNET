using System.Globalization;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MDMS.Infrastructure.Services;

public sealed class BillingCommandService(
    ApplicationDbContext db,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope,
    IConfiguration config,
    IAuditLogger auditLogger) : IBillingCommandService
{
    public async Task<GenerateBillResultDto> GenerateBillAsync(GenerateBillRequestDto request, CancellationToken ct = default)
    {
        if (currentUser.IsEndUser)
            return new GenerateBillResultDto(false, false, true, false, "End-users cannot generate bills.", null);

        if (string.IsNullOrWhiteSpace(request.MeterId) || string.IsNullOrWhiteSpace(request.BillingPeriod))
            return new GenerateBillResultDto(false, false, false, false, "MeterId and BillingPeriod (YYYY-MM) are required.", null);

        var meterId = request.MeterId.Trim();
        var period = request.BillingPeriod.Trim();

        if (!DateOnly.TryParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var monthStart))
            return new GenerateBillResultDto(false, false, false, false, "BillingPeriod must be in YYYY-MM format (e.g. 2026-11).", null);

        var periodStart = request.FromDate ?? monthStart;
        var periodEnd = request.ToDate ?? monthStart.AddMonths(1).AddDays(-1);
        if (periodEnd < periodStart)
            return new GenerateBillResultDto(false, false, false, false, "End date cannot be earlier than start date.", null);

        var meter = await db.Meters.FirstOrDefaultAsync(m => m.Id == meterId, ct);
        if (meter is null)
            return new GenerateBillResultDto(false, false, false, true, $"Meter '{meterId}' was not found.", null);

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (string.IsNullOrWhiteSpace(adminZoneId) ||
                !string.Equals(meter.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
            {
                return new GenerateBillResultDto(false, false, true, false, "Access denied: meter belongs to another zone.", null);
            }
        }

        var duplicateExists = await db.Bills.AnyAsync(
            b => b.MeterId == meter.Id && (b.BillingPeriod == period || b.Month == period), ct);
        if (duplicateExists)
        {
            return new GenerateBillResultDto(false, true, false, false,
                $"A bill already exists for meter '{meter.Id}' and billing period '{period}'.", null);
        }

        var readings = await db.Readings
            .AsNoTracking()
            .Where(r => r.MeterId == meter.Id && r.Date >= periodStart && r.Date <= periodEnd)
            .OrderBy(r => r.Date)
            .ToListAsync(ct);

        if (readings.Count == 0)
        {
            return new GenerateBillResultDto(false, false, false, false,
                $"No meter readings found for meter '{meter.Id}' in period '{period}'.", null);
        }

        double opening;
        double closing;
        if (readings.Count >= 2)
        {
            opening = readings[0].Reading;
            closing = readings[^1].Reading;
        }
        else
        {
            closing = readings[0].Reading;
            var prev = await db.Readings
                .AsNoTracking()
                .Where(r => r.MeterId == meter.Id && r.Date < periodStart)
                .OrderByDescending(r => r.Date)
                .FirstOrDefaultAsync(ct);

            opening = prev is not null
                ? prev.Reading
                : Math.Max(0, closing - readings[0].Difference);
        }

        var consumption = Math.Round(Math.Max(0, closing - opening), 2, MidpointRounding.AwayFromZero);
        var tariffRate = decimal.TryParse(config["Billing:FixedTariffPerKwh"], NumberStyles.Any, CultureInfo.InvariantCulture, out var rate) && rate > 0
            ? rate
            : 5.0m;
        var amount = Math.Round((decimal)consumption * tariffRate, 2, MidpointRounding.AwayFromZero);

        var bill = new Bill
        {
            Id = $"BILL-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            UserId = meter.OwnerId,
            MeterId = meter.Id,
            Month = period,
            BillingPeriod = period,
            OpeningReading = opening,
            ClosingReading = closing,
            Consumption = consumption,
            TariffRate = tariffRate,
            Amount = amount,
            DueDate = periodEnd.AddDays(15),
            Status = "Unpaid",
            PaidOn = null
        };

        db.Bills.Add(bill);

        AlertDto? alertDto = null;
        var threshold = double.TryParse(config["Alerts:HighConsumptionThresholdKwh"], NumberStyles.Any, CultureInfo.InvariantCulture, out var t) && t > 0
            ? t
            : 200.0;

        if (consumption > threshold)
        {
            var alert = new Alert
            {
                Id = $"ALT-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                ZoneId = meter.ZoneId,
                ZoneName = meter.ZoneName,
                MeterId = meter.Id,
                Title = $"High Consumption Alert ({consumption:N2} kWh > {threshold:N2} kWh)",
                Severity = consumption >= threshold * 1.5 ? "Critical" : "High",
                Status = "Open",
                Consumption = consumption,
                Threshold = threshold,
                CreatedAt = DateTime.UtcNow
            };
            db.Alerts.Add(alert);
            alertDto = new AlertDto(alert.Id, alert.ZoneId, alert.ZoneName, alert.MeterId,
                alert.Title, alert.Severity, alert.Status, alert.CreatedAt, alert.Consumption, alert.Threshold);
        }

        await db.SaveChangesAsync(ct);
        await auditLogger.LogAsync("GenerateBill",
            $"Bill:{bill.Id} Meter:{meter.Id} Period:{period} Consumption:{consumption:N2}kWh Amount:₹{amount:N2}",
            "Success", ct);

        var billDto = new BillDto(bill.Id, bill.UserId, bill.MeterId, bill.Month, bill.Amount, bill.DueDate, bill.Status, bill.PaidOn);
        return new GenerateBillResultDto(true, false, false, false, null, billDto, alertDto);
    }
}
