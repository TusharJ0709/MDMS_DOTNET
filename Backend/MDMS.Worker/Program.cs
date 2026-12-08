using MDMS.Infrastructure;
using MDMS.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<RabbitMqWorkerService>();

var host = builder.Build();
await host.RunAsync();
