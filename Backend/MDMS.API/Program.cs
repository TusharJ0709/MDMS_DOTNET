using MDMS.Infrastructure;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();

    // Resolves C:\Users\TusharJain\Desktop\meter_dotnet\db.json
    var jsonPath = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "..", "db.json"));
    await DbSeeder.SeedAsync(db, jsonPath, app.Logger);
}

app.UseHttpsRedirection();
app.MapControllers();

app.Run();