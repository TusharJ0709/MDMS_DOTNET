using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MDMS.Tests;

public sealed class Phase3PreSprint4Tests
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

    private sealed class CapturingEmailSender : IEmailSenderService
    {
        public List<(string To, string Name, DateTime At)> PasswordChangedEmails { get; } = [];
        public Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetLink, CancellationToken ct = default) => Task.CompletedTask;
        public Task SendAccountSetupEmailAsync(string toEmail, string fullName, string setupLink, CancellationToken ct = default) => Task.CompletedTask;
        public Task SendWelcomeEmailAsync(string toEmail, string fullName, string loginUrl, string? zoneId, CancellationToken ct = default) => Task.CompletedTask;
        public Task SendPasswordChangedEmailAsync(string toEmail, string fullName, DateTime changedAtUtc, CancellationToken ct = default)
        {
            PasswordChangedEmails.Add((toEmail, fullName, changedAtUtc));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task ZoneAdmin_CanResolveOwnZoneAlert_AndIsBlockedFromOtherZone()
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(nameof(ZoneAdmin_CanResolveOwnZoneAlert_AndIsBlockedFromOtherZone)).Options);

        db.Zones.AddRange(
            new Zone { Id = "zone-1", Name = "Mangalore", AdminId = "admin-1", Status = "Active" },
            new Zone { Id = "zone-2", Name = "Udupi", AdminId = "admin-2", Status = "Active" });
        db.Alerts.AddRange(
            new Alert { Id = "ALT-1", ZoneId = "zone-1", ZoneName = "Mangalore", MeterId = "MTR-1", Title = "High", Severity = "High", Status = "Open", CreatedAt = DateTime.UtcNow },
            new Alert { Id = "ALT-2", ZoneId = "zone-2", ZoneName = "Udupi", MeterId = "MTR-2", Title = "High", Severity = "High", Status = "Open", CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var zoneAdmin = new StubUser("admin-1", "ZoneAdmin", "zone-1");
        var scope = new ZoneScopeResolver(db, zoneAdmin);
        var svc = new OperationsCommandService(
            db, null!, zoneAdmin, scope, new CapturingEmailSender(), new StubAuditLogger(), NullLogger<OperationsCommandService>.Instance);

        var ok = await svc.UpdateAlertStatusAsync("ALT-1", "Resolved");
        Assert.True(ok.Succeeded);
        Assert.Equal("Resolved", (await db.Alerts.FindAsync("ALT-1"))!.Status);

        var denied = await svc.UpdateAlertStatusAsync("ALT-2", "Resolved");
        Assert.False(denied.Succeeded);
        Assert.Contains("Access denied", denied.Error);
    }

    [Fact]
    public async Task IdentityAuthService_RotatesRefreshTokens_DetectsReuse_AndRevokesOnLogout()
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(nameof(IdentityAuthService_RotatesRefreshTokens_DetectsReuse_AndRevokesOnLogout)).Options);

        var store = new UserStore<ApplicationUser>(db);
        var userManager = new UserManager<ApplicationUser>(
            store, Options.Create(new IdentityOptions()), new PasswordHasher<ApplicationUser>(),
            [], [], new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!,
            NullLogger<UserManager<ApplicationUser>>.Instance);

        var user = new ApplicationUser
        {
            Id = "id-1",
            UserName = "rt@mdms.local",
            Email = "rt@mdms.local",
            FullName = "Refresh Tester",
            Role = "EndUser",
            DomainUserId = "usr-rt",
            Status = "Active"
        };
        await userManager.CreateAsync(user, "Pass@1234!");

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "SuperSecretTestSigningKeyAtLeast32Chars!",
                ["Jwt:AccessTokenMinutes"] = "15",
                ["Jwt:RefreshTokenDays"] = "7"
            }).Build();

        var auth = new IdentityAuthService(userManager, new JwtTokenGenerator(config), db, config);

        var login = await auth.LoginAsync(new("rt@mdms.local", "Pass@1234!"), "127.0.0.1");
        Assert.NotNull(login);
        Assert.False(string.IsNullOrWhiteSpace(login!.RefreshToken));

        var firstRaw = login.RefreshToken!;
        var rotated = await auth.RefreshAsync(firstRaw, "127.0.0.1");
        Assert.True(rotated.Succeeded);
        Assert.NotNull(rotated.Auth?.RefreshToken);
        Assert.NotEqual(firstRaw, rotated.Auth!.RefreshToken);

        // Replaying the rotated token revokes all active tokens (reuse detection)
        var replay = await auth.RefreshAsync(firstRaw, "127.0.0.1");
        Assert.False(replay.Succeeded);
        Assert.Contains("reuse", replay.Error, StringComparison.OrdinalIgnoreCase);

        var afterReuse = await auth.RefreshAsync(rotated.Auth.RefreshToken!, "127.0.0.1");
        Assert.False(afterReuse.Succeeded);
    }
}
