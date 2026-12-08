using MDMS.Application.DTOs;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MDMS.Tests;

public sealed class Phase3Sprint3Tests
{
    private static ApplicationDbContext CreateDb(string name)
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name).Options);

        db.Zones.Add(new Zone { Id = "zone-1", Name = "Mangalore", AdminId = "admin-1", Status = "Active" });
        db.AppUsers.Add(new AppUser { Id = "usr-1", Name = "Ananya", Email = "ananya@mdms.local", Role = "end-user", ZoneId = "zone-1", Status = "Active" });
        db.Meters.AddRange(
            new Meter { Id = "MTR-ACTIVE", OwnerId = "usr-1", ZoneId = "zone-1", ZoneName = "Mangalore", Status = "Active", LastReading = 1425.60, LastReadingAt = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc) },
            new Meter { Id = "MTR-INACTIVE", OwnerId = "usr-1", ZoneId = "zone-1", ZoneName = "Mangalore", Status = "Inactive", LastReading = 500.00, LastReadingAt = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc) });
        db.Readings.Add(new MeterReading
        {
            Id = "rd-1", MeterId = "MTR-ACTIVE", Date = new DateOnly(2026, 12, 5), Reading = 1450.25, Difference = 24.65
        });
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task SimulatedMeterCommandHandler_HandlesPingAndLatestReading()
    {
        await using var db = CreateDb(nameof(SimulatedMeterCommandHandler_HandlesPingAndLatestReading));
        var handler = new SimulatedMeterCommandHandler(db);

        var pingOk = await handler.ExecuteAsync("MTR-ACTIVE", "PingMeter");
        Assert.True(pingOk.Succeeded);
        Assert.Contains("Reachable", pingOk.ResultPayload);

        var pingFail = await handler.ExecuteAsync("MTR-INACTIVE", "PingMeter");
        Assert.False(pingFail.Succeeded);
        Assert.Contains("Inactive", pingFail.ErrorMessage);

        var readingOk = await handler.ExecuteAsync("MTR-ACTIVE", "RequestLatestReading");
        Assert.True(readingOk.Succeeded);
        Assert.Contains("1,450.25", readingOk.ResultPayload);

        var readingFail = await handler.ExecuteAsync("MTR-INACTIVE", "RequestLatestReading");
        Assert.False(readingFail.Succeeded);
        Assert.Contains("Inactive", readingFail.ErrorMessage);
    }

    [Fact]
    public async Task MeterCommandProcessor_UpdatesBulkTotals_AndIsIdempotentOnDuplicates()
    {
        await using var db = CreateDb(nameof(MeterCommandProcessor_UpdatesBulkTotals_AndIsIdempotentOnDuplicates));
        var bulk = new BulkCommandRequest
        {
            Id = "BLK-TEST1", CommandType = "PingMeter", RequestedByUserId = "admin-1",
            RequestedByEmail = "admin@mdms.local", ZoneId = "zone-1", TotalCount = 2, Status = "Queued"
        };
        var c1 = new MeterCommand
        {
            Id = "CMD-1", BulkCommandRequestId = "BLK-TEST1", MeterId = "MTR-ACTIVE",
            ZoneId = "zone-1", CommandType = "PingMeter", Status = "Queued"
        };
        var c2 = new MeterCommand
        {
            Id = "CMD-2", BulkCommandRequestId = "BLK-TEST1", MeterId = "MTR-INACTIVE",
            ZoneId = "zone-1", CommandType = "PingMeter", Status = "Queued"
        };
        db.BulkCommandRequests.Add(bulk);
        db.MeterCommands.AddRange(c1, c2);
        await db.SaveChangesAsync();

        var processor = new MeterCommandProcessor(
            db, new SimulatedMeterCommandHandler(db), NullLogger<MeterCommandProcessor>.Instance);

        await processor.ProcessAsync(new MeterCommandQueueMessage("CMD-1", "BLK-TEST1", "MTR-ACTIVE", "PingMeter"));
        await processor.ProcessAsync(new MeterCommandQueueMessage("CMD-2", "BLK-TEST1", "MTR-INACTIVE", "PingMeter"));

        // Duplicate delivery of CMD-1 must be ignored (AttemptCount remains 1)
        await processor.ProcessAsync(new MeterCommandQueueMessage("CMD-1", "BLK-TEST1", "MTR-ACTIVE", "PingMeter"));

        var updatedC1 = await db.MeterCommands.FindAsync("CMD-1");
        var updatedC2 = await db.MeterCommands.FindAsync("CMD-2");
        var updatedBulk = await db.BulkCommandRequests.FindAsync("BLK-TEST1");

        Assert.Equal("Succeeded", updatedC1!.Status);
        Assert.Equal(1, updatedC1.AttemptCount);
        Assert.Equal("Failed", updatedC2!.Status);
        Assert.Equal("PartialFailure", updatedBulk!.Status);
        Assert.Equal(1, updatedBulk.SucceededCount);
        Assert.Equal(1, updatedBulk.FailedCount);
        Assert.NotNull(updatedBulk.CompletedAt);
    }
}
