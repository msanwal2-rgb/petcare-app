namespace Leash.Core.Models.Enums;

/// <summary>Where an <c>erasure_jobs</c> row is in its life (GDPR_PLAN.md Phase 3).</summary>
public static class ErasureJobStatuses
{
    /// <summary>Accepted; waiting for its <c>dueAt</c> (now, or the end of the 7-day window).</summary>
    public const string Scheduled = "scheduled";

    /// <summary>A worker has started on it. A crashed worker's job is picked up again when its lease runs out.</summary>
    public const string Running = "running";

    /// <summary>
    /// Everything in Leash is done and verified; something outside (the payment
    /// provider, the confirmation email) has still to succeed. Never reported as done.
    /// </summary>
    public const string PendingExternal = "pending_external";

    /// <summary>Every step, the external ones and the verification succeeded.</summary>
    public const string Completed = "completed";

    /// <summary>The person changed their mind inside the window, or staff cancelled it.</summary>
    public const string Cancelled = "cancelled";

    /// <summary>
    /// Verification found data that should be gone, or a step kept failing. The
    /// account stays restricted; staff see it in the console and the Errors tab.
    /// </summary>
    public const string Failed = "failed";

    /// <summary>A job still owed work: the worker claims these, and a person has at most one.</summary>
    public static readonly string[] Open = [Scheduled, Running, PendingExternal];

    public static bool IsOpen(string status) => Open.Contains(status);
}

/// <summary>Who asked for an erasure.</summary>
public static class ErasureSources
{
    /// <summary>The person, from "Your data".</summary>
    public const string Self = "self";

    /// <summary>An admin, from the console — no window, optionally overriding the blockers with a reason.</summary>
    public const string Admin = "admin";

    /// <summary>
    /// The retention job (Phase 5): a guest account nobody claimed (D9), or an
    /// account unused for 3 years and warned 30 days before (D8). Never over a blocker.
    /// </summary>
    public const string Retention = "retention";

    /// <summary>
    /// The restore gate (Phase 5): an account on the deleted-accounts register
    /// that a restored backup brought back. Replayed whatever it has under way:
    /// the person already asked, or the rules already decided.
    /// </summary>
    public const string Restore = "restore";
}

/// <summary>When the person wants it done (D1).</summary>
public static class ErasureWhen
{
    public const string Now = "now";
    public const string InSevenDays = "in_7_days";

    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    public static bool IsValid(string? value) => value is Now or InSevenDays;
}

/// <summary>Where one <c>erasure_steps</c> row is.</summary>
public static class ErasureStepStatuses
{
    public const string Pending = "pending";
    public const string Done = "done";
}
