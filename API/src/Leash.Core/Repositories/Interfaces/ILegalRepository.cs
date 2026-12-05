using Leash.Core.Models.Entities;
using Leash.Core.Persistence;

namespace Leash.Core.Repositories.Interfaces;

/// <summary>
/// The legal documents, and what people accepted, acknowledged and consented
/// to (GDPR_PLAN.md Phase 2; <c>db/changes/013_legal.sql</c>). Writes that
/// belong to a bigger change (an account being created) take its scope.
/// </summary>
public interface ILegalRepository
{
    // ── Documents ────────────────────────────────────────────────────────

    /// <summary>Every published version of a kind in a language, oldest first, without the text.</summary>
    Task<IReadOnlyList<LegalDocumentEntity>> ListPublishedAsync(string kind, string language, ITransactionScope? scope = null, CancellationToken ct = default);

    /// <summary>Every version, drafts included, with acceptance counts, without the text.</summary>
    Task<IReadOnlyList<LegalDocumentEntity>> ListAllAsync(CancellationToken ct = default);

    Task<LegalDocumentEntity?> GetAsync(string id, ITransactionScope? scope = null, bool forUpdate = false, CancellationToken ct = default);

    Task InsertDraftAsync(LegalDocumentEntity draft, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>Drafts only; false when the row is not a draft (or gone).</summary>
    Task<bool> UpdateDraftAsync(string id, string title, string body, string changeSummary, DateTimeOffset now, ITransactionScope scope, CancellationToken ct = default);

    Task<bool> DeleteDraftAsync(string id, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>
    /// Publishes a draft as the next version of its kind and language. Takes a
    /// transaction-scoped lock on the kind and language first, so two
    /// publications cannot both take the same number. Returns the version.
    /// </summary>
    Task<int?> PublishAsync(
        string id, string legalReview, string approvalReference, bool materialChange, string changeSummary,
        DateTimeOffset effectiveAt, DateTimeOffset now, string publishedBy, ITransactionScope scope, CancellationToken ct = default);

    // ── What people did ──────────────────────────────────────────────────

    /// <summary>The highest version of a kind the person accepted (terms) or acknowledged (notice), or null.</summary>
    Task<int?> HighestRecordedVersionAsync(string userId, string kind, string language, ITransactionScope? scope = null, CancellationToken ct = default);

    /// <summary>The highest minimum age the person has confirmed with any acceptance, or null.</summary>
    Task<int?> ConfirmedMinimumAgeAsync(string userId, ITransactionScope? scope = null, CancellationToken ct = default);

    /// <summary>One row per person and version; a repeat is ignored. True when a row was written.</summary>
    Task<bool> RecordAcceptanceAsync(string userId, LegalDocumentEntity terms, DateTimeOffset at, string source, int? confirmedMinimumAge, ITransactionScope scope, CancellationToken ct = default);

    Task<bool> RecordAcknowledgementAsync(string userId, LegalDocumentEntity notice, DateTimeOffset shownAt, DateTimeOffset at, string source, ITransactionScope scope, CancellationToken ct = default);

    Task<IReadOnlyList<TermsAcceptanceEntity>> ListAcceptancesAsync(string userId, CancellationToken ct = default);

    Task<IReadOnlyList<NoticeAcknowledgementEntity>> ListAcknowledgementsAsync(string userId, CancellationToken ct = default);

    // ── Consents ─────────────────────────────────────────────────────────

    Task<IReadOnlyList<ConsentEntity>> ListConsentsAsync(string userId, CancellationToken ct = default);

    /// <summary>Opens a consent; false when one is already open for the purpose.</summary>
    Task<bool> GrantConsentAsync(ConsentEntity consent, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>Closes the open consent; false when none was open.</summary>
    Task<bool> WithdrawConsentAsync(string userId, string purpose, DateTimeOffset at, string source, ITransactionScope scope, CancellationToken ct = default);

    // ── Who still owes the current version ───────────────────────────────

    /// <summary>Active accounts with no acceptance (or acknowledgement) of <paramref name="requiredVersion"/> or later.</summary>
    Task<int> CountOutstandingAsync(string kind, string language, int requiredVersion, CancellationToken ct = default);

    Task<IReadOnlyList<LegalOutstandingUserEntity>> ListOutstandingAsync(string kind, string language, int requiredVersion, int offset, int limit, CancellationToken ct = default);
}
