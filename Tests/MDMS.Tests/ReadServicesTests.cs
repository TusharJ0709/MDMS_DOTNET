using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Tests;

public sealed class ReadServicesTests
{
    private static ApplicationDbContext CreateSeededInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: dbName)
            .Options;

        var db = new ApplicationDbContext(options);

        db.Zones.AddRange(
            new Zone
            {
                Id = "zone-mangalore",
                Name = "Mangalore",
                Location = "Dakshina Kannada",
                Pincode = "575001",
                Description = "Coastal hub",
                AdminId = "usr-admin-1",
                AdminName = "Sahana Nayak",
                Status = "Active",
                MeterCount = 2
            },
            new Zone
            {
                Id = "zone-udupi",
                Name = "Udupi",
                Location = "Udupi",
                Pincode = "576101",
                Description = "North coastal zone",
                AdminId = "usr-admin-2",
                AdminName = "Pranav Shetty",
                Status = "Active",
                MeterCount = 1
            });

        db.Meters.AddRange(
            new Meter
            {
                Id = "MTR-101",
                OwnerId = "usr-1",
                OwnerName = "Ananya Rao",
                ZoneId = "zone-mangalore",
                ZoneName = "Mangalore",
                Status = "Active",
                LastReading = 420.5,
                LastReadingAt = DateTime.UtcNow,
                InstalledDate = new DateOnly(2025, 1, 20),
                TariffCategory = "Domestic LT-1",
                Address = "Hampankatta, Mangalore"
            },
            new Meter
            {
                Id = "MTR-202",
                OwnerId = "usr-2",
                OwnerName = "Karthik Hegde",
                ZoneId = "zone-udupi",
                ZoneName = "Udupi",
                Status = "Inactive",
                LastReading = 180.0,
                LastReadingAt = DateTime.UtcNow,
                InstalledDate = new DateOnly(2025, 2, 12),
                TariffCategory = "Domestic LT-1",
                Address = "Manipal Road, Udupi"
            });

        db.Bills.AddRange(
            new Bill
            {
                Id = "BILL-01",
                UserId = "usr-1",
                MeterId = "MTR-101",
                Month = "2026-10",
                Amount = 1450.00m,
                DueDate = new DateOnly(2026, 11, 15),
                Status = "Paid",
                PaidOn = new DateOnly(2026, 11, 10)
            },
            new Bill
            {
                Id = "BILL-02",
                UserId = "usr-1",
                MeterId = "MTR-101",
                Month = "2026-11",
                Amount = 1620.50m,
                DueDate = new DateOnly(2026, 12, 15),
                Status = "Pending"
            });

        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task ZoneReadService_ReturnsAllZonesOrderedByName()
    {
        await using var db = CreateSeededInMemoryDb(nameof(ZoneReadService_ReturnsAllZonesOrderedByName));
        var service = new ZoneReadService(db);

        var zones = await service.GetAllAsync();

        Assert.Equal(2, zones.Count);
        Assert.Equal("Mangalore", zones[0].Name);
        Assert.Equal("Udupi", zones[1].Name);
    }

    [Fact]
    public async Task MeterReadService_FiltersByZoneAndStatusCorrectly()
    {
        await using var db = CreateSeededInMemoryDb(nameof(MeterReadService_FiltersByZoneAndStatusCorrectly));
        var service = new MeterReadService(db);

        var activeMangaloreMeters = await service.GetMetersAsync(zoneId: "zone-mangalore", status: "Active");

        var meter = Assert.Single(activeMangaloreMeters);
        Assert.Equal("MTR-101", meter.Id);
        Assert.Equal("Ananya Rao", meter.OwnerName);
    }

    [Fact]
    public async Task BillReadService_ReturnsCustomerBillsLatestFirst()
    {
        await using var db = CreateSeededInMemoryDb(nameof(BillReadService_ReturnsCustomerBillsLatestFirst));
        var service = new BillReadService(db);

        var bills = await service.GetBillsAsync(userId: "usr-1");

        Assert.Equal(2, bills.Count);
        Assert.Equal("2026-11", bills[0].Month);
        Assert.Equal("Pending", bills[0].Status);
        Assert.Equal("2026-10", bills[1].Month);
    }

    [Fact]
    public async Task DashboardReadService_ComputesEnterpriseMetricsAccurately()
    {
        await using var db = CreateSeededInMemoryDb(nameof(DashboardReadService_ComputesEnterpriseMetricsAccurately));
        var service = new DashboardReadService(db);

        var dashboard = await service.GetEnterpriseDashboardAsync();

        Assert.Equal(2, dashboard.TotalZones);
        Assert.Equal(2, dashboard.TotalMeters);
        Assert.Equal(2, dashboard.AverageConsumptionPerZone.Count);
    }
}