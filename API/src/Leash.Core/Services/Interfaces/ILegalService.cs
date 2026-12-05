using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Persistence;

namespace Leash.Core.Services.Interfaces;

/// <summary>Why a person's legal step was refused.</summary>
public enum LegalFailure
{
    /// <summary>The age box was not ticked. 400.</summary>
    AgeNotConfirmed,
    /// <summary>A terms version is published and was not accepted. 400.</summary>
    TermsNotAccepted,
    /// <summary>A privacy notice is published and the form did not say it showed it. 400.</summary>
    NoticeNotShown,
    /// <summary>The form showed a version that is no longer the current one. 409: reload and look again.</summary>
    DocumentsChanged,
    /// <summary>Nothing was sent to accept or acknowledge. 400.</summary>
    NothingToRecord,
    /// <summary>No such consent purpose. 404.</summary>
    UnknownPurpose,
    /// <summary>The purpose is not offered, so it cannot be granted (it can always be withdrawn). 409.</summary>
    PurposeNotOffered,
}

public sealed record LegalRefusal(LegalFailure Kind, string Message);

/// <summary>
/// The versions an agreement was checked against, ready to record with the
/// account it belongs to. Null documents are kinds with nothing published.
/// </summary>
public sealed record ValidatedAgreement(LegalDocumentEntity? Terms, LegalDocumentEntity? Notice, int MinimumAge);

/// <summary>
/// Notices, acceptances and consents (GDPR_PLAN.md Phase 2). Accepting the
/// terms, acknowledging the privacy notice and consenting to an optional
/// purpose are three separate records, and nothing reads one as another.
/// </summary>
public interface ILegalService
{
    // ── Anyone ───────────────────────────────────────────────────────────

    Task<CurrentLegalDto> CurrentAsync(CancellationToken ct = default);

    /// <summary>A published version of a kind: the current one, or <paramref name="version"/>. Never a draft.</summary>
    Task<LegalDocumentDto?> GetPublishedAsync(string kind, int? version, CancellationToken ct = default);

    /// <summary>Every published version of a kind, newest first, without the text.</summary>
    Task<IReadOnlyList<LegalDocumentSummaryDto>> VersionsAsync(string kind, CancellationToken ct = default);

    // ── Creating an account (signup, Google sign-up, a guest booking) ────

    /// <summary>Checks the form's agreement against what is published now. Call before opening the account's transaction.</summary>
    Task<(ValidatedAgreement? Agreement, LegalRefusal? Refusal)> ValidateAgreementAsync(
        LegalAgreementRequest? agreement, CancellationToken ct = default);

    /// <summary>Records the agreement for the account, inside the transaction that creates it. A repeat (a guest's second booking) changes nothing.</summary>
    Task RecordAgreementAsync(string userId, ValidatedAgreement agreement, string source, ITransactionScope scope, CancellationToken ct = default);

    // ── The person ───────────────────────────────────────────────────────

    Task<LegalStatusDto> StatusAsync(string userId, CancellationToken ct = default);

    /// <summary>The update prompt: accept the new terms, acknowledge the new notice, or both.</summary>
    Task<(LegalStatusDto? Status, LegalRefusal? Refusal)> RespondAsync(
        string userId, RespondLegalRequest request, CancellationToken ct = default);

    /// <summary>
    /// False only when terms are published and the person has not accepted
    /// the version now required. Starting something new (a booking, an order,
    /// a membership, an adoption application) needs it; a person's rights
    /// (their data, deletion, consents) never do.
    /// </summary>
    Task<bool> HasAcceptedCurrentTermsAsync(string userId, CancellationToken ct = default);

    Task<ConsentsDto> ConsentsAsync(string userId, CancellationToken ct = default);

    Task<(ConsentsDto? Consents, LegalRefusal? Refusal)> SetConsentAsync(
        string userId, string purpose, bool granted, CancellationToken ct = default);

    // ── Staff: viewing needs privacy, changing needs admin ───────────────

    Task<(AdminLegalOverviewDto? Overview, AdminRefusal? Refusal)> AdminOverviewAsync(string callerId, CancellationToken ct = default);

    Task<(AdminLegalDocumentDto? Document, AdminRefusal? Refusal)> AdminGetAsync(string callerId, string id, CancellationToken ct = default);

    /// <summary>The repository's draft text for a kind (docs/legal/), to start a draft from.</summary>
    Task<(string? Body, AdminRefusal? Refusal)> AdminTemplateAsync(string callerId, string kind, CancellationToken ct = default);

    Task<(AdminLegalDocumentDto? Document, AdminRefusal? Refusal)> CreateDraftAsync(
        StaffActor actor, CreateLegalDraftRequest request, CancellationToken ct = default);

    Task<(AdminLegalDocumentDto? Document, AdminRefusal? Refusal)> UpdateDraftAsync(
        StaffActor actor, string id, UpdateLegalDraftRequest request, CancellationToken ct = default);

    Task<(bool Deleted, AdminRefusal? Refusal)> DeleteDraftAsync(StaffActor actor, string id, CancellationToken ct = default);

    Task<(AdminLegalDocumentDto? Document, AdminRefusal? Refusal)> PublishAsync(
        StaffActor actor, string id, PublishLegalRequest request, CancellationToken ct = default);

    Task<(AdminLegalOutstandingPage? Page, AdminRefusal? Refusal)> OutstandingAsync(
        string callerId, string kind, int offset, int limit, CancellationToken ct = default);

    Task<(AdminUserLegalDto? Records, AdminRefusal? Refusal)> UserRecordsAsync(
        StaffActor actor, string userId, CancellationToken ct = default);
}
