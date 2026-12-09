using System.Reflection;
using System.Security.Claims;
using MDMS.API.Controllers;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using MDMS.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MDMS.Tests;

public sealed class ApiAuthorizationContractTests
{
    private sealed class UserContext(string userId, string role, string? zoneId = null) : ICurrentUserContext
    {
        public bool IsAuthenticated => true;
        public string? IdentityUserId => $"identity-{userId}";
        public string? DomainUserId => userId;
        public string? Email => $"{userId}@mdms.local";
        public string? Role => role;
        public string? ZoneId => zoneId;
    }

    [Fact]
    public async Task EndUserBillDetails_RejectsAnotherCustomersBill()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(nameof(EndUserBillDetails_RejectsAnotherCustomersBill))
            .Options;
        await using var db = new ApplicationDbContext(options);
        db.Zones.Add(new Zone { Id = "zone-1", Name = "North", Location = "North", Status = "Active" });
        db.AppUsers.AddRange(
            new AppUser { Id = "customer-1", Name = "One", Email = "one@mdms.local", Role = "end-user", ZoneId = "zone-1", Status = "Active" },
            new AppUser { Id = "customer-2", Name = "Two", Email = "two@mdms.local", Role = "end-user", ZoneId = "zone-1", Status = "Active" });
        db.Meters.Add(new Meter { Id = "MTR-2", OwnerId = "customer-2", OwnerName = "Two", ZoneId = "zone-1", ZoneName = "North", Status = "Active" });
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

        var user = new UserContext("customer-1", "EndUser", "zone-1");
        var scope = new ZoneScopeResolver(db, user);
        var controller = new BillsController(
            new BillReadService(db),
            new MeterReadService(db),
            new PaymentWorkflowService(db, new MockPaymentGateway(new ConfigurationBuilder().Build())),
            new ReportService(db, user, scope, auditLogger: null!),
            user,
            scope);

        var result = await controller.GetById("BILL-2", CancellationToken.None);

        Assert.IsType<ForbidResult>(result.Result);
    }

    [Theory]
    [InlineData(typeof(BillsController))]
    [InlineData(typeof(MetersController))]
    [InlineData(typeof(CustomersController))]
    [InlineData(typeof(NotificationsController))]
    [InlineData(typeof(SettingsController))]
    public void UserDataControllers_RequireAuthenticatedUserPolicy(Type controllerType)
    {
        var authorization = controllerType.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorization);
        Assert.Equal("AuthenticatedUser", authorization!.Policy);
    }
}
