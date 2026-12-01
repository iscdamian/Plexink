using PlexInk.Core.Common;
using PlexInk.Core.Notifications;
using PlexInk.Core.Scheduling;

namespace PlexInk.Worker;

/// <summary>Drains the durable job queue (emails, delayed decline notices, reminders).</summary>
public sealed class JobWorker(IServiceScopeFactory scopes, JobSettings settings, ILogger<JobWorker> logger) : BackgroundService
{
    private readonly string _workerId = $"{(Environment.MachineName.Length > 20 ? Environment.MachineName[..20] : Environment.MachineName)}:{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Job worker {WorkerId} started", _workerId);
        while (!stoppingToken.IsCancellationRequested)
        {
            var ranOne = false;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                ranOne = await scope.ServiceProvider.GetRequiredService<JobRunner>().RunNextAsync(_workerId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Job loop failed");
            }

            if (!ranOne)
            {
                await Delay(TimeSpan.FromSeconds(settings.PollSeconds), stoppingToken);
            }
        }
    }

    private static async Task Delay(TimeSpan delay, CancellationToken token)
    {
        try
        {
            await Task.Delay(delay, token);
        }
        catch (OperationCanceledException)
        {
        }
    }
}

/// <summary>Expires approval holds (frees slots) and refreshes iCal feeds.</summary>
public sealed class MaintenanceWorker(IServiceScopeFactory scopes, ILogger<MaintenanceWorker> logger) : BackgroundService
{
    private static readonly TimeSpan HoldSweep = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan FeedSweep = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextFeeds = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using (var scope = scopes.CreateAsyncScope())
                {
                    var expired = await scope.ServiceProvider.GetRequiredService<BookingService>().ExpireHoldsAsync(null, stoppingToken);
                    if (expired > 0)
                    {
                        logger.LogInformation("Expired {Count} approval hold(s)", expired);
                    }
                }

                if (DateTimeOffset.UtcNow >= nextFeeds)
                {
                    nextFeeds = DateTimeOffset.UtcNow + FeedSweep;
                    await using var scope = scopes.CreateAsyncScope();
                    var refreshed = await scope.ServiceProvider.GetRequiredService<IcalService>().RefreshDueAsync(stoppingToken);
                    if (refreshed > 0)
                    {
                        logger.LogInformation("Refreshed {Count} calendar feed(s)", refreshed);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Maintenance sweep failed");
            }

            try
            {
                await Task.Delay(HoldSweep, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
