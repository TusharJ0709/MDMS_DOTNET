// using MDMS.Infrastructure.Persistence;
// using Microsoft.EntityFrameworkCore;
// using Microsoft.Extensions.Configuration;
// using Microsoft.Extensions.DependencyInjection;

using Microsoft.AspNetCore.DataProtection;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MDMS.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using MDMS.Infrastructure.Services;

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
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 3,
                    maxRetryDelay: TimeSpan.FromSeconds(5),
                    errorCodesToAdd: null)));

services.AddScoped<IZoneReadService, ZoneReadService>();
services.AddScoped<ICustomerReadService, CustomerReadService>();
services.AddScoped<IMeterReadService, MeterReadService>();
services.AddScoped<IBillReadService, BillReadService>();
services.AddScoped<IBillingWorkflowService, BillingWorkflowService>();
services.AddScoped<IPaymentWorkflowService, PaymentWorkflowService>();
services.AddScoped<IMockPaymentGateway, MockPaymentGateway>();
services.AddScoped<IHighConsumptionAlertService, HighConsumptionAlertService>();
services.AddScoped<IBulkMeterCommandService, BulkMeterCommandService>();
services.AddScoped<IMeterCommandProcessor, MeterCommandProcessor>();
services.AddScoped<IMeterCommandPublisher, RabbitMqCommandPublisher>();
services.AddScoped<IOperationsReadService, OperationsReadService>();
services.AddScoped<IDashboardReadService, DashboardReadService>();
services.AddDataProtection();
services.AddHttpContextAccessor();
services.AddScoped<ICurrentUserContext, HttpCurrentUserContext>();
services.AddScoped<IAuditLogger, AuditLogger>();
services.AddScoped<IZoneCommandService, ZoneCommandService>();
services.AddScoped<IMeterCommandService, MeterCommandService>();
services.AddScoped<ICustomerCommandService, CustomerCommandService>();
services.AddScoped<IOperationsCommandService, OperationsCommandService>();
        services.AddScoped<ZoneScopeResolver>();
        services.AddScoped<IZoneScopeResolver>(sp => sp.GetRequiredService<ZoneScopeResolver>());
        services.AddScoped<IEmailService, SmtpEmailService>();
        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.Password.RequiredLength = 8;
            options.Password.RequireDigit = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireNonAlphanumeric = true;
            options.User.RequireUniqueEmail = true;
            options.Tokens.PasswordResetTokenProvider = TokenOptions.DefaultProvider;
        })
        .AddRoles<IdentityRole>()
        .AddEntityFrameworkStores<ApplicationDbContext>()
        .AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(options =>
            options.TokenLifespan = TimeSpan.FromMinutes(30));
        services.AddScoped<JwtTokenGenerator>();
        services.AddScoped<IAuthService, IdentityAuthService>();
        services.AddScoped<IEmailSenderService, SmtpEmailSenderService>();
        services.AddScoped<ICsvWorkflowService, CsvWorkflowService>();
        services.AddScoped<IReportService, ReportService>();
        return services;
    }
}
