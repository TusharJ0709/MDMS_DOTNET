using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using MDMS.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MDMS.Tests;

public sealed class Phase2WorkflowTests
{
    private sealed class StubCurrentUser(
        string? identityId,
        string? domainId,
        string? role,
        string? zoneId,
        string? email = "test@mdms.local") : ICurrentUserContext
    {
        public string? IdentityUserId => identityId;
        public string? DomainUserId => domainId;
        public string? Email => email;
        public string? Role => role;
        public string? ZoneId => zoneId;
        public bool IsAuthenticated => !string.IsNullOrWhiteSpace(identityId);
    }

    private sealed class StubAuditLogger(ApplicationDbContext db, ICurrentUserContext user) : IAuditLogger
    {
        public async Task LogAsync(string action, string resource, string status = "Success", CancellationToken ct = default)
        {
            db.AuditLogs.Add(new AuditLog
            {
                Id = $"log-{Guid.NewGuid():N}"[..12],
                Timestamp = DateTime.UtcNow,
                UserId = user.DomainUserId ?? "sys",
                UserName = user.Email ?? "sys@mdms.local",
                Action = action,
                Resource = resource,
                Status = status
            });
            await db.SaveChangesAsync(ct);
        }
    }

    private sealed class StubAuthService : IAuthService
    {
        public Task<LoginResponseDto?> LoginAsync(LoginRequestDto request, CancellationToken ct = default) =>
            Task.FromResult<LoginResponseDto?>(null);
        public Task<LoginResponseDto?> LoginAsync(LoginRequestDto request, string? ipAddress, CancellationToken ct = default) =>
            Task.FromResult<LoginResponseDto?>(null);
        public Task<RefreshTokenResultDto> RefreshAsync(string rawRefreshToken, string? ipAddress, CancellationToken ct = default) =>
            Task.FromResult(new RefreshTokenResultDto(false, "Stub", null));
        public Task RevokeRefreshTokenAsync(string? rawRefreshToken, string reason = "User logout", CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task<string?> GeneratePasswordResetTokenAsync(string email, CancellationToken ct = default) =>
            Task.FromResult<string?>("setup-token");
        public Task<(bool Succeeded, IEnumerable<string> Errors)> ResetPasswordAsync(ResetPasswordRequestDto request, CancellationToken ct = default) =>
            Task.FromResult((true, Enumerable.Empty<string>()));
        public Task<(bool Succeeded, IEnumerable<string> Errors)> ChangePasswordAsync(string userId, ChangePasswordRequestDto request, CancellationToken ct = default) =>
            Task.FromResult((true, Enumerable.Empty<string>()));
    }

