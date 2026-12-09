using MDMS.Infrastructure;
using MDMS.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<MeterCommandWorker>();

await builder.Build().RunAsync();
