using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using MDMS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MDMS.Tests;

public sealed class Phase3Sprint1Tests
{
    private sealed class StubUser(string domainId, string role, string? zoneId) : ICurrentUserContext
    {
        public string? IdentityUserId => $"id-{domainId}";
        public string? DomainUserId => domainId;
        public string? Email => $"{domainId}@mdms.local";
        public string? Role => role;
        public string? ZoneId => zoneId;
        public bool IsAuthenticated => true;
    }

    private sealed class StubAuditLogger : IAuditLogger
    {
        public Task LogAsync(string action, string resource, string status = "Success", CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private static ApplicationDbContext CreateDb(string name)
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name).Options);

        db.Zones.Add(new Zone { Id = "zone-1", Name = "Mangalore", AdminId = "admin-1", Status = "Active" });
        db.AppUsers.Add(new AppUser { Id = "usr-1", Name = "Ananya", Email = "ananya@mdms.local", Role = "end-user", ZoneId = "zone-1", Status = "Active" });
        db.Meters.AddRange(
            new Meter { Id = "MTR-HIGH", OwnerId = "usr-1", OwnerName = "Ananya", ZoneId = "zone-1", ZoneName = "Mangalore", Status = "Active" },
            new Meter { Id = "MTR-LOW", OwnerId = "usr-1", OwnerName = "Ananya", ZoneId = "zone-1", ZoneName = "Mangalore", Status = "Active" });
        db.Readings.AddRange(
            new MeterReading { Id = "r1", MeterId = "MTR-HIGH", Date = new DateOnly(2026, 11, 1), Reading = 1000, Difference = 10 },
            new MeterReading { Id = "r2", MeterId = "MTR-HIGH", Date = new DateOnly(2026, 11, 28), Reading = 1250, Difference = 250 },
            new MeterReading { Id = "r3", MeterId = "MTR-LOW", Date = new DateOnly(2026, 11, 1), Reading = 500, Difference = 5 },
            new MeterReading { Id = "r4", MeterId = "MTR-LOW", Date = new DateOnly(2026, 11, 28), Reading = 700, Difference = 200 });
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task BillingCommandService_CalculatesFixedRate_PreventsDuplicate_AndTriggersAlertOnlyAboveThreshold()
    {
        await using var db = CreateDb(nameof(BillingCommandService_CalculatesFixedRate_PreventsDuplicate_AndTriggersAlertOnlyAboveThreshold));
        var admin = new StubUser("admin-1", "ZoneAdmin", "zone-1");
        var scope = new ZoneScopeResolver(db, admin);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Billing:FixedTariffPerKwh"] = "5.0",
                ["Alerts:HighConsumptionThresholdKwh"] = "200.0"
            }).Build();
        var svc = new BillingCommandService(db, admin, scope, config, new StubAuditLogger());

        // 250 kWh > 200 -> bill ₹1250 + 1 alert
        var high = await svc.GenerateBillAsync(new GenerateBillRequestDto("MTR-HIGH", "2026-11"));
        Assert.True(high.Succeeded);
        Assert.Equal(1250.00m, high.Bill!.Amount);
        Assert.NotNull(high.GeneratedAlert);
        Assert.Equal(250.0, high.GeneratedAlert!.Consumption);

        // Duplicate rejected
        var dup = await svc.GenerateBillAsync(new GenerateBillRequestDto("MTR-HIGH", "2026-11"));
        Assert.False(dup.Succeeded);
        Assert.True(dup.IsConflict);

        // Exactly 200 kWh <= 200 -> bill ₹1000 + NO alert
        var low = await svc.GenerateBillAsync(new GenerateBillRequestDto("MTR-LOW", "2026-11"));
        Assert.True(low.Succeeded);
        Assert.Equal(1000.00m, low.Bill!.Amount);
        Assert.Null(low.GeneratedAlert);
        Assert.Single(db.Alerts);
    }

    [Fact]
    public async Task MockPaymentService_HandlesFailureAndSuccess_AndUpdatesBillStatus()
    {
        await using var db = CreateDb(nameof(MockPaymentService_HandlesFailureAndSuccess_AndUpdatesBillStatus));
        db.Bills.Add(new Bill
        {
            Id = "BILL-1", UserId = "usr-1", MeterId = "MTR-LOW", Month = "2026-11",
            BillingPeriod = "2026-11", Amount = 1000m, DueDate = new DateOnly(2026, 12, 15), Status = "Unpaid"
        });
        await db.SaveChangesAsync();

        var owner = new StubUser("usr-1", "EndUser", "zone-1");
        var scope = new ZoneScopeResolver(db, owner);
        var svc = new MockPaymentService(db, owner, scope, new StubAuditLogger());

        var fail = await svc.ProcessMockPaymentAsync("BILL-1", new MockPaymentRequestDto("UPI", SimulateFailure: true));
        Assert.False(fail.Succeeded);
        Assert.Equal("Failed", fail.Transaction!.Status);
        Assert.Equal("Unpaid", (await db.Bills.FindAsync("BILL-1"))!.Status);

        var ok = await svc.ProcessMockPaymentAsync("BILL-1", new MockPaymentRequestDto("Card", SimulateFailure: false));
        Assert.True(ok.Succeeded);
        Assert.Equal("Succeeded", ok.Transaction!.Status);
        Assert.Equal("Paid", (await db.Bills.FindAsync("BILL-1"))!.Status);
        Assert.Equal(2, db.PaymentTransactions.Count());
    }
}
