using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MDMS.Tests;

public sealed class Phase3WorkflowTests
{
    private static ApplicationDbContext CreateDb(string name) => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(name).Options);

    private static IConfiguration Configuration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(x => x.Key, x => (string?)x.Value)).Build();

    [Fact]
    public async Task BillGeneration_UsesReadingDeltaFixedTariffPreventsDuplicatesAndCreatesThresholdAlert()
    {
        await using var db = CreateDb(nameof(BillGeneration_UsesReadingDeltaFixedTariffPreventsDuplicatesAndCreatesThresholdAlert));
        db.Zones.Add(new Zone { Id = "zone-1", Name = "North", Status = "Active" });
        db.AppUsers.Add(new AppUser { Id = "customer-1", Name = "Customer", Email = "customer@mdms.local", Role = "end-user", ZoneId = "zone-1", Status = "Active" });
        db.Meters.Add(new Meter { Id = "MTR-1", OwnerId = "customer-1", OwnerName = "Customer", ZoneId = "zone-1", ZoneName = "North", Status = "Active" });
        db.Readings.AddRange(
            new MeterReading { Id = "r0", MeterId = "MTR-1", Date = new DateOnly(2026, 9, 30), Reading = 100, Difference = 4 },
            new MeterReading { Id = "r1", MeterId = "MTR-1", Date = new DateOnly(2026, 10, 1), Reading = 110, Difference = 10 },
            new MeterReading { Id = "r2", MeterId = "MTR-1", Date = new DateOnly(2026, 10, 31), Reading = 150, Difference = 40 });
        await db.SaveChangesAsync();

        var service = new BillingWorkflowService(db, Configuration(
            ("Billing:RatePerKwh", "5"), ("Alerts:HighConsumptionThresholdKwh", "40")));
        var generated = await service.GenerateBillAsync("MTR-1", "2026-10");

        Assert.True(generated.Succeeded);
        Assert.Equal(50m, generated.Bill!.ConsumptionKwh);
        Assert.Equal(250m, generated.Bill.Amount);
        Assert.True(generated.HighConsumptionAlertCreated);
        Assert.Equal(2, generated.Bill.DailyBreakdown.Count);
        Assert.Equal(1, await db.Alerts.CountAsync());

        var duplicate = await service.GenerateBillAsync("MTR-1", "2026-10");
        Assert.False(duplicate.Succeeded);
        Assert.Contains("already exists", duplicate.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await db.Bills.CountAsync());
    }

    [Fact]
    public async Task PaymentWorkflow_PersistsFailureThenSuccessAndRejectsSecondSuccessfulPayment()
    {
        await using var db = CreateDb(nameof(PaymentWorkflow_PersistsFailureThenSuccessAndRejectsSecondSuccessfulPayment));
        db.Zones.Add(new Zone { Id = "zone-1", Name = "North", Status = "Active" });
        db.AppUsers.Add(new AppUser { Id = "customer-1", Name = "Customer", Email = "customer@mdms.local", Role = "end-user", ZoneId = "zone-1", Status = "Active" });
        db.Meters.Add(new Meter { Id = "MTR-1", OwnerId = "customer-1", ZoneId = "zone-1", Status = "Active" });
        db.Bills.Add(new Bill { Id = "bill-1", UserId = "customer-1", MeterId = "MTR-1", Month = "2026-10", Amount = 75m, Status = "Unpaid", DueDate = new DateOnly(2026, 11, 10) });
        await db.SaveChangesAsync();

        var gateway = new SequencePaymentGateway(false, true, true);
        var service = new PaymentWorkflowService(db, gateway);
        var failed = await service.PayAsync("bill-1", "customer-1", "UPI");
        Assert.False(failed.Succeeded);
        Assert.Equal("Unpaid", failed.BillStatus);
        Assert.Equal("Failed", failed.Transaction!.Status);

        var succeeded = await service.PayAsync("bill-1", "customer-1", "Card");
        Assert.True(succeeded.Succeeded);
        Assert.Equal("Paid", succeeded.BillStatus);
        Assert.Equal("Succeeded", succeeded.Transaction!.Status);

        var repeated = await service.PayAsync("bill-1", "customer-1", "Net Banking");
        Assert.False(repeated.Succeeded);
        Assert.Null(repeated.Transaction);
        Assert.Equal(2, await db.PaymentTransactions.CountAsync());
    }

    [Fact]
    public async Task MeterCommandProcessor_IsIdempotentAfterTheResultIsSaved()
    {
        await using var db = CreateDb(nameof(MeterCommandProcessor_IsIdempotentAfterTheResultIsSaved));
        db.Zones.Add(new Zone { Id = "zone-1", Name = "North", Status = "Active" });
        db.AppUsers.Add(new AppUser { Id = "customer-1", Name = "Customer", Email = "customer@mdms.local", Role = "end-user", ZoneId = "zone-1", Status = "Active" });
        db.Meters.Add(new Meter { Id = "MTR-1", OwnerId = "customer-1", ZoneId = "zone-1", Status = "Active", LastReading = 456.7, LastReadingAt = DateTime.UtcNow });
        db.BulkCommandRequests.Add(new BulkCommandRequest { Id = "request-1", CommandType = "Request Latest Reading", CommandCount = 1 });
        db.MeterCommands.Add(new MeterCommand { Id = "command-1", BulkCommandRequestId = "request-1", MeterId = "MTR-1", CommandType = "Request Latest Reading" });
        await db.SaveChangesAsync();

        var processor = new MeterCommandProcessor(db, NullLogger<MeterCommandProcessor>.Instance);
        await processor.ProcessAsync("command-1");
        await processor.ProcessAsync("command-1");

        var command = await db.MeterCommands.SingleAsync(c => c.Id == "command-1");
        Assert.Equal("Succeeded", command.Status);
        Assert.Equal(1, command.AttemptCount);
        Assert.Contains("456.7", command.Result);
        Assert.Equal("Succeeded", (await db.BulkCommandRequests.SingleAsync()).Status);
    }

    private sealed class SequencePaymentGateway(params bool[] outcomes) : IMockPaymentGateway
    {
        private readonly Queue<bool> _outcomes = new(outcomes);
        public Task<bool> AttemptAsync(string method, decimal amount, CancellationToken cancellationToken = default) =>
            Task.FromResult(_outcomes.Dequeue());
    }
}
