using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Persistence;

namespace PlexInk.Core.Notifications;

public static class JobTypes
{
    public const string SendEmail = "send_email";
    public const string DeclineNotice = "decline_notice";
    public const string AppointmentReminder = "appointment_reminder";
}

public enum JobOutcome
{
    Succeeded,
    Retry,
    Failed,
}

public sealed record JobResult(JobOutcome Outcome, string? Error = null)
{
    public static readonly JobResult Success = new(JobOutcome.Succeeded);

    public static JobResult RetryLater(string error) => new(JobOutcome.Retry, error);

    public static JobResult Fail(string error) => new(JobOutcome.Failed, error);
}

public interface IJobHandler
{
    string JobType { get; }

    Task<JobResult> HandleAsync(BackgroundJob job, CancellationToken cancellationToken);
}

/// <summary>Durable Postgres-backed queue. Jobs are added to the change tracker and saved with the state change (outbox style).</summary>
public sealed class JobQueue(PlexInkDbContext db, JobSettings settings, TimeProvider clock)
{
    public static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    public BackgroundJob Enqueue(string jobType, Guid aggregateId, object? payload = null, DateTimeOffset? runAt = null, int? maxAttempts = null)
    {
        var now = clock.GetUtcNow();
        var job = new BackgroundJob
        {
            JobType = jobType,
            AggregateId = aggregateId,
            PayloadJson = payload is null ? null : JsonSerializer.Serialize(payload, PayloadJson),
            Status = JobStatus.Pending,
            MaxAttempts = maxAttempts ?? settings.MaxAttempts,
            NextAttemptAt = runAt ?? now,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.BackgroundJobs.Add(job);
        return job;
    }

    /// <summary>Queues a notification. Payloads carry IDs only; content (and any client link) is built at send time.</summary>
    public BackgroundJob Email(string kind, Guid aggregateId, Guid? secondaryId = null, DateTimeOffset? runAt = null) =>
        Enqueue(JobTypes.SendEmail, aggregateId, new EmailJob(kind, aggregateId, secondaryId), runAt, maxAttempts: 6);

    public static T? Payload<T>(BackgroundJob job) => job.PayloadJson is null ? default : JsonSerializer.Deserialize<T>(job.PayloadJson, PayloadJson);

    /// <summary>Exponential backoff with jitter: ~10s, 40s, 160s… capped at 10 minutes.</summary>
    public static TimeSpan Backoff(int attempt)
    {
        var baseSeconds = Math.Min(600, 10 * Math.Pow(4, Math.Max(0, attempt - 1)));
        return TimeSpan.FromSeconds(baseSeconds + (Random.Shared.NextDouble() * 0.25 * baseSeconds));
    }
}

public sealed record EmailJob(string Kind, Guid Id, Guid? SecondaryId);

/// <summary>Claims and runs one job at a time using a lease (crash-safe: expired leases are reclaimed).</summary>
public sealed class JobRunner(PlexInkDbContext db, IEnumerable<IJobHandler> handlers, JobSettings settings, TimeProvider clock, ILogger<JobRunner> logger)
{
    private readonly Dictionary<string, IJobHandler> _handlers = handlers.ToDictionary(h => h.JobType, StringComparer.Ordinal);

    public async Task<bool> RunNextAsync(string workerId, CancellationToken cancellationToken)
    {
        var job = await JobClaims.ClaimNextAsync(db, workerId, TimeSpan.FromSeconds(settings.LeaseSeconds), clock.GetUtcNow(), cancellationToken);
        if (job is null)
        {
            return false;
        }

        JobResult result;
        if (!_handlers.TryGetValue(job.JobType, out var handler))
        {
            result = JobResult.Fail($"No handler for job type '{job.JobType}'.");
        }
        else if (job.AttemptCount > job.MaxAttempts)
        {
            result = JobResult.Fail("Attempts exhausted (lease expired)");
        }
        else
        {
            try
            {
                result = await handler.HandleAsync(job, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Job {JobId} ({JobType}) threw", job.Id, job.JobType);
                db.ChangeTracker.Clear();
                result = JobResult.RetryLater("Unhandled " + ex.GetType().Name);
            }
        }

        if (result.Outcome == JobOutcome.Retry && job.AttemptCount >= job.MaxAttempts)
        {
            result = JobResult.Fail(result.Error ?? "Attempts exhausted");
        }

        var now = clock.GetUtcNow();
        var error = result.Error is { Length: > 1000 } e ? e[..1000] : result.Error;
        var status = result.Outcome switch
        {
            JobOutcome.Succeeded => JobStatus.Succeeded,
            JobOutcome.Retry => JobStatus.Pending,
            _ => JobStatus.Failed,
        };
        var next = result.Outcome == JobOutcome.Retry ? now + JobQueue.Backoff(job.AttemptCount) : job.NextAttemptAt;
        DateTimeOffset? completed = result.Outcome == JobOutcome.Retry ? null : now;
        var updated = await db.BackgroundJobs.Where(j => j.Id == job.Id && j.LeaseOwner == workerId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(j => j.Status, status)
                    .SetProperty(j => j.NextAttemptAt, next)
                    .SetProperty(j => j.CompletedAt, completed)
                    .SetProperty(j => j.UpdatedAt, now)
                    .SetProperty(j => j.LeaseOwner, (string?)null)
                    .SetProperty(j => j.LeaseExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(j => j.LastError, error),
                CancellationToken.None);
        if (updated == 0)
        {
            logger.LogWarning("Lost the lease on job {JobId} before recording the outcome", job.Id);
        }
        else
        {
            logger.LogInformation("Job {JobId} {JobType} attempt {Attempt}: {Outcome}", job.Id, job.JobType, job.AttemptCount, result.Outcome);
        }

        return true;
    }
}
