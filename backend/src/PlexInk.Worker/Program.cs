using PlexInk.Core;
using PlexInk.Core.Common;
using PlexInk.Worker;
using Serilog;
using Serilog.Formatting.Compact;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    EnvironmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? Environments.Production,
});

PlexInkSettings settings;
try
{
    settings = SettingsLoader.Load(builder.Configuration, builder.Environment.EnvironmentName);
}
catch (ConfigurationValidationException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

builder.Services.AddSerilog((_, config) =>
{
    config.ReadFrom.Configuration(builder.Configuration).Enrich.FromLogContext().Enrich.WithProperty("Service", "worker");
    if (builder.Environment.IsDevelopment())
    {
        config.WriteTo.Console();
    }
    else
    {
        config.WriteTo.Console(new RenderedCompactJsonFormatter());
    }
});
builder.Services.AddPlexInkCore(settings);
builder.Services.AddHostedService<JobWorker>();
builder.Services.AddHostedService<MaintenanceWorker>();

var host = builder.Build();
await host.RunAsync();
return 0;
