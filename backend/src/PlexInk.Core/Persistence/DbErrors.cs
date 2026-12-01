using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace PlexInk.Core.Persistence;

public static class DbErrors
{
    public static bool IsUniqueViolation(Exception ex, string? constraintContains = null) =>
        Find(ex) is { SqlState: PostgresErrorCodes.UniqueViolation } p && (constraintContains is null || (p.ConstraintName?.Contains(constraintContains, StringComparison.Ordinal) ?? false));

    /// <summary>The double-booking exclusion constraint fired (23P01).</summary>
    public static bool IsOverlap(Exception ex) => Find(ex) is { SqlState: PostgresErrorCodes.ExclusionViolation };

    public static bool IsConcurrency(Exception ex) => ex is DbUpdateConcurrencyException;

    private static PostgresException? Find(Exception? ex)
    {
        while (ex is not null)
        {
            if (ex is PostgresException p)
            {
                return p;
            }

            ex = ex.InnerException;
        }

        return null;
    }
}

public static class JobClaims
{
    public static async Task<Domain.BackgroundJob?> ClaimNextAsync(PlexInkDbContext db, string leaseOwner, TimeSpan lease, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var leaseUntil = now + lease;
        var rows = await db.BackgroundJobs
            .FromSqlInterpolated($"""
                UPDATE background_jobs
                SET status = 'Running',
                    attempt_count = attempt_count + 1,
                    lease_owner = {leaseOwner},
                    lease_expires_at = {leaseUntil},
                    updated_at = {now}
                WHERE id = (
                    SELECT id FROM background_jobs
                    WHERE (status = 'Pending' AND next_attempt_at <= {now})
                       OR (status = 'Running' AND lease_expires_at < {now})
                    ORDER BY next_attempt_at
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED)
                RETURNING *
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return rows.SingleOrDefault();
    }
}
