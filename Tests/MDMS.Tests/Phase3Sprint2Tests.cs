using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MDMS.Tests;

public sealed class Phase3Sprint2Tests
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

    private sealed class RecordingPublisher : IMeterCommandQueuePublisher
    {
        public List<MeterCommandQueueMessage> Messages { get; } = [];
        public Task PublishAsync(MeterCommandQueueMessage message, CancellationToken ct = default)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private static ApplicationDbContext CreateDb(string name)
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name).Options);

        db.Zones.AddRange(
            new Zone { Id = "zone-1", Name = "Mangalore", AdminId = "admin-1", Status = "Active" },
            new Zone { Id = "zone-2", Name = "Udupi", AdminId = "admin-2", Status = "Active" });
        db.AppUsers.Add(new AppUser { Id = "usr-1", Name = "Ananya", Email = "ananya@mdms.local", Role = "end-user", ZoneId = "zone-1", Status = "Active" });
        db.Meters.AddRange(
            new Meter { Id = "MTR-101", OwnerId = "usr-1", ZoneId = "zone-1", ZoneName = "Mangalore", Status = "Active", LastReading = 1425.60 },
            new Meter { Id = "MTR-102", OwnerId = "usr-1", ZoneId = "zone-1", ZoneName = "Mangalore", Status = "Active", LastReading = 880.10 },
            new Meter { Id = "MTR-202", OwnerId = "usr-1", ZoneId = "zone-2", ZoneName = "Udupi", Status = "Active", LastReading = 510.00 });
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task BulkCommandService_EnforcesValidationAndZoneScope_AndQueuesCommands()
    {
        await using var db = CreateDb(nameof(BulkCommandService_EnforcesValidationAndZoneScope_AndQueuesCommands));
        var zoneAdmin = new StubUser("admin-1", "ZoneAdmin", "zone-1");
        var scope = new ZoneScopeResolver(db, zoneAdmin);
        var pub = new RecordingPublisher();
        var svc = new BulkCommandService(db, zoneAdmin, scope, pub, new StubAuditLogger(), NullLogger<BulkCommandService>.Instance);

        // Invalid command type rejected
        var badType = await svc.SubmitBulkCommandAsync(new BulkCommandSubmitRequestDto("RebootMeter", ["MTR-101"]));
        Assert.False(badType.Succeeded);

        // Cross-zone meter rejected for ZoneAdmin
        var crossZone = await svc.SubmitBulkCommandAsync(new BulkCommandSubmitRequestDto("PingMeter", ["MTR-101", "MTR-202"]));
        Assert.False(crossZone.Succeeded);
        Assert.True(crossZone.IsForbidden);

        // Valid zone-scoped bulk command persists & queues
        var ok = await svc.SubmitBulkCommandAsync(new BulkCommandSubmitRequestDto("PingMeter", ["MTR-101", "MTR-102"]));
        Assert.True(ok.Succeeded);
        Assert.NotNull(ok.Request);
        Assert.Equal("Queued", ok.Request!.Status);
        Assert.Equal(2, ok.Request.TotalCount);
        Assert.Equal(2, pub.Messages.Count);
        Assert.All(db.MeterCommands.ToList(), c => Assert.Equal("Queued", c.Status));
    }
}
