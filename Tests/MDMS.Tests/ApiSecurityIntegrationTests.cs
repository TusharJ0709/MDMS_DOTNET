using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace MDMS.Tests;

public sealed class ApiSecurityIntegrationTests
{
    private const string Issuer = "MDMS.API.Tests";
    private const string Audience = "MDMS.Web.Tests";
    private const string SigningKey = "TestOnlySigningKey_AtLeast32Chars!";

    private sealed class ApiFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"mdms-api-tests-{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Jwt:Key", SigningKey);
            builder.UseSetting("Jwt:Issuer", Issuer);
            builder.UseSetting("Jwt:Audience", Audience);
            builder.UseSetting("Jwt:ExpiryMinutes", "30");
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Database=unused;Username=test;Password=test");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=unused;Username=test;Password=test",
                    ["Jwt:Key"] = SigningKey,
                    ["Jwt:Issuer"] = Issuer,
                    ["Jwt:Audience"] = Audience,
                    ["Jwt:ExpiryMinutes"] = "30"
                }));

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
                services.RemoveAll<ApplicationDbContext>();
                services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase(_databaseName));
            });
        }
    }

    [Fact]
    public async Task ProtectedApi_RejectsMissingMalformedTamperedAndExpiredTokens()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/meters")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "not-a-jwt");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/meters")).StatusCode);

        var tamperedParts = CreateToken("identity-customer-1", "customer-1", "EndUser", "zone-1", DateTime.UtcNow.AddMinutes(30)).Split('.');
        tamperedParts[2] += "x";
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", string.Join('.', tamperedParts));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/meters")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", CreateToken("identity-customer-1", "customer-1", "EndUser", "zone-1", DateTime.UtcNow.AddMinutes(-5)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/meters")).StatusCode);
    }

    [Fact]
    public async Task EndUserCannotReadAnotherCustomersBill()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        await SeedApiDataAsync(factory);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", CreateToken("identity-customer-1", "customer-1", "EndUser", "zone-1", DateTime.UtcNow.AddMinutes(30)));

        var response = await client.GetAsync("/api/bills/BILL-2");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task EndUserCannotCallZoneAdminCustomerList()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        await SeedApiDataAsync(factory);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", CreateToken("identity-customer-1", "customer-1", "EndUser", "zone-1", DateTime.UtcNow.AddMinutes(30)));

        var response = await client.GetAsync("/api/customers");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ZoneAdminCannotReadMeterFromAnotherZone()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        await SeedApiDataAsync(factory);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer", CreateToken("identity-admin-1", "admin-1", "ZoneAdmin", "zone-1", DateTime.UtcNow.AddMinutes(30)));

        var response = await client.GetAsync("/api/meters/MTR-2");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PhaseTwoDoesNotExposePaymentProcessingRoute()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/bills/BILL-1/pay", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static string CreateToken(string identityId, string domainId, string role, string zoneId, DateTime expiresAtUtc)
    {
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, domainId),
            new Claim("identity_id", identityId),
            new Claim("domain_user_id", domainId),
            new Claim(ClaimTypes.Role, role),
            new Claim("zone_id", zoneId),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        var signingCredentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256);
        var notBefore = expiresAtUtc <= DateTime.UtcNow
            ? expiresAtUtc.AddMinutes(-1)
            : DateTime.UtcNow.AddMinutes(-2);
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: claims,
            notBefore: notBefore,
            expires: expiresAtUtc,
            signingCredentials: signingCredentials));
    }

    private static async Task SeedApiDataAsync(ApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
        db.Zones.AddRange(
            new Zone { Id = "zone-1", Name = "North", Location = "North", Status = "Active" },
            new Zone { Id = "zone-2", Name = "South", Location = "South", Status = "Active" });
        db.AppUsers.AddRange(
            new AppUser { Id = "customer-1", Name = "One", Email = "one@mdms.local", Role = "end-user", ZoneId = "zone-1", Status = "Active" },
            new AppUser { Id = "customer-2", Name = "Two", Email = "two@mdms.local", Role = "end-user", ZoneId = "zone-2", Status = "Active" });
        db.Users.AddRange(
            new ApplicationUser { Id = "identity-customer-1", UserName = "one@mdms.local", Email = "one@mdms.local", DomainUserId = "customer-1", Role = "EndUser", ZoneId = "zone-1", Status = "Active" },
            new ApplicationUser { Id = "identity-admin-1", UserName = "admin@mdms.local", Email = "admin@mdms.local", DomainUserId = "admin-1", Role = "ZoneAdmin", ZoneId = "zone-1", Status = "Active" });
        db.Meters.AddRange(
            new Meter { Id = "MTR-1", OwnerId = "customer-1", OwnerName = "One", ZoneId = "zone-1", ZoneName = "North", Status = "Active" },
            new Meter { Id = "MTR-2", OwnerId = "customer-2", OwnerName = "Two", ZoneId = "zone-2", ZoneName = "South", Status = "Active" });
        db.Bills.Add(new Bill
        {
            Id = "BILL-2",
            UserId = "customer-2",
            MeterId = "MTR-2",
            Month = "2026-11",
            Amount = 123m,
            DueDate = new DateOnly(2026, 12, 15),
            Status = "Pending"
        });
        await db.SaveChangesAsync();
    }
}
