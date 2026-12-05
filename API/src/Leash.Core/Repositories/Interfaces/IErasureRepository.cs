using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Persistence;

namespace Leash.Core.Repositories.Interfaces;

/// <summary>
/// Erasure jobs, their steps, and the SQL of every Database step of
/// <see cref="Privacy.ErasurePlan"/> (GDPR_PLAN.md Phase 3).
/// </summary>
public interface IErasureRepository
{
    /// <summary>The account, locked for the rest of <paramref name="scope"/>; null if there is none.</summary>
    Task<ErasureSubjectEntity?> LockSubjectAsync(string userId, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>What stops the account being erased yet (D2). Empty when nothing does.</summary>
    Task<IReadOnlyList<ErasureBlockerDto>> FindBlockersAsync(
        string userId, ITransactionScope? scope = null, CancellationToken ct = default);

    /// <summary>Restrict at once: the new status, and every session ends.</summary>
    Task RestrictAsync(string userId, DateTimeOffset at, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>The job and one pending row per step, in plan order.</summary>
    Task CreateJobAsync(ErasureJobEntity job, IReadOnlyList<string> steps, ITransactionScope scope, CancellationToken ct = default);

    Task<ErasureJobEntity?> GetOpenJobAsync(string userId, ITransactionScope? scope = null, bool forUpdate = false, CancellationToken ct = default);

    /// <summary>The newest job for the account, whatever its status.</summary>
    Task<ErasureJobEntity?> GetLatestJobAsync(string userId, CancellationToken ct = default);

    Task<ErasureJobEntity?> GetJobAsync(string jobId, CancellationToken ct = default);

    Task<IReadOnlyList<ErasureStepEntity>> ListStepsAsync(string jobId, CancellationToken ct = default);

    /// <summary>An admin deleting now an account whose owner chose the 7-day window: the same job, due at once.</summary>
    Task BringForwardAsync(string jobId, DateTimeOffset now, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>
    /// Cancel a scheduled job and give the account back the status it had.
    /// False when the job is no longer scheduled (it has started).
    /// </summary>
    Task<bool> CancelAsync(ErasureJobEntity job, DateTimeOffset at, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>
    /// Take due jobs under a lease, with <c>FOR UPDATE SKIP LOCKED</c>: a job
    /// another worker holds is skipped, and one whose worker died is taken once
    /// its lease is older than <paramref name="leaseExpiredBefore"/>.
    /// <paramref name="jobId"/> restricts the claim to one job (a request that
    /// runs its own job straight away).
    /// </summary>
    Task<IReadOnlyList<ErasureJobEntity>> ClaimAsync(
        DateTimeOffset now, DateTimeOffset leaseExpiredBefore, int limit, string? jobId = null, CancellationToken ct = default);

    /// <summary>
    /// One batch of a Database step, in its own transaction with the step's
    /// progress and the lease's renewal. Returns the rows changed (0 when the
    /// step has nothing left) and throws <see cref="ErasureLeaseLostException"/>
    /// if another worker now holds the job.
    /// </summary>
    Task<int> RunBatchAsync(ErasureJobEntity job, string step, DateTimeOffset lease, DateTimeOffset now, int limit, CancellationToken ct = default);

    /// <summary>How many rows a Database step would still change. Verification wants 0 from every step.</summary>
    Task<int> CountRemainingAsync(ErasureJobEntity job, string step, CancellationToken ct = default);

    /// <summary>Places outside the steps' own predicates where the address must not survive.</summary>
    Task<IReadOnlyList<string>> FindEmailAsync(string userId, string email, CancellationToken ct = default);

    Task MarkStepDoneAsync(string jobId, string step, DateTimeOffset at, CancellationToken ct = default);

    /// <summary>One failed attempt at a step. <paramref name="error"/> names what failed, never the data.</summary>
    Task RecordStepFailureAsync(string jobId, string step, string error, CancellationToken ct = default);

    /// <summary>Move the job on and release its lease.</summary>
    Task FinishAttemptAsync(
        string jobId, string status, DateTimeOffset nextAttemptAt, string? error, DateTimeOffset? completedAt,
        ITransactionScope? scope = null, CancellationToken ct = default);

    Task<string?> GetProviderCustomerAsync(string userId, CancellationToken ct = default);

    Task ClearProviderCustomerAsync(string userId, CancellationToken ct = default);

    Task ClearNotifyEmailAsync(string jobId, CancellationToken ct = default);

    /// <summary>Orders, payments or a membership Leash keeps after the erasure (D3): the register entry is then held.</summary>
    Task<bool> HasFinanceRecordsAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// The restore gate's question: of these ids, which are accounts that are
    /// not deleted and have no erasure under way? Those came back with a restore.
    /// </summary>
    Task<IReadOnlyList<string>> FindReturnedAsync(IReadOnlyList<string> userIds, CancellationToken ct = default);
}

/// <summary>Another worker took the job (this one's lease ran out). The runner stops; the holder carries on.</summary>
public sealed class ErasureLeaseLostException(string jobId)
    : Exception($"Erasure job {jobId} is held by another worker");
