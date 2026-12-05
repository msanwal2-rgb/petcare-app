namespace Leash.Core.Models.Dtos;

// ── Public ────────────────────────────────────────────────────────────────

/// <summary>A published version, without its text: what the signup form needs to say which version it showed.</summary>
public sealed record LegalDocumentSummaryDto(
    string Id,
    string Kind,
    string Language,
    int Version,
    string Title,
    string Status,
    string LegalReview,
    bool MaterialChange,
    string ChangeSummary,
    DateTimeOffset EffectiveAt,
    DateTimeOffset PublishedAt);

/// <summary>A published version with its text (Markdown).</summary>
public sealed record LegalDocumentDto(
    string Id,
    string Kind,
    string Language,
    int Version,
    string Title,
    string Body,
    string Status,
    string LegalReview,
    bool MaterialChange,
    string ChangeSummary,
    DateTimeOffset EffectiveAt,
    DateTimeOffset PublishedAt);

/// <summary>
/// GET /legal/current: the versions in effect now (null where none is
/// published yet), the age a person confirms, and the banner a version still
/// pending legal review carries.
/// </summary>
public sealed record CurrentLegalDto(
    LegalDocumentSummaryDto? Terms,
    LegalDocumentSummaryDto? PrivacyNotice,
    LegalDocumentSummaryDto? CookiePolicy,
    int MinimumAge,
    string PendingReviewBanner);

/// <summary>
/// What signup, Google sign-up and a guest booking send: the versions the
/// form showed and the age confirmation. Ticking "I accept the terms" sends
/// <see cref="TermsId"/>; the notice is linked beside it and acknowledged by
/// submitting (<see cref="NoticeId"/>). Neither is consent.
/// </summary>
public sealed record LegalAgreementRequest(string? TermsId, string? NoticeId, bool AgeConfirmed);

// ── The person ────────────────────────────────────────────────────────────

/// <summary>A version the person still has to accept or acknowledge.</summary>
public sealed record PendingLegalDto(
    string Kind,
    string Action,
    string DocumentId,
    int Version,
    string Title,
    string LegalReview,
    string ChangeSummary,
    bool IsUpdate,
    bool NeedsAgeConfirmation);

public sealed record TermsAcceptanceDto(
    string DocumentId, string Kind, int Version, string Title, DateTimeOffset AcceptedAt, string Source, int? ConfirmedMinimumAge);

public sealed record NoticeAcknowledgementDto(
    string DocumentId, int Version, string Title, DateTimeOffset ShownAt, DateTimeOffset AcknowledgedAt, string Source);

/// <summary>GET /me/legal: what is still owed, and the history.</summary>
public sealed record LegalStatusDto(
    IReadOnlyList<PendingLegalDto> Pending,
    int MinimumAge,
    IReadOnlyList<TermsAcceptanceDto> Acceptances,
    IReadOnlyList<NoticeAcknowledgementDto> Acknowledgements);

/// <summary>POST /me/legal: answering the update prompt.</summary>
public sealed record RespondLegalRequest(string? TermsId, string? NoticeId, bool AgeConfirmed = false);

public sealed record ConsentRecordDto(
    string Id,
    string Purpose,
    int? NoticeVersion,
    DateTimeOffset GrantedAt,
    string Source,
    DateTimeOffset? WithdrawnAt,
    string? WithdrawalSource);

public sealed record ConsentPurposeDto(string Key, string PurposeId, string Name, string Description, bool Offered, bool Granted, DateTimeOffset? GrantedAt);

/// <summary>GET /me/consents: every optional purpose, whether it is offered and given, and the history.</summary>
public sealed record ConsentsDto(IReadOnlyList<ConsentPurposeDto> Purposes, IReadOnlyList<ConsentRecordDto> History);

/// <summary>PUT /me/consents/{purpose}.</summary>
public sealed record SetConsentRequest(bool Granted);

// ── Staff ─────────────────────────────────────────────────────────────────

/// <summary>A version as the admin list shows it: no text, with how many have accepted or acknowledged it.</summary>
public sealed record AdminLegalDocumentRow(
    string Id,
    string Kind,
    string Language,
    int? Version,
    string Title,
    string Status,
    string LegalReview,
    string ApprovalReference,
    bool MaterialChange,
    string ChangeSummary,
    DateTimeOffset? EffectiveAt,
    DateTimeOffset CreatedAt,
    string? CreatedByName,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt,
    string? PublishedByName,
    int Recorded);

public sealed record AdminLegalDocumentDto(AdminLegalDocumentRow Document, string Body);

/// <summary>How many active accounts still owe the current requirement of one kind.</summary>
public sealed record LegalOutstandingDto(string Kind, int? RequiredVersion, int Outstanding);

/// <summary>GET /admin/legal.</summary>
public sealed record AdminLegalOverviewDto(
    IReadOnlyList<AdminLegalDocumentRow> Documents,
    IReadOnlyList<LegalOutstandingDto> Outstanding,
    int MinimumAge,
    IReadOnlyDictionary<string, int> MinimumAgeByCountry,
    string Language,
    IReadOnlyList<ConsentPurposeDto> ConsentPurposes);

/// <summary>POST /admin/legal: a new draft, blank or from the repository's draft text.</summary>
public sealed record CreateLegalDraftRequest(string Kind, string? Title, string? Body, string? Language = null, bool FromRepositoryDraft = false);

/// <summary>PATCH /admin/legal/{id}: drafts only.</summary>
public sealed record UpdateLegalDraftRequest(string? Title, string? Body, string? ChangeSummary);

/// <summary>
/// POST /admin/legal/{id}/publish. <see cref="LegalReview"/> has no default:
/// the publisher says which it is. <c>approved</c> needs
/// <see cref="ApprovalReference"/> (who approved it and where that is
/// recorded). <see cref="MaterialChange"/> false is a correction people who
/// accepted the last version are not asked to accept again; it needs a
/// <see cref="ChangeSummary"/>, and the first version of a kind is always
/// material.
/// </summary>
public sealed record PublishLegalRequest(
    string? LegalReview,
    string? ApprovalReference,
    bool MaterialChange,
    string? ChangeSummary,
    DateTimeOffset? EffectiveAt);

public sealed record AdminLegalOutstandingRow(string UserId, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt);

public sealed record AdminLegalOutstandingPage(string Kind, int? RequiredVersion, int Total, IReadOnlyList<AdminLegalOutstandingRow> Users);

/// <summary>GET /admin/users/{id}/legal: one person's records.</summary>
public sealed record AdminUserLegalDto(
    IReadOnlyList<TermsAcceptanceDto> Acceptances,
    IReadOnlyList<NoticeAcknowledgementDto> Acknowledgements,
    IReadOnlyList<ConsentRecordDto> Consents);
