using Leash.Core.Models.Dtos;
using Leash.Core.Persistence;

namespace Leash.Core.Repositories.Interfaces;

/// <summary>The row-by-row retention rules. An enum so no table name reaches SQL from a string.</summary>
public enum RetainedRows
{
    /// <summary><c>activity_events</c> in the security categories, by <c>"occurredAt"</c>: deleted.</summary>
    SecurityActivity,

    /// <summary><c>activity_events.ip</c>, by <c>"occurredAt"</c>: cleared.</summary>
    ActivityIp,

    /// <summary>Any <c>activity_events</c> row, by <c>"occurredAt"</c>: what a whole-month drop leaves (the default partition, the edge month).</summary>
    Activity,

    /// <summary><c>admin_audit_log</c>, by <c>"createdAt"</c>.</summary>
    AuditLog,

    /// <summary><c>staff_access_log</c>, by <c>"createdAt"</c>. The table refuses to lose a row younger than 6 years (014_staff_access.sql).</summary>
    StaffAccess,

    /// <summary>Finished <c>erasure_jobs</c> (completed or cancelled), with their steps.</summary>
    ErasureRecords,

    /// <summary>Answered, refused or withdrawn <c>privacy_requests</c>, by when they were answered.</summary>
    PrivacyRequests,

    /// <summary><c>refresh_tokens</c>, by <c>"expiresAt"</c>.</summary>
    RefreshTokens,

    /// <summary><c>verification_tokens</c>, by <c>"expiresAt"</c>.</summary>
    VerificationTokens,

    /// <summary><c>notifications</c>, by <c>"createdAt"</c>; the outbox rows go with them.</summary>
    Notifications,

    /// <summary>Decided <c>adoption_applications</c>: the answers blanked, by <c>"updatedAt"</c>.</summary>
    AdoptionAnswers,

    /// <summary><c>webhook_events</c>, by <c>"receivedAt"</c>.</summary>
    WebhookPayloads,

    /// <summary><c>retention_runs</c>, by <c>"startedAt"</c>.</summary>
    RetentionRuns,
}

/// <summary>An account the inactivity rule (D8) is about to warn: enough to write to them, nothing more.</summary>
public sealed record InactiveAccount(string Id, string Email, string Name);

/// <summary>
/// The SQL behind <c>PrivacyRetention</c> (GDPR_PLAN.md Phase 5). Every write
/// is one bounded batch in its own short transaction; the caller loops until
/// a batch comes back short.
/// </summary>
public interface IRetentionRepository
{
    /// <summary>The retention lock — a PostgreSQL advisory lock on a dedicated connection — or null when another instance holds it.</summary>
    Task<IAsyncDisposable?> TryLockAsync(CancellationToken ct = default);

    /// <summary>Deletes (or blanks) at most <paramref name="limit"/> rows older than <paramref name="cutoff"/>.</summary>
    Task<int> TrimBatchAsync(RetainedRows rows, DateTimeOffset cutoff, int limit, CancellationToken ct = default);

    /// <summary>Rows in one managed activity partition, counted before it is dropped.</summary>
    Task<int> CountPartitionAsync(string partition, CancellationToken ct = default);

    /// <summary>Unclaimed guest accounts (D9) with nothing after <paramref name="cutoff"/>, in id order after <paramref name="after"/>.</summary>
    Task<IReadOnlyList<string>> FindExpiredGuestsAsync(DateTimeOffset cutoff, string? after, int limit, CancellationToken ct = default);

    /// <summary>The same question for one account, under the caller's row lock.</summary>
    Task<bool> IsExpiredGuestAsync(string userId, DateTimeOffset cutoff, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>Accounts not seen since <paramref name="cutoff"/> and not warned since they were last seen (D8).</summary>
    Task<IReadOnlyList<InactiveAccount>> FindInactiveToWarnAsync(DateTimeOffset cutoff, string? after, int limit, CancellationToken ct = default);

    Task MarkWarnedAsync(string userId, DateTimeOffset at, CancellationToken ct = default);

    /// <summary>Accounts warned before <paramref name="warnedBefore"/> and not seen since the warning.</summary>
    Task<IReadOnlyList<string>> FindWarnedInactiveAsync(DateTimeOffset warnedBefore, string? after, int limit, CancellationToken ct = default);

    /// <summary>The same question for one account, under the caller's row lock.</summary>
    Task<bool> IsWarnedInactiveAsync(string userId, DateTimeOffset warnedBefore, ITransactionScope scope, CancellationToken ct = default);

    Task<string> StartRunAsync(DateTimeOffset at, CancellationToken ct = default);

    Task FinishRunAsync(
        string runId, string status, DateTimeOffset at, IReadOnlyDictionary<string, int> counts, string? error,
        CancellationToken ct = default);

    Task<IReadOnlyList<RetentionRunDto>> ListRunsAsync(int limit, CancellationToken ct = default);
}
