using Dapper;
using Leash.Core.Models.Entities;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Npgsql;

namespace Leash.Core.Repositories;

/// <summary>See <see cref="ILegalRepository"/>.</summary>
public sealed class LegalRepository(NpgsqlDataSource db) : ILegalRepository
{
    private const string DocumentColumns = """
        d.id AS "Id", d.kind AS "Kind", d.language AS "Language", d.version AS "Version", d.title AS "Title",
        d.status AS "Status", d."legalReview" AS "LegalReview", d."approvalReference" AS "ApprovalReference",
        d."materialChange" AS "MaterialChange", d."changeSummary" AS "ChangeSummary", d."effectiveAt" AS "EffectiveAt",
        d."createdAt" AS "CreatedAt", d."createdBy" AS "CreatedBy", d."updatedAt" AS "UpdatedAt",
        d."publishedAt" AS "PublishedAt", d."publishedBy" AS "PublishedBy"
        """;

    // ── Documents ────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<LegalDocumentEntity>> ListPublishedAsync(
        string kind, string language, ITransactionScope? scope = null, CancellationToken ct = default)
        => await QueryAsync<LegalDocumentEntity>(scope,
            $"""
            SELECT {DocumentColumns} FROM legal_documents d
            WHERE d.kind = @kind AND d.language = @language AND d.status = 'published'
            ORDER BY d.version
            """, new { kind, language }, ct);

    public async Task<IReadOnlyList<LegalDocumentEntity>> ListAllAsync(CancellationToken ct = default)
        => await QueryAsync<LegalDocumentEntity>(null,
            $"""
            SELECT {DocumentColumns}, c.name AS "CreatedByName", p.name AS "PublishedByName",
                   CASE d.kind
                     WHEN 'terms' THEN (SELECT count(*) FROM terms_acceptances a WHERE a."documentId" = d.id)
                     WHEN 'privacy_notice' THEN (SELECT count(*) FROM notice_acknowledgements a WHERE a."documentId" = d.id)
                     ELSE 0 END::int AS "Recorded"
            FROM legal_documents d
            LEFT JOIN users c ON c.id = d."createdBy"
            LEFT JOIN users p ON p.id = d."publishedBy"
            ORDER BY d.kind, d.language, d.status, d.version DESC NULLS FIRST, d."createdAt" DESC
            """, new { }, ct);

    public async Task<LegalDocumentEntity?> GetAsync(
        string id, ITransactionScope? scope = null, bool forUpdate = false, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT {DocumentColumns}, d.body AS "Body", c.name AS "CreatedByName", p.name AS "PublishedByName"
            FROM legal_documents d
            LEFT JOIN users c ON c.id = d."createdBy"
            LEFT JOIN users p ON p.id = d."publishedBy"
            WHERE d.id = @id {(forUpdate ? "FOR UPDATE OF d" : "")}
            """;
        return (await QueryAsync<LegalDocumentEntity>(scope, sql, new { id }, ct)).SingleOrDefault();
    }

    public Task InsertDraftAsync(LegalDocumentEntity draft, ITransactionScope scope, CancellationToken ct = default)
        => Exec(scope,
            """
            INSERT INTO legal_documents (id, kind, language, title, body, status, "changeSummary", "createdAt", "createdBy", "updatedAt")
            VALUES (@Id, @Kind, @Language, @Title, @Body, 'draft', @ChangeSummary, @CreatedAt, @CreatedBy, @UpdatedAt)
            """, draft, ct);

    public async Task<bool> UpdateDraftAsync(
        string id, string title, string body, string changeSummary, DateTimeOffset now, ITransactionScope scope, CancellationToken ct = default)
        => await Exec(scope,
            """
            UPDATE legal_documents SET title = @title, body = @body, "changeSummary" = @changeSummary, "updatedAt" = @now
            WHERE id = @id AND status = 'draft'
            """, new { id, title, body, changeSummary, now }, ct) == 1;

    public async Task<bool> DeleteDraftAsync(string id, ITransactionScope scope, CancellationToken ct = default)
        => await Exec(scope, "DELETE FROM legal_documents WHERE id = @id AND status = 'draft'", new { id }, ct) == 1;

    public async Task<int?> PublishAsync(
        string id, string legalReview, string approvalReference, bool materialChange, string changeSummary,
        DateTimeOffset effectiveAt, DateTimeOffset now, string publishedBy, ITransactionScope scope, CancellationToken ct = default)
    {
        var draft = await GetAsync(id, scope, forUpdate: true, ct);
        if (draft is null || draft.Status != LegalDocumentStatuses.Draft) return null;

        await scope.Connection.ExecuteAsync(new CommandDefinition(
            "SELECT pg_advisory_xact_lock(hashtext('legal_documents:' || @kind || ':' || @language))",
            new { kind = draft.Kind, language = draft.Language }, scope.Transaction, cancellationToken: ct));

        return await scope.Connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            UPDATE legal_documents SET
              status = 'published',
              version = (SELECT coalesce(max(version), 0) + 1 FROM legal_documents
                         WHERE kind = @kind AND language = @language AND status = 'published'),
              "legalReview" = @legalReview, "approvalReference" = @approvalReference,
              "materialChange" = @materialChange, "changeSummary" = @changeSummary,
              "effectiveAt" = @effectiveAt, "publishedAt" = @now, "publishedBy" = @publishedBy, "updatedAt" = @now
            WHERE id = @id AND status = 'draft'
            RETURNING version
            """,
            new { id, kind = draft.Kind, language = draft.Language, legalReview, approvalReference, materialChange, changeSummary, effectiveAt, now, publishedBy },
            scope.Transaction, cancellationToken: ct));
    }

    // ── What people did ──────────────────────────────────────────────────

    public async Task<int?> HighestRecordedVersionAsync(
        string userId, string kind, string language, ITransactionScope? scope = null, CancellationToken ct = default)
    {
        var table = kind switch
        {
            LegalDocumentKinds.Terms => "terms_acceptances",
            LegalDocumentKinds.PrivacyNotice => "notice_acknowledgements",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only the terms and the notice are recorded"),
        };
        return (await QueryAsync<int?>(scope,
            $"""
            SELECT max(d.version) FROM {table} r JOIN legal_documents d ON d.id = r."documentId"
            WHERE r."userId" = @userId AND d.kind = @kind AND d.language = @language
            """, new { userId, kind, language }, ct)).SingleOrDefault();
    }

    public async Task<int?> ConfirmedMinimumAgeAsync(string userId, ITransactionScope? scope = null, CancellationToken ct = default)
        => (await QueryAsync<int?>(scope,
            """SELECT max("confirmedMinimumAge")::int FROM terms_acceptances WHERE "userId" = @userId""",
            new { userId }, ct)).SingleOrDefault();

    public async Task<bool> RecordAcceptanceAsync(
        string userId, LegalDocumentEntity terms, DateTimeOffset at, string source, int? confirmedMinimumAge,
        ITransactionScope scope, CancellationToken ct = default)
        => await Exec(scope,
            """
            INSERT INTO terms_acceptances (id, "userId", "documentId", version, "acceptedAt", source, "confirmedMinimumAge")
            VALUES (@id, @userId, @documentId, @version, @at, @source, @confirmedMinimumAge)
            ON CONFLICT ("userId", "documentId") DO NOTHING
            """,
            new { id = Ids.New("ta"), userId, documentId = terms.Id, version = terms.Version, at, source, confirmedMinimumAge = (short?)confirmedMinimumAge },
            ct) == 1;

    public async Task<bool> RecordAcknowledgementAsync(
        string userId, LegalDocumentEntity notice, DateTimeOffset shownAt, DateTimeOffset at, string source,
        ITransactionScope scope, CancellationToken ct = default)
        => await Exec(scope,
            """
            INSERT INTO notice_acknowledgements (id, "userId", "documentId", version, "shownAt", "acknowledgedAt", source)
            VALUES (@id, @userId, @documentId, @version, @shownAt, @at, @source)
            ON CONFLICT ("userId", "documentId") DO NOTHING
            """,
            new { id = Ids.New("na"), userId, documentId = notice.Id, version = notice.Version, shownAt, at, source },
            ct) == 1;

    public async Task<IReadOnlyList<TermsAcceptanceEntity>> ListAcceptancesAsync(string userId, CancellationToken ct = default)
        => await QueryAsync<TermsAcceptanceEntity>(null,
            """
            SELECT a."documentId" AS "DocumentId", d.kind AS "Kind", a.version AS "Version", d.title AS "Title",
                   a."acceptedAt" AS "AcceptedAt", a.source AS "Source", a."confirmedMinimumAge"::int AS "ConfirmedMinimumAge"
            FROM terms_acceptances a JOIN legal_documents d ON d.id = a."documentId"
            WHERE a."userId" = @userId ORDER BY a."acceptedAt" DESC, a.version DESC
            """, new { userId }, ct);

    public async Task<IReadOnlyList<NoticeAcknowledgementEntity>> ListAcknowledgementsAsync(string userId, CancellationToken ct = default)
        => await QueryAsync<NoticeAcknowledgementEntity>(null,
            """
            SELECT a."documentId" AS "DocumentId", a.version AS "Version", d.title AS "Title",
                   a."shownAt" AS "ShownAt", a."acknowledgedAt" AS "AcknowledgedAt", a.source AS "Source"
            FROM notice_acknowledgements a JOIN legal_documents d ON d.id = a."documentId"
            WHERE a."userId" = @userId ORDER BY a."acknowledgedAt" DESC, a.version DESC
            """, new { userId }, ct);

    // ── Consents ─────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ConsentEntity>> ListConsentsAsync(string userId, CancellationToken ct = default)
        => await QueryAsync<ConsentEntity>(null,
            """
            SELECT id AS "Id", "userId" AS "UserId", purpose AS "Purpose", "noticeDocumentId" AS "NoticeDocumentId",
                   "noticeVersion" AS "NoticeVersion", "grantedAt" AS "GrantedAt", source AS "Source",
                   "withdrawnAt" AS "WithdrawnAt", "withdrawalSource" AS "WithdrawalSource"
            FROM consents WHERE "userId" = @userId ORDER BY "grantedAt" DESC, id
            """, new { userId }, ct);

    public async Task<bool> GrantConsentAsync(ConsentEntity consent, ITransactionScope scope, CancellationToken ct = default)
        => await Exec(scope,
            """
            INSERT INTO consents (id, "userId", purpose, "noticeDocumentId", "noticeVersion", "grantedAt", source)
            VALUES (@Id, @UserId, @Purpose, @NoticeDocumentId, @NoticeVersion, @GrantedAt, @Source)
            ON CONFLICT ("userId", purpose) WHERE "withdrawnAt" IS NULL DO NOTHING
            """, consent, ct) == 1;

    public async Task<bool> WithdrawConsentAsync(
        string userId, string purpose, DateTimeOffset at, string source, ITransactionScope scope, CancellationToken ct = default)
        => await Exec(scope,
            """
            UPDATE consents SET "withdrawnAt" = @at, "withdrawalSource" = @source
            WHERE "userId" = @userId AND purpose = @purpose AND "withdrawnAt" IS NULL
            """, new { userId, purpose, at, source }, ct) == 1;

    // ── Who still owes the current version ───────────────────────────────

    private static string Owing(string kind) => kind switch
    {
        LegalDocumentKinds.Terms => "terms_acceptances",
        LegalDocumentKinds.PrivacyNotice => "notice_acknowledgements",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Only the terms and the notice are owed"),
    };

    private static string OutstandingWhere(string kind) => $"""
        u.status = 'active'
        AND NOT EXISTS (
          SELECT 1 FROM {Owing(kind)} r JOIN legal_documents d ON d.id = r."documentId"
          WHERE r."userId" = u.id AND d.kind = @kind AND d.language = @language AND d.version >= @requiredVersion)
        """;

    public async Task<int> CountOutstandingAsync(string kind, string language, int requiredVersion, CancellationToken ct = default)
        => (await QueryAsync<int>(null,
            $"SELECT count(*)::int FROM users u WHERE {OutstandingWhere(kind)}",
            new { kind, language, requiredVersion }, ct)).Single();

    public async Task<IReadOnlyList<LegalOutstandingUserEntity>> ListOutstandingAsync(
        string kind, string language, int requiredVersion, int offset, int limit, CancellationToken ct = default)
        => await QueryAsync<LegalOutstandingUserEntity>(null,
            $"""
            SELECT u.id AS "UserId", u.name AS "Name", u."createdAt" AS "CreatedAt", u."lastLoginAt" AS "LastLoginAt"
            FROM users u WHERE {OutstandingWhere(kind)}
            ORDER BY u."lastLoginAt" DESC NULLS LAST, u.id
            OFFSET @offset LIMIT @limit
            """, new { kind, language, requiredVersion, offset, limit }, ct);

    // ── Plumbing ─────────────────────────────────────────────────────────

    private async Task<IReadOnlyList<T>> QueryAsync<T>(ITransactionScope? scope, string sql, object args, CancellationToken ct)
    {
        if (scope is not null)
            return (await scope.Connection.QueryAsync<T>(new CommandDefinition(sql, args, scope.Transaction, cancellationToken: ct))).AsList();
        await using var conn = await db.OpenConnectionAsync(ct);
        return (await conn.QueryAsync<T>(new CommandDefinition(sql, args, cancellationToken: ct))).AsList();
    }

    private static Task<int> Exec(ITransactionScope scope, string sql, object args, CancellationToken ct)
        => scope.Connection.ExecuteAsync(new CommandDefinition(sql, args, scope.Transaction, cancellationToken: ct));
}
