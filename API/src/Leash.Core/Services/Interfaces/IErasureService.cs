using Leash.Core.Models.Dtos;
using Leash.Core.Persistence;

namespace Leash.Core.Services.Interfaces;

public enum ErasureFailure
{
    /// <summary>No such account. 404.</summary>
    NotFound,

    /// <summary>The password is wrong (or missing on an account that has one). 403.</summary>
    WrongPassword,

    /// <summary>An account with no password whose last sign-in is too old to count as re-authentication. 403.</summary>
    SignInAgain,

    /// <summary>D2: something is in the way. 409 with the list.</summary>
    Blocked,

    /// <summary>Already deleted, or a deletion is already under way. 409.</summary>
    AlreadyRequested,

    /// <summary>The last active admin, who must hand over first. 409.</summary>
    LastAdmin,
}

public sealed record ErasureRefusal(ErasureFailure Kind, string Message, IReadOnlyList<ErasureBlockerDto>? Blockers = null);

public enum CancelErasureOutcome
{
    Cancelled,

    /// <summary>Unknown, used or expired link — or nothing to cancel.</summary>
    InvalidLink,

    /// <summary>The work has started; what is gone cannot be put back.</summary>
    TooLate,
}

/// <summary>
/// Erasure requests (GDPR_PLAN.md Phase 3): the person's own, an admin's, and
/// cancelling one inside its window. The work itself is <see cref="IErasureRunner"/>.
///
/// <para>A request <b>restricts the account at once</b> — status
/// <c>restricted_for_erasure</c>, every session ended, hidden from everyone —
/// and writes the durable job, in one transaction. "Now" then runs the job
/// before answering; the 7-day window leaves it to the worker.</para>
/// </summary>
public interface IErasureService
{
    /// <summary>What "Your data" shows before asking: the D2 blockers, and how the person will confirm.</summary>
    Task<ErasureOverviewDto?> OverviewAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// The person's request. Re-authenticates (the password, or a sign-in in
    /// the last 10 minutes for an account without one), refuses on D2
    /// blockers, then restricts and schedules. Returns the cancel link when a
    /// window was chosen — emailed, and returned for the development mode.
    /// </summary>
    Task<(ErasureJobDto? Job, string? CancelLink, ErasureRefusal? Refusal)> RequestAsync(
        string userId, ErasureRequest request, CancellationToken ct = default);

    /// <summary>The emailed link: cancels a job that has not started, and gives the account back.</summary>
    Task<CancelErasureOutcome> CancelByTokenAsync(string rawToken, CancellationToken ct = default);

    /// <summary>An admin's deletion: no window, blockers overridable with a reason. Runs before answering.</summary>
    Task<(ErasureJobDto? Job, ErasureRefusal? Refusal)> EraseAsStaffAsync(
        StaffActor actor, string userId, string? reason, CancellationToken ct = default);

    /// <summary>The newest job for an account, for the console. Support role.</summary>
    Task<(ErasureJobDto? Job, AdminRefusal? Refusal)> GetForStaffAsync(
        string callerId, string userId, CancellationToken ct = default);

    /// <summary>Cancel a job that has not started. Admin role; audited.</summary>
    Task<(ErasureJobDto? Job, AdminRefusal? Refusal)> CancelAsStaffAsync(
        StaffActor actor, string userId, CancellationToken ct = default);

    /// <summary>
    /// An erasure nobody asked for today (Phase 5): the retention rules'
    /// (<see cref="Models.Enums.ErasureSources.Retention"/>) or the restore
    /// gate's (<see cref="Models.Enums.ErasureSources.Restore"/>). Restricts
    /// and schedules it due now, in one transaction, for the worker — or the
    /// caller — to run.
    ///
    /// <para>Retention never erases over a D2 blocker, and asks
    /// <paramref name="stillDue"/> again under the account's row lock, so a
    /// sign-in between choosing the account and getting here wins. Restore
    /// replays whatever is under way, bringing an open job forward.</para>
    /// </summary>
    Task<SystemErasure> EraseBySystemAsync(
        string userId, string source, Func<ITransactionScope, Task<bool>>? stillDue = null, CancellationToken ct = default);
}

/// <summary>The job scheduled, or why the account was left alone (never personal data).</summary>
public sealed record SystemErasure(string? JobId, string? Skipped);

/// <summary>
/// Works erasure jobs through <see cref="Privacy.ErasurePlan"/>, step by step,
/// in bounded batches, resuming wherever the last attempt stopped.
/// </summary>
public interface IErasureRunner
{
    /// <summary>Claim and work the jobs that are due. Returns how many were claimed. The worker's entry point.</summary>
    Task<int> RunDueAsync(DateTimeOffset now, int limit = 5, CancellationToken ct = default);

    /// <summary>
    /// Work one job now, if it is due and no worker holds it, and return it as
    /// it stands — completed, pending_external, or still running if another
    /// worker has it.
    /// </summary>
    Task<ErasureJobDto?> RunNowAsync(string jobId, CancellationToken ct = default);
}
