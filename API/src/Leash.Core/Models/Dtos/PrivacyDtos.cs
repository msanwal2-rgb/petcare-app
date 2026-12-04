namespace Leash.Core.Models.Dtos;

/// <summary>A privacy request as the person who made it sees it.</summary>
public sealed record PrivacyRequestDto(
    string Id,
    string Type,
    string Channel,
    string Details,
    DateTimeOffset ReceivedAt,
    DateTimeOffset DueAt,
    DateTimeOffset? ExtendedAt,
    string ExtensionReason,
    string Status,
    DateTimeOffset? RespondedAt,
    string Outcome,
    DateTimeOffset? AvailableUntil,
    DateTimeOffset? DownloadedAt,
    /// <summary>A download is ready now (access or portability, answered, inside its window).</summary>
    bool Downloadable);

/// <summary>GET /me/privacy: the "Your data" page.</summary>
public sealed record PrivacyOverviewDto(
    string Email,
    string? PendingEmail,
    DateTimeOffset? RestrictedAt,
    IReadOnlyList<string> ObjectedTo,
    /// <summary>How the person proves it is them before a download or an email change: <c>password</c>, or <c>recent_sign_in</c> for an account without one.</summary>
    string Confirm,
    bool RecentSignIn,
    IReadOnlyList<PrivacyRequestDto> Requests);

/// <summary>POST /me/privacy-requests. A password (or a recent sign-in) is needed for access and portability, which answer at once.</summary>
public sealed record CreatePrivacyRequest(string Type, string? Details = null, string? Password = null);

/// <summary>POST /me/email: a new address, confirmed by a link sent to it.</summary>
public sealed record ChangeEmailRequest(string NewEmail, string? Password = null);

public sealed record ConfirmEmailRequest(string Token);

/// <summary>What starting an email change answers: where the link went, and, in development, the link.</summary>
public sealed record EmailChangeStartedDto(string PendingEmail, string? DevLink);

/// <summary>A request in the staff register.</summary>
public sealed record AdminPrivacyRequestDto(
    string Id,
    string? UserId,
    string? UserName,
    string? UserEmail,
    string ContactEmail,
    string Type,
    string Channel,
    string Details,
    DateTimeOffset ReceivedAt,
    string IdentityStatus,
    DateTimeOffset DueAt,
    DateTimeOffset? ExtendedAt,
    string ExtensionReason,
    string? AssignedTo,
    string? AssignedName,
    string Status,
    DateTimeOffset? RespondedAt,
    string Outcome,
    DateTimeOffset? AvailableUntil,
    DateTimeOffset? DownloadedAt,
    string CreatedBy,
    /// <summary>Open, and past its due date.</summary>
    bool Overdue,
    /// <summary>The account's state, for the actions that change it.</summary>
    DateTimeOffset? RestrictedAt,
    IReadOnlyList<string> ObjectedTo);

public sealed record AdminPrivacyPage(IReadOnlyList<AdminPrivacyRequestDto> Items, int Total, int OpenCount, int OverdueCount);

/// <summary>The register's filters. Open requests come first, the most overdue at the top.</summary>
public sealed record AdminPrivacyQuery(string? Status = null, string? Type = null, string? UserId = null, int Page = 1, int Limit = 50);

/// <summary>POST /admin/privacy-requests: one that came by email, phone, post or in person.</summary>
public sealed record AdminCreatePrivacyRequest(
    string Type,
    string Channel,
    string? UserId = null,
    string? ContactEmail = null,
    string? Details = null,
    DateTimeOffset? ReceivedAt = null);

/// <summary>
/// PATCH /admin/privacy-requests/{id}. Actions: <c>verify_identity</c>,
/// <c>identity_failed</c>, <c>assign</c>, <c>extend</c> (reason),
/// <c>complete</c> (outcome; for access and portability this prepares the
/// download; for erasure it deletes the account; for restriction it applies
/// it; for an objection it upholds it for <c>purpose</c>), <c>refuse</c>
/// (reason), <c>lift_restriction</c>.
/// </summary>
public sealed record AdminPrivacyActionRequest(
    string Action,
    string? Reason = null,
    string? Outcome = null,
    string? Purpose = null);
