using System.Text.Json;
using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Persistence;

/// <summary>
/// Fills an EMPTY database from db.json.
/// If the database already has zones, it does nothing, so it is safe to run on every start.
/// </summary>
public static class DbSeeder
{
    private class SeedData
    {
        public List<Zone> Zones { get; set; } = [];
        public List<AppUser> Users { get; set; } = [];
        public List<Meter> Meters { get; set; } = [];
        public List<Bill> Bills { get; set; } = [];
        public List<BillDay> BillDays { get; set; } = [];
        public List<ChartSeries> ChartSeries { get; set; } = [];
        public List<MeterReading> Readings { get; set; } = [];
        public List<HourlyReading> HourlyReadings { get; set; } = [];
        public List<Alert> Alerts { get; set; } = [];
        public List<AppNotification> Notifications { get; set; } = [];
        public List<AuditLog> AuditLogs { get; set; } = [];
        public List<ZoneSettings> ZoneSettings { get; set; } = [];
        public List<EnterpriseSettings> EnterpriseSettings { get; set; } = [];
        public List<UserNotificationPreference> UserNotificationPreferences { get; set; } = [];
    }

    public static async Task SeedAsync(ApplicationDbContext db, string jsonPath, ILogger logger)
    {
        if (await db.Zones.AnyAsync())
        {
            logger.LogInformation("Database already has data - seeding skipped.");
            await BackfillSeededBillsAsync(db, logger);
            return;
        }

        if (!File.Exists(jsonPath))
        {
            logger.LogWarning("Seeding skipped: db.json not found at {Path}.", jsonPath);
            return;
        }

        await using var stream = File.OpenRead(jsonPath);
        var data = await JsonSerializer.DeserializeAsync<SeedData>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                   ?? throw new InvalidOperationException("db.json is empty.");

        db.Zones.AddRange(data.Zones);
        db.AppUsers.AddRange(data.Users);
        db.Meters.AddRange(data.Meters);
        db.Bills.AddRange(data.Bills);
        db.BillDays.AddRange(data.BillDays);
        db.ChartSeries.AddRange(data.ChartSeries);
        db.Readings.AddRange(data.Readings);
        db.HourlyReadings.AddRange(data.HourlyReadings);
        db.Alerts.AddRange(data.Alerts);
        db.Notifications.AddRange(data.Notifications);
        db.AuditLogs.AddRange(data.AuditLogs);
        db.ZoneSettings.AddRange(data.ZoneSettings);
        db.EnterpriseSettings.AddRange(data.EnterpriseSettings);

        // If db.json didn't include UserNotificationPreferences yet, auto-generate defaults for every user
        if (data.UserNotificationPreferences.Count > 0)
        {
            db.UserNotificationPreferences.AddRange(data.UserNotificationPreferences);
        }
        else
        {
            db.UserNotificationPreferences.AddRange(data.Users.Select((u, idx) => new UserNotificationPreference
            {
                Id = $"pref-{idx + 1}",
                UserId = u.Id,
                EmailEnabled = true,
                SmsEnabled = idx % 2 == 0
            }));
        }

        var rows = await db.SaveChangesAsync();
        logger.LogInformation("Seeded {Rows} rows from {Path}.", rows, jsonPath);
        await BackfillSeededBillsAsync(db, logger);
    }

    public static async Task BackfillSeededBillsAsync(ApplicationDbContext db, ILogger logger)
    {
        const decimal defaultTariff = 5.0m;
        var legacyBills = await db.Bills
            .Where(b => b.Amount > 0 && (b.TariffRate <= 0 || b.Consumption <= 0 || b.ClosingReading <= 0))
            .ToListAsync();

        if (legacyBills.Count == 0)
            return;

        foreach (var b in legacyBills)
        {
            var tariff = b.TariffRate > 0 ? b.TariffRate : defaultTariff;
            var consumption = b.Consumption > 0
                ? b.Consumption
                : Math.Round((double)(b.Amount / tariff), 2, MidpointRounding.AwayFromZero);
            var closing = b.ClosingReading > 0
                ? b.ClosingReading
                : Math.Round(b.OpeningReading + consumption, 2, MidpointRounding.AwayFromZero);

            b.TariffRate = tariff;
            b.Consumption = consumption;
            b.ClosingReading = closing;
            if (string.IsNullOrWhiteSpace(b.BillingPeriod))
                b.BillingPeriod = b.Month;
        }

        await db.SaveChangesAsync();
        logger.LogInformation("Backfilled calculation breakdown for {Count} seeded/legacy bill(s).", legacyBills.Count);
    }
}