    private sealed class StubEmailSender : IEmailSenderService
    {
        public Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetLink, CancellationToken ct = default) => Task.CompletedTask;
        public Task SendAccountSetupEmailAsync(string toEmail, string fullName, string setupLink, CancellationToken ct = default) => Task.CompletedTask;
        public Task SendWelcomeEmailAsync(string toEmail, string fullName, string loginUrl, string? zoneId, CancellationToken ct = default) => Task.CompletedTask;
        public Task SendPasswordChangedEmailAsync(string toEmail, string fullName, DateTime changedAtUtc, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static ApplicationDbContext CreateDb(string name)
    {
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name)
            .Options;
        var db = new ApplicationDbContext(opts);

        db.Zones.AddRange(
            new Zone
            {
                Id = "zone-mangalore",
                Name = "Mangalore",
                Location = "Dakshina Kannada",
                Pincode = "575001",
                AdminId = "admin-1",
                AdminName = "Sahana Nayak",
                Status = "Active",
                Latitude = 12.9141,
                Longitude = 74.8560,
                MeterCount = 1
            },
            new Zone
            {
                Id = "zone-udupi",
                Name = "Udupi",
                Location = "Udupi",
                Pincode = "576101",
                AdminId = "admin-2",
                AdminName = "Pranav Shetty",
                Status = "Active",
                Latitude = 13.3409,
                Longitude = 74.7421,
                MeterCount = 1
            });

        db.AppUsers.AddRange(
            new AppUser { Id = "usr-1", Name = "Ananya Rao", Email = "ananya@mdms.local", Role = "end-user", ZoneId = "zone-mangalore", Status = "Active", MeterCount = 1 },
            new AppUser { Id = "usr-2", Name = "Karthik Hegde", Email = "karthik@mdms.local", Role = "end-user", ZoneId = "zone-udupi", Status = "Active", MeterCount = 1 });

        db.Meters.AddRange(
            new Meter { Id = "MTR-101", OwnerId = "usr-1", OwnerName = "Ananya Rao", ZoneId = "zone-mangalore", ZoneName = "Mangalore", Status = "Active", LastReading = 250, LastReadingAt = DateTime.UtcNow, TariffCategory = "Domestic LT-1", Address = "MG Road" },
            new Meter { Id = "MTR-202", OwnerId = "usr-2", OwnerName = "Karthik Hegde", ZoneId = "zone-udupi", ZoneName = "Udupi", Status = "Active", LastReading = 400, LastReadingAt = DateTime.UtcNow, TariffCategory = "Commercial LT-3", Address = "Manipal" });

        db.Readings.AddRange(
            new MeterReading { Id = "r1", MeterId = "MTR-101", Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)), Reading = 240, Difference = 12.5, Notes = "Daily" },
            new MeterReading { Id = "r2", MeterId = "MTR-101", Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)), Reading = 250, Difference = 10.0, Notes = "Daily" });

        db.Alerts.Add(new Alert
        {
            Id = "ALT-1",
            ZoneId = "zone-mangalore",
            ZoneName = "Mangalore",
            MeterId = "MTR-101",
            Title = "High Load",
            Severity = "Critical",
            Status = "Open",
            CreatedAt = DateTime.UtcNow
        });

        db.Bills.Add(new Bill
        {
            Id = "BILL-101",
            UserId = "usr-1",
            MeterId = "MTR-101",
            Month = "2026-11",
            Amount = 1450m,
            DueDate = new DateOnly(2026, 12, 15),
            Status = "Pending"
        });
        db.BillDays.Add(new BillDay
        {
            Id = "BD-1",
            BillId = "BILL-101",
            Date = new DateOnly(2026, 11, 1),
            Reading = 240,
            Consumption = 12.5,
            Cost = 95m
        });

        db.SaveChanges();
        return db;
    }

    [Fact]
    public void JwtTokenGenerator_IncludesRequiredClaimsWithoutSensitiveEmail()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "SuperSecretTestSigningKeyAtLeast32Chars!",
                ["Jwt:Issuer"] = "MDMS.API",
                ["Jwt:Audience"] = "MDMS.Web",
                ["Jwt:ExpiryMinutes"] = "30"
            })
            .Build();

        var gen = new JwtTokenGenerator(config);
        var user = new ApplicationUser
        {
            Id = "id-123",
            DomainUserId = "usr-1",
            Email = "ananya@mdms.local",
            Role = "ZoneAdmin",
            ZoneId = "zone-mangalore"
        };

        var (token, expires) = gen.Generate(user);
        Assert.True(expires > DateTime.UtcNow);

        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Contains(parsed.Claims, c => c.Type == JwtRegisteredClaimNames.Sub && c.Value == "usr-1");
        Assert.Contains(parsed.Claims, c => c.Type == "identity_id" && c.Value == "id-123");
        Assert.Contains(parsed.Claims, c => c.Type == "domain_user_id" && c.Value == "usr-1");
        Assert.Contains(parsed.Claims, c => c.Type == "zone_id" && c.Value == "zone-mangalore");
        Assert.DoesNotContain(parsed.Claims, c => c.Type == ClaimTypes.Email);
    }

    [Fact]
    public async Task ZoneReadService_MapsAdminAndStatusProperly_AndComputesMapMarkers()
    {
        await using var db = CreateDb(nameof(ZoneReadService_MapsAdminAndStatusProperly_AndComputesMapMarkers));
        var svc = new ZoneReadService(db);

        var zones = await svc.GetZonesAsync();
        Assert.Equal("Sahana Nayak", zones[0].AdminName);
        Assert.Equal("Active", zones[0].Status);

        var pagedZones = await svc.GetZonesPagedAsync(sortBy: "metercount", sortDir: "desc", page: 1, pageSize: 10);
        Assert.Equal(2, pagedZones.TotalCount);
        Assert.Equal(2, pagedZones.Items.Count);

        var custSvc = new CustomerReadService(db);
        var pagedCusts = await custSvc.GetCustomersPagedAsync(sortBy: "metercount", sortDir: "desc", page: 1, pageSize: 10);
        Assert.Equal(2, pagedCusts.TotalCount);
        Assert.Equal(2, pagedCusts.Items.Count);

        var markers = await svc.GetZoneMapSummariesAsync(scopedZoneId: "zone-mangalore");
        var marker = Assert.Single(markers);
        Assert.Equal("Mangalore", marker.Name);
        Assert.Equal(1, marker.CustomerCount);
        Assert.Equal(1, marker.CriticalAlertCount);
        Assert.Equal(22.5, marker.MonthlyConsumptionKwh);
    }

    [Fact]
    public async Task MeterCommandService_EnforcesZoneScope_AndOptimisticConcurrency()
    {
        await using var db = CreateDb(nameof(MeterCommandService_EnforcesZoneScope_AndOptimisticConcurrency));
        var zoneAdmin = new StubCurrentUser("id-za", "admin-1", "ZoneAdmin", "zone-mangalore");
        var scope = new ZoneScopeResolver(db, zoneAdmin);
        var audit = new StubAuditLogger(db, zoneAdmin);
        var cmd = new MeterCommandService(db, zoneAdmin, scope, audit);

        // Cross-zone toggle rejected
        var crossZone = await cmd.ToggleMeterStatusAsync("MTR-202");
        Assert.False(crossZone.Succeeded);
        Assert.Contains("another zone", crossZone.Error, StringComparison.OrdinalIgnoreCase);

        // Cross-zone owner rejected on create
        var wrongOwner = await cmd.CreateMeterAsync(new CreateMeterRequestDto("MTR-999", "usr-2", "zone-mangalore", "Domestic LT-1", "Addr"));
        Assert.False(wrongOwner.Succeeded);

        // Stale ExpectedVersion rejected
        var staleUpdate = await cmd.UpdateMeterAsync("MTR-101", new UpdateMeterRequestDto("usr-1", "zone-mangalore", "Domestic LT-1", "Updated", "Active", ExpectedVersion: 99));
        Assert.False(staleUpdate.Succeeded);
        Assert.Contains("modified", staleUpdate.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CsvWorkflowService_EscapesFormulaInjection_AndEnforcesBulkDeactivateScope()
    {
        await using var db = CreateDb(nameof(CsvWorkflowService_EscapesFormulaInjection_AndEnforcesBulkDeactivateScope));
        var zoneAdmin = new StubCurrentUser("id-za", "admin-1", "ZoneAdmin", "zone-mangalore");
        var scope = new ZoneScopeResolver(db, zoneAdmin);
        var audit = new StubAuditLogger(db, zoneAdmin);
        var config = new ConfigurationBuilder().Build();

        // Safe CSV formula injection neutralization
        Assert.Equal("'=SUM(A1:A2)", CsvWorkflowService.SafeCsvCell("=SUM(A1:A2)"));
        Assert.Equal("'+cmd", CsvWorkflowService.SafeCsvCell("+cmd"));
        Assert.Equal("'@alert", CsvWorkflowService.SafeCsvCell("@alert"));

        var svc = new CsvWorkflowService(
            db, null!, zoneAdmin, scope, new StubAuthService(), new StubEmailSender(), config, audit);

        // Preview valid and invalid meter rows
        const string csv = "MeterId,OwnerEmail,Address,ZoneId\nMTR-500,ananya@mdms.local,New Street,zone-mangalore\nMTR-501,karthik@mdms.local,Other,zone-udupi\n";
        await using var ms = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var preview = await svc.PreviewMetersCsvAsync(ms);
        Assert.Equal(2, preview.TotalRows);
        Assert.Equal(1, preview.ValidCount);
        Assert.Equal(1, preview.InvalidCount);
        Assert.NotNull(preview.ErrorReportCsv);

        // Bulk deactivate enforces zone boundary
        var bulk = await svc.BulkDeactivateMetersAsync(["MTR-101", "MTR-202"]);
        Assert.Equal(1, bulk.SucceededCount);
        Assert.Equal(1, bulk.FailedCount);
    }

    [Fact]
    public async Task ReportService_EnforcesRoleScope_AndGeneratesValidPdf()
    {
        await using var db = CreateDb(nameof(ReportService_EnforcesRoleScope_AndGeneratesValidPdf));
        var endUser = new StubCurrentUser("id-u1", "usr-1", "EndUser", "zone-mangalore");
        var scope = new ZoneScopeResolver(db, endUser);
        var audit = new StubAuditLogger(db, endUser);
        var reports = new ReportService(db, endUser, scope, audit);

        // EndUser blocked from Enterprise report
        var (_, forbiddenEnt) = await reports.GetConsumptionReportAsync("enterprise", "month", null, null, null, null);
        Assert.True(forbiddenEnt);

        // EndUser blocked from other customer's meter report
        var (_, forbiddenMeter) = await reports.GetConsumptionReportAsync("meter", "week", null, "MTR-202", null, null);
        Assert.True(forbiddenMeter);

        // EndUser allowed own bill PDF
        var (bytes, fileName, notFound, forbiddenBill) = await reports.GenerateBillPdfAsync("BILL-101");
        Assert.False(notFound);
        Assert.False(forbiddenBill);
        Assert.NotNull(bytes);
        Assert.StartsWith("%PDF-1.4", Encoding.ASCII.GetString(bytes![..8]));
        Assert.Contains("BILL-101", fileName);
    }

    [Fact]
    public async Task EndUserPagingServices_PaginateReadingsAndNotificationsCorrectly()
    {
        await using var db = CreateDb(nameof(EndUserPagingServices_PaginateReadingsAndNotificationsCorrectly));
        db.Notifications.AddRange(
            new AppNotification { Id = "n1", UserId = "usr-1", Title = "Bill Due", Message = "Pay soon", Type = "billing", Read = false, CreatedAt = DateTime.UtcNow.AddMinutes(-10) },
            new AppNotification { Id = "n2", UserId = "usr-1", Title = "Payment Received", Message = "Thanks", Type = "billing", Read = true, CreatedAt = DateTime.UtcNow.AddMinutes(-5) },
            new AppNotification { Id = "n3", UserId = "usr-1", Title = "Maintenance", Message = "Scheduled", Type = "system", Read = false, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var meterSvc = new MeterReadService(db);
        var readingsPage = await meterSvc.GetMeterDailyReadingsPagedAsync("MTR-101", sortBy: "difference", sortDir: "desc", page: 1, pageSize: 1);
        Assert.NotNull(readingsPage);
        Assert.Equal(2, readingsPage!.TotalCount);
        Assert.Single(readingsPage.Items);
        Assert.Equal(12.5, readingsPage.Items[0].Difference);

        var opsSvc = new OperationsReadService(db);
        var notifPage = await opsSvc.GetNotificationsPagedAsync("usr-1", unreadOnly: true, page: 1, pageSize: 1);
        Assert.Equal(2, notifPage.TotalCount);
        Assert.Single(notifPage.Items);
        Assert.Equal("Maintenance", notifPage.Items[0].Title);
    }

    [Fact]
    public async Task SmtpEmailSenderService_SimulatesWhenHostMissing_AndAttemptsNetworkSendWhenConfigured()
    {
        var emptyConfig = new ConfigurationBuilder().Build();
        var simSender = new SmtpEmailSenderService(emptyConfig, NullLogger<SmtpEmailSenderService>.Instance);

        await simSender.SendWelcomeEmailAsync("user@mdms.local", "Test User", "http://localhost:5095/login", "zone-1");
        await simSender.SendAccountSetupEmailAsync("user@mdms.local", "Test User", "http://localhost:5095/reset-password?email=user@mdms.local&token=abc");
        await simSender.SendPasswordResetEmailAsync("user@mdms.local", "Test User", "http://localhost:5095/reset-password?email=user@mdms.local&token=abc");

        var closedPortConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Smtp:Host"] = "127.0.0.1",
                ["Smtp:Port"] = "1",
                ["Smtp:Sender"] = "noreply@mdms.local",
                ["Smtp:EnableSsl"] = "false"
            })
            .Build();
        var netSender = new SmtpEmailSenderService(closedPortConfig, NullLogger<SmtpEmailSenderService>.Instance);

        await Assert.ThrowsAnyAsync<System.Net.Mail.SmtpException>(() =>
            netSender.SendPasswordResetEmailAsync("user@mdms.local", "Test User", "http://localhost:5095/reset-password"));
    }
}
