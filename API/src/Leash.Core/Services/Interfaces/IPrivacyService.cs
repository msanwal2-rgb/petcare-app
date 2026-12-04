using Leash.Core.Models.Dtos;

namespace Leash.Core.Services.Interfaces;

public enum PrivacyFailure
{
    /// <summary>No such account or request, or not this person's. 404.</summary>
    NotFound,

    /// <summary>Something the request asks for that cannot be (an unknown format). 400.</summary>
    Invalid,

    /// <summary>The password is wrong (or missing on an account that has one). 403.</summary>
    WrongPassword,

    /// <summary>An account with no password whose last sign-in is too old to count as re-authentication. 403.</summary>
    SignInAgain,

    /// <summary>The request is in a state that does not allow it: already open, already answered, the address taken. 409.</summary>
    Conflict,

    /// <summary>The download's 7 days are over, or a newer one replaced it. 410.</summary>
    Expired,
}

public sealed record PrivacyRefusal(PrivacyFailure Kind, string Message);

/// <summary>A generated export: made when it is asked for, handed over, never stored.</summary>
public sealed record ExportFile(byte[] Content, string ContentType, string FileName);

public enum ConfirmEmailOutcome
{
    Changed,

    /// <summary>Unknown, used, replaced or expired link — or the change was cancelled.</summary>
    InvalidLink,

    /// <summary>Another account took the address in the meantime.</summary>
    Taken,
}

/// <summary>
/// The privacy rights (GDPR_PLAN.md Phase 4): a person's own requests and
/// downloads, changing their email, and the staff register that answers
/// requests from every channel within the Art. 12(3) deadline.
///
/// <para>Access and portability asked for from the account are answered at
/// once: the person proves it is them (password, or a sign-in in the last 10
/// minutes) and the download is ready for 7 days. The file is generated each
/// time it is fetched and never stored. Everything else waits for staff with
/// the <c>privacy</c> role, who see the register most-overdue first; every
/// view and every action of theirs is audited.</para>
/// </summary>
public interface IPrivacyService
{
    // ── The person ──
    Task<PrivacyOverviewDto?> OverviewAsync(string userId, CancellationToken ct = default);

    Task<(PrivacyRequestDto? Request, PrivacyRefusal? Refusal)> RequestAsync(
        string userId, CreatePrivacyRequest request, CancellationToken ct = default);

    /// <summary>An open request the person no longer wants answered.</summary>
    Task<(PrivacyRequestDto? Request, PrivacyRefusal? Refusal)> WithdrawAsync(
        string userId, string requestId, CancellationToken ct = default);

    /// <summary><c>json</c> or <c>html</c>. Only the person's own, answered, inside its window.</summary>
    Task<(ExportFile? File, PrivacyRefusal? Refusal)> DownloadAsync(
        string userId, string requestId, string format, CancellationToken ct = default);

    /// <summary>
    /// Re-authenticates, then holds the new address as pending and mails a
    /// link to it. The current address stays in force until the link is used.
    /// Returns the link for the development mode.
    /// </summary>
    Task<(EmailChangeStartedDto? Started, PrivacyRefusal? Refusal)> ChangeEmailAsync(
        string userId, ChangeEmailRequest request, CancellationToken ct = default);

    Task CancelEmailChangeAsync(string userId, CancellationToken ct = default);

    /// <summary>The link from the new address. The old address is told afterwards.</summary>
    Task<ConfirmEmailOutcome> ConfirmEmailAsync(string rawToken, CancellationToken ct = default);

    // ── Staff (privacy) ──
    Task<(AdminPrivacyPage? Page, AdminRefusal? Refusal)> SearchAsync(
        string callerId, AdminPrivacyQuery query, CancellationToken ct = default);

    /// <summary>One request. Audited: the register is a list of people's data requests.</summary>
    Task<(AdminPrivacyRequestDto? Request, AdminRefusal? Refusal)> GetAsync(
        StaffActor actor, string requestId, CancellationToken ct = default);

    /// <summary>A request that came by email, phone, post or in person.</summary>
    Task<(AdminPrivacyRequestDto? Request, AdminRefusal? Refusal)> RecordAsync(
        StaffActor actor, AdminCreatePrivacyRequest request, CancellationToken ct = default);

    Task<(AdminPrivacyRequestDto? Request, AdminRefusal? Refusal)> ApplyAsync(
        StaffActor actor, string requestId, AdminPrivacyActionRequest action, CancellationToken ct = default);

    /// <summary>The export, for staff to send to someone who asked by another channel. Identity must be verified. Audited.</summary>
    Task<(ExportFile? File, AdminRefusal? Refusal)> ExportAsync(
        StaffActor actor, string requestId, string format, CancellationToken ct = default);
}
