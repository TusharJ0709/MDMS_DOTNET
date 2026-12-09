using System.Security.Claims;
using System.Text;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
// Interactive local runs do not have Windows Event Log write privileges. Keep startup
// diagnostics on the console so logger failures cannot abort database initialization.
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddInfrastructure(builder.Configuration);

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key must be configured in user-secrets or environment variables.");

if (jwtKey.Length < 32)
    throw new InvalidOperationException("Jwt:Key must be at least 32 characters (256 bits) long.");

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5095", "https://localhost:7292"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "MDMS.API",
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "MDMS.Web",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var identityId = context.Principal?.FindFirstValue("identity_id")
                    ?? context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);

                if (string.IsNullOrWhiteSpace(identityId))
                {
                    context.Fail("Invalid token claims.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
                var user = await db.Users.AsNoTracking()
                    .Where(u => u.Id == identityId)
                    .Select(u => new { u.Status, u.LockoutEnd, u.Role, u.ZoneId })
                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                var tokenRole = context.Principal?.FindFirstValue(ClaimTypes.Role);
                var tokenZoneId = context.Principal?.FindFirstValue("zone_id");

                if (user is null
                    || !string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase)
                    || (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow))
                {
                    context.Fail("Account is deactivated or locked.");
                    return;
                }

                // Role and zone changes take effect immediately. Old JWT claims must not
                // keep granting the privileges or data scope that the account no longer has.
                if (!string.Equals(tokenRole, user.Role, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(tokenZoneId, user.ZoneId, StringComparison.OrdinalIgnoreCase))
                    context.Fail("Account permissions changed. Sign in again to continue.");
            }
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("EnterpriseOnly", p => p.RequireRole("EnterpriseAdmin"))
    .AddPolicy("ZoneOrEnterprise", p => p.RequireRole("ZoneAdmin", "EnterpriseAdmin"))
    .AddPolicy("AuthenticatedUser", p => p.RequireAuthenticatedUser());

var app = builder.Build();

app.UseExceptionHandler();

var dbInitialized = false;
var dbInitLock = new SemaphoreSlim(1, 1);

async Task TryInitializeDatabaseAsync(CancellationToken ct = default)
{
    if (dbInitialized) return;
    await dbInitLock.WaitAsync(ct);
    try
    {
        if (dbInitialized) return;
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync(ct);

        var jsonPath = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "..", "db.json"));
        await DbSeeder.SeedAsync(db, jsonPath, app.Logger);

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await IdentityDataSeeder.SeedAsync(db, userManager, roleManager);
        dbInitialized = true;
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex,
            "Database initialization failed (host unreachable or offline). Verify network/DNS or ConnectionStrings:DefaultConnection. MDMS.API will retry on the next request.");
    }
    finally
    {
        dbInitLock.Release();
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    await TryInitializeDatabaseAsync();

    app.Use(async (context, next) =>
    {
        if (!dbInitialized)
            await TryInitializeDatabaseAsync(context.RequestAborted);
        await next();
    });
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseCors("FrontendPolicy");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();

public partial class Program { }
