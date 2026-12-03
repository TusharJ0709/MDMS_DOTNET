// using MDMS.Infrastructure.Persistence;
// using Microsoft.EntityFrameworkCore;
// using Microsoft.Extensions.Configuration;
// using Microsoft.Extensions.DependencyInjection;

using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
namespace MDMS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection is not configured.");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString));

services.AddScoped<IZoneReadService, ZoneReadService>();
services.AddScoped<ICustomerReadService, CustomerReadService>();
services.AddScoped<IMeterReadService, MeterReadService>();
services.AddScoped<IBillReadService, BillReadService>();
services.AddScoped<IOperationsReadService, OperationsReadService>();
services.AddScoped<IDashboardReadService, DashboardReadService>();
        return services;
    }
}