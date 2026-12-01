using PlexInk.Core;
using PlexInk.Core.Artists;
using PlexInk.Core.Common;
using Serilog;

namespace PlexInk.Api.Cli;

/// <summary>Operational commands run with the API image, e.g. <c>docker compose run --rm api migrate</c>.</summary>
public static class CliCommands
{
    public static bool IsCommand(string[] args) =>
        args.Length > 0 && args[0] is "migrate" or "entitle-css" or "help" or "--help";

    public static async Task<int> RunAsync(string[] args)
    {
        if (args[0] is "help" or "--help")
        {
            PrintUsage();
            return 0;
        }

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                ?? Environments.Production,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(c => c.MinimumLevel.Warning().WriteTo.Console());
        var settings = SettingsLoader.Load(builder.Configuration, builder.Environment.EnvironmentName);
        builder.Services.AddPlexInkCore(settings);
        using var host = builder.Build();

        switch (args[0])
        {
            case "migrate":
                await DependencyInjection.MigrateDatabaseAsync(host.Services);
                Console.WriteLine("Migrations applied.");
                return 0;

            case "entitle-css" when args.Length == 3 && args[2] is "on" or "off":
            {
                await using var scope = host.Services.CreateAsyncScope();
                var artists = scope.ServiceProvider.GetRequiredService<ArtistService>();
                if (!await artists.SetCssEntitlementAsync(args[1], args[2] == "on", CancellationToken.None))
                {
                    Console.Error.WriteLine($"No artist with slug '{args[1]}'.");
                    return 1;
                }

                Console.WriteLine($"Custom CSS for '{args[1]}' is now {args[2]}.");
                return 0;
            }

            default:
                PrintUsage();
                return 2;
        }
    }

    private static void PrintUsage() => Console.WriteLine("""
        PlexInk operational commands:
          migrate                       Apply database migrations
          entitle-css <slug> on|off     Grant or revoke the custom CSS add-on
        """);
}
