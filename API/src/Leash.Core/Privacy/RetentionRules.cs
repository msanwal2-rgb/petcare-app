namespace Leash.Core.Privacy;

/// <summary>
/// One rule the retention job applies (GDPR_PLAN.md Phase 5): what it does,
/// after how long, and the decision that set the period. The job reports a
/// count under <see cref="Name"/> for every rule on every run, so the admin
/// view can say what each one did — zero included.
/// </summary>
public sealed record RetentionRule(string Name, string What, string Period, Decision Decision);

/// <summary>
/// <b>The retention rules</b>, in the order the job runs them. The periods are
/// <c>Privacy:Retention:*</c> settings with these defaults; each is clamped so
/// a typo cannot empty a table.
/// </summary>
public static class RetentionRules
{
    public static readonly RetentionRule SecurityActivity = new("activity-security",
        "Sign-in, sign-out, password, email and account events in the activity log are deleted", "12 months", Decisions.B6);

    public static readonly RetentionRule ActivityIp = new("activity-ip",
        "IP addresses are cleared from the activity log", "90 days", Decisions.B6);

    public static readonly RetentionRule GeneralActivity = new("activity-general",
        "The rest of the activity log is deleted a month at a time", "24 months", Decisions.D7);

    public static readonly RetentionRule AuditLog = new("audit-log",
        "Staff actions in the audit log are deleted", "6 years", Decisions.B6);

    public static readonly RetentionRule StaffAccess = new("staff-access",
        "Records of staff opening personal data are deleted, as for the audit log", "6 years", Decisions.B6);

    public static readonly RetentionRule ErasureRecords = new("erasure-records",
        "Finished account-deletion jobs are deleted, as for the audit log", "6 years", Decisions.B6);

    public static readonly RetentionRule PrivacyRequests = new("privacy-requests",
        "Answered privacy requests are deleted", "3 years after the answer", Decisions.D15);

    public static readonly RetentionRule RefreshTokens = new("refresh-tokens",
        "App sign-in tokens are deleted", "7 days after they expire", Decisions.B6);

    public static readonly RetentionRule VerificationTokens = new("verification-tokens",
        "Email, reset and other link tokens are deleted", "when they expire", Decisions.B6);

    public static readonly RetentionRule Notifications = new("notifications",
        "Notifications are deleted, with any email still queued for them", "12 months", Decisions.D10);

    public static readonly RetentionRule AdoptionAnswers = new("adoption-answers",
        "An adoption application's household answers and messages are erased; the outcome stays",
        "6 months after the decision", Decisions.D6);

    public static readonly RetentionRule WebhookPayloads = new("webhook-payloads",
        "Payment provider events are deleted, payloads included", "30 days", Decisions.B6);

    public static readonly RetentionRule GuestAccounts = new("guest-accounts",
        "Guest accounts nobody claimed are deleted through the account-deletion job",
        "90 days after their last booking or visit", Decisions.D9);

    public static readonly RetentionRule InactiveWarned = new("inactive-warned",
        "Accounts unused for 3 years are told by email that they will be deleted", "3 years", Decisions.D8);

    public static readonly RetentionRule InactiveAccounts = new("inactive-accounts",
        "Warned accounts still unused are deleted through the account-deletion job",
        "30 days after the warning", Decisions.D8);

    public static readonly RetentionRule DeletionRegister = new("deletion-register",
        "Entries in the deleted-accounts register expire; those tied to kept finance records keep only the id",
        "35 days of backups + 30 days", Decisions.D14);

    public static readonly RetentionRule RetentionRuns = new("retention-runs",
        "This job's own run history is deleted", "12 months", Decisions.B6);

    public static readonly IReadOnlyList<RetentionRule> All =
    [
        SecurityActivity, ActivityIp, GeneralActivity, AuditLog, StaffAccess, ErasureRecords, PrivacyRequests,
        RefreshTokens, VerificationTokens, Notifications, AdoptionAnswers, WebhookPayloads,
        GuestAccounts, InactiveWarned, InactiveAccounts, DeletionRegister, RetentionRuns,
    ];

    /// <summary>The activity categories B6 calls security events: kept 12 months instead of 24.</summary>
    public static readonly string[] SecurityCategories = [Models.Enums.ActivityCategories.Auth];
}

/// <summary>
/// Data minimization (GDPR_PLAN.md D17): a person's coordinates are kept to
/// two decimal places — about 1 km — which is all distance search needs.
/// </summary>
public static class Coordinates
{
    public const int Decimals = 2;

    public static double Round(double value) => Math.Round(value, Decimals, MidpointRounding.AwayFromZero);

    public static double? Round(double? value) => value is { } v ? Round(v) : null;
}
