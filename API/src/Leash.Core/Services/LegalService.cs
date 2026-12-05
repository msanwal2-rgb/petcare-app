using Leash.Core.Legal;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;

namespace Leash.Core.Services;

/// <summary>
/// See <see cref="ILegalService"/>.
///
/// <para><b>What a person owes.</b> For the terms and the privacy notice, the
/// <i>current</i> version is the newest published one already in effect. The
/// <i>required</i> version is the newest in effect that was a material change
/// (a correction — <c>materialChange</c> false — does not move it). A person
/// is up to date when they accepted (acknowledged) the required version or a
/// later one; when they are not, they are asked about the current one. So a
/// typo fix asks nobody again, and nobody is ever shown a version they have
/// already accepted.</para>
///
/// <para><b>When nothing is published</b> nothing is owed: signup asks only
/// for the age, and no flow is held up. That is a fresh server's state until
/// an admin publishes the first versions (deploy/README.md).</para>
/// </summary>
public sealed class LegalService(
    ILegalRepository legal,
    IUnitOfWork unitOfWork,
    IActivityLog activity,
    IAuditLog audit,
    IStaffAccessLog access,
    StaffGate gate,
    LegalPolicy policy) : ILegalService
{
    private static readonly string[] Owed = [LegalDocumentKinds.Terms, LegalDocumentKinds.PrivacyNotice];

    /// <summary>The current and the required version of one kind, at one moment.</summary>
    private sealed record Requirement(LegalDocumentEntity Current, LegalDocumentEntity Required);

    private static Requirement? RequirementOf(IReadOnlyList<LegalDocumentEntity> published, DateTimeOffset now)
    {
        var inEffect = published.Where(d => d.EffectiveAt <= now).OrderBy(d => d.Version).ToList();
        if (inEffect.Count == 0) return null;
        return new(inEffect[^1], inEffect.LastOrDefault(d => d.MaterialChange) ?? inEffect[0]);
    }

    private async Task<Requirement?> RequirementAsync(string kind, DateTimeOffset now, ITransactionScope? scope, CancellationToken ct)
        => RequirementOf(await legal.ListPublishedAsync(kind, policy.Language, scope, ct), now);

    private static string StatusOf(LegalDocumentEntity d, LegalDocumentEntity? current, DateTimeOffset now)
    {
        if (d.Status == LegalDocumentStatuses.Draft) return LegalDocumentStatuses.Draft;
        if (d.EffectiveAt > now) return LegalDocumentStatuses.Scheduled;
        return current?.Id == d.Id ? LegalDocumentStatuses.Current : LegalDocumentStatuses.Superseded;
    }

    // ── Anyone ───────────────────────────────────────────────────────────

    public async Task<CurrentLegalDto> CurrentAsync(CancellationToken ct = default)
    {
        var now = Ids.Now();
        async Task<LegalDocumentSummaryDto?> Of(string kind)
            => (await RequirementAsync(kind, now, null, ct))?.Current is { } d ? Summary(d, LegalDocumentStatuses.Current) : null;

        return new CurrentLegalDto(
            await Of(LegalDocumentKinds.Terms),
            await Of(LegalDocumentKinds.PrivacyNotice),
            await Of(LegalDocumentKinds.CookiePolicy),
            policy.MinimumAgeFor(null),
            LegalReview.PendingBanner);
    }

    public async Task<LegalDocumentDto?> GetPublishedAsync(string kind, int? version, CancellationToken ct = default)
    {
        if (!LegalDocumentKinds.IsValid(kind)) return null;
        var now = Ids.Now();
        var published = await legal.ListPublishedAsync(kind, policy.Language, null, ct);
        var current = RequirementOf(published, now)?.Current;
        var chosen = version is null ? current : published.FirstOrDefault(d => d.Version == version);
        if (chosen is null) return null;

        var full = await legal.GetAsync(chosen.Id, ct: ct);
        return full is null ? null : new LegalDocumentDto(
            full.Id, full.Kind, full.Language, full.Version!.Value, full.Title, full.Body, StatusOf(full, current, now),
            full.LegalReview, full.MaterialChange, full.ChangeSummary, full.EffectiveAt!.Value, full.PublishedAt!.Value);
    }

    public async Task<IReadOnlyList<LegalDocumentSummaryDto>> VersionsAsync(string kind, CancellationToken ct = default)
    {
        if (!LegalDocumentKinds.IsValid(kind)) return [];
        var now = Ids.Now();
        var published = await legal.ListPublishedAsync(kind, policy.Language, null, ct);
        var current = RequirementOf(published, now)?.Current;
        return [.. published.OrderByDescending(d => d.Version).Select(d => Summary(d, StatusOf(d, current, now)))];
    }

    // ── Creating an account ──────────────────────────────────────────────

    public async Task<(ValidatedAgreement? Agreement, LegalRefusal? Refusal)> ValidateAgreementAsync(
        LegalAgreementRequest? agreement, CancellationToken ct = default)
    {
        var age = policy.MinimumAgeFor(null);
        if (agreement is null || !agreement.AgeConfirmed)
            return (null, new(LegalFailure.AgeNotConfirmed, $"Leash is for people aged {age} or over. Please confirm your age to continue."));

        var now = Ids.Now();
        var terms = (await RequirementAsync(LegalDocumentKinds.Terms, now, null, ct))?.Current;
        var notice = (await RequirementAsync(LegalDocumentKinds.PrivacyNotice, now, null, ct))?.Current;

        if (terms is null ? agreement.TermsId is not null : agreement.TermsId is not null && agreement.TermsId != terms.Id)
            return (null, Changed);
        if (notice is null ? agreement.NoticeId is not null : agreement.NoticeId is not null && agreement.NoticeId != notice.Id)
            return (null, Changed);
        if (terms is not null && agreement.TermsId is null)
            return (null, new(LegalFailure.TermsNotAccepted, "Please accept the terms of service to continue."));
        if (notice is not null && agreement.NoticeId is null)
            return (null, new(LegalFailure.NoticeNotShown, "The privacy notice was not shown. Reload the page and try again."));

        return (new ValidatedAgreement(terms, notice, age), null);
    }

    private static readonly LegalRefusal Changed = new(LegalFailure.DocumentsChanged,
        "Our terms or privacy notice changed while you were on this page. Reload to see the current version.");

    public async Task RecordAgreementAsync(
        string userId, ValidatedAgreement agreement, string source, ITransactionScope scope, CancellationToken ct = default)
    {
        var now = Ids.Now();
        if (agreement.Terms is { } terms)
            await legal.RecordAcceptanceAsync(userId, terms, now, source, agreement.MinimumAge, scope, ct);
        if (agreement.Notice is { } notice)
            await legal.RecordAcknowledgementAsync(userId, notice, now, now, source, scope, ct);
    }

    // ── The person ───────────────────────────────────────────────────────

    public async Task<LegalStatusDto> StatusAsync(string userId, CancellationToken ct = default)
    {
        var pending = await PendingAsync(userId, Ids.Now(), null, ct);
        var acceptances = await legal.ListAcceptancesAsync(userId, ct);
        var acknowledgements = await legal.ListAcknowledgementsAsync(userId, ct);
        return new LegalStatusDto(
            pending,
            policy.MinimumAgeFor(null),
            [.. acceptances.Select(ToDto)],
            [.. acknowledgements.Select(ToDto)]);
    }

    private async Task<List<PendingLegalDto>> PendingAsync(string userId, DateTimeOffset now, ITransactionScope? scope, CancellationToken ct)
    {
        var pending = new List<PendingLegalDto>();
        foreach (var kind in Owed)
        {
            if (await RequirementAsync(kind, now, scope, ct) is not { } requirement) continue;
            var highest = await legal.HighestRecordedVersionAsync(userId, kind, policy.Language, scope, ct);
            if (highest >= requirement.Required.Version) continue;

            var current = requirement.Current;
            var needsAge = kind == LegalDocumentKinds.Terms
                && (await legal.ConfirmedMinimumAgeAsync(userId, scope, ct) ?? 0) < policy.MinimumAgeFor(null);
            pending.Add(new PendingLegalDto(
                kind, LegalDocumentKinds.ActionFor(kind)!, current.Id, current.Version!.Value, current.Title, current.LegalReview,
                current.ChangeSummary, IsUpdate: highest is not null, NeedsAgeConfirmation: needsAge));
        }
        return pending;
    }

    public async Task<(LegalStatusDto? Status, LegalRefusal? Refusal)> RespondAsync(
        string userId, RespondLegalRequest request, CancellationToken ct = default)
    {
        if (request.TermsId is null && request.NoticeId is null)
            return (null, new(LegalFailure.NothingToRecord, "Nothing to accept or acknowledge"));

        var now = Ids.Now();
        await using var scope = await unitOfWork.BeginAsync(ct);
        var pending = await PendingAsync(userId, now, scope, ct);

        if (request.TermsId is { } termsId)
        {
            var current = (await RequirementAsync(LegalDocumentKinds.Terms, now, scope, ct))?.Current;
            if (current is null || current.Id != termsId) return (null, Changed);

            var owed = pending.FirstOrDefault(p => p.Kind == LegalDocumentKinds.Terms);
            if (owed is { NeedsAgeConfirmation: true } && !request.AgeConfirmed)
                return (null, new(LegalFailure.AgeNotConfirmed,
                    $"Leash is for people aged {policy.MinimumAgeFor(null)} or over. Please confirm your age to continue."));

            if (await legal.RecordAcceptanceAsync(userId, current, now, LegalSources.UpdatePrompt,
                    request.AgeConfirmed ? policy.MinimumAgeFor(null) : null, scope, ct))
                await activity.RecordAsync(new ActivityEntry(
                    ActivityActions.TermsAccepted, ActivityActor.Account(userId), "legal_document", current.Id,
                    "{actor} accepted the terms of service", Metadata: new { version = current.Version }), scope, ct);
        }

        if (request.NoticeId is { } noticeId)
        {
            var current = (await RequirementAsync(LegalDocumentKinds.PrivacyNotice, now, scope, ct))?.Current;
            if (current is null || current.Id != noticeId) return (null, Changed);

            if (await legal.RecordAcknowledgementAsync(userId, current, now, now, LegalSources.UpdatePrompt, scope, ct))
                await activity.RecordAsync(new ActivityEntry(
                    ActivityActions.NoticeAcknowledged, ActivityActor.Account(userId), "legal_document", current.Id,
                    "{actor} acknowledged the privacy notice", Metadata: new { version = current.Version }), scope, ct);
        }

        await scope.CommitAsync(ct);
        return (await StatusAsync(userId, ct), null);
    }

    public async Task<bool> HasAcceptedCurrentTermsAsync(string userId, CancellationToken ct = default)
    {
        if (await RequirementAsync(LegalDocumentKinds.Terms, Ids.Now(), null, ct) is not { } requirement) return true;
        return await legal.HighestRecordedVersionAsync(userId, LegalDocumentKinds.Terms, policy.Language, null, ct)
            >= requirement.Required.Version;
    }

    public async Task<ConsentsDto> ConsentsAsync(string userId, CancellationToken ct = default)
    {
        var history = await legal.ListConsentsAsync(userId, ct);
        var open = history.Where(c => c.WithdrawnAt is null).ToDictionary(c => c.Purpose);
        return new ConsentsDto(
            [.. policy.Purposes.Select(p => new ConsentPurposeDto(
                p.Key, p.PurposeId, p.Name, p.Description, p.Offered,
                open.ContainsKey(p.Key), open.GetValueOrDefault(p.Key)?.GrantedAt))],
            [.. history.Select(c => new ConsentRecordDto(
                c.Id, c.Purpose, c.NoticeVersion, c.GrantedAt, c.Source, c.WithdrawnAt, c.WithdrawalSource))]);
    }

    public async Task<(ConsentsDto? Consents, LegalRefusal? Refusal)> SetConsentAsync(
        string userId, string purpose, bool granted, CancellationToken ct = default)
    {
        var known = policy.Purpose(purpose);
        if (known is null) return (null, new(LegalFailure.UnknownPurpose, "No such consent"));
        if (granted && !known.Offered)
            return (null, new(LegalFailure.PurposeNotOffered, $"Leash does not ask for consent to {known.Name.ToLowerInvariant()} at the moment"));

        var now = Ids.Now();
        await using var scope = await unitOfWork.BeginAsync(ct);
        if (granted)
        {
            // The notice in effect when it was given: what the person had been told.
            var notice = (await RequirementAsync(LegalDocumentKinds.PrivacyNotice, now, scope, ct))?.Current;
            var written = await legal.GrantConsentAsync(new ConsentEntity
            {
                Id = Ids.New("cs"),
                UserId = userId,
                Purpose = known.Key,
                NoticeDocumentId = notice?.Id,
                NoticeVersion = notice?.Version,
                GrantedAt = now,
                Source = LegalSources.YourData,
            }, scope, ct);
            if (written)
                await activity.RecordAsync(new ActivityEntry(
                    ActivityActions.ConsentGranted, ActivityActor.Account(userId), "user", userId,
                    $"{{actor}} gave consent to {known.Name.ToLowerInvariant()}", Metadata: new { purpose = known.Key }), scope, ct);
        }
        else if (await legal.WithdrawConsentAsync(userId, known.Key, now, LegalSources.YourData, scope, ct))
        {
            await activity.RecordAsync(new ActivityEntry(
                ActivityActions.ConsentWithdrawn, ActivityActor.Account(userId), "user", userId,
                $"{{actor}} withdrew consent to {known.Name.ToLowerInvariant()}", Metadata: new { purpose = known.Key }), scope, ct);
        }

        await scope.CommitAsync(ct);
        return (await ConsentsAsync(userId, ct), null);
    }

    // ── Staff ────────────────────────────────────────────────────────────

    public async Task<(AdminLegalOverviewDto? Overview, AdminRefusal? Refusal)> AdminOverviewAsync(
        string callerId, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);

        var now = Ids.Now();
        var all = await legal.ListAllAsync(ct);
        var currents = new Dictionary<string, LegalDocumentEntity?>();
        var outstanding = new List<LegalOutstandingDto>();
        foreach (var kind in LegalDocumentKinds.All)
        {
            var requirement = await RequirementAsync(kind, now, null, ct);
            currents[kind] = requirement?.Current;
            if (Owed.Contains(kind))
                outstanding.Add(new LegalOutstandingDto(kind, requirement?.Required.Version,
                    requirement is null ? 0 : await legal.CountOutstandingAsync(kind, policy.Language, requirement.Required.Version!.Value, ct)));
        }

        return (new AdminLegalOverviewDto(
            [.. all.Select(d => Row(d, StatusOf(d, d.Language == policy.Language ? currents[d.Kind] : null, now)))],
            outstanding,
            policy.MinimumAgeFor(null),
            policy.MinimumAgeByCountry,
            policy.Language,
            [.. policy.Purposes.Select(p => new ConsentPurposeDto(p.Key, p.PurposeId, p.Name, p.Description, p.Offered, false, null))]), null);
    }

    public async Task<(AdminLegalDocumentDto? Document, AdminRefusal? Refusal)> AdminGetAsync(
        string callerId, string id, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);
        return await FullAsync(id, ct) is { } doc ? (doc, null) : (null, NotFound);
    }

    public async Task<(string? Body, AdminRefusal? Refusal)> AdminTemplateAsync(string callerId, string kind, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);
        return LegalTemplates.Body(kind) is { } body ? (body, null) : (null, new AdminRefusal(AdminFailure.NotFound, "No draft text for that kind"));
    }

    public async Task<(AdminLegalDocumentDto? Document, AdminRefusal? Refusal)> CreateDraftAsync(
        StaffActor actor, CreateLegalDraftRequest request, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        var body = request.Body;
        if (request.FromRepositoryDraft)
            body = LegalTemplates.Body(request.Kind) ?? body;

        var now = Ids.Now();
        var draft = new LegalDocumentEntity
        {
            Id = Ids.New("ld"),
            Kind = request.Kind,
            Language = request.Language?.Trim().ToLowerInvariant() is { Length: > 0 } language ? language : policy.Language,
            Title = string.IsNullOrWhiteSpace(request.Title) ? LegalTemplates.Title(request.Kind) : request.Title.Trim(),
            Body = body ?? "",
            ChangeSummary = "",
            CreatedAt = now,
            CreatedBy = actor.UserId,
            UpdatedAt = now,
        };

        await using var scope = await unitOfWork.BeginAsync(ct);
        await legal.InsertDraftAsync(draft, scope, ct);
        await audit.RecordAsync(actor, "legal.draft", "legal_document", draft.Id,
            $"Started a draft of the {LegalDocumentKinds.Label(draft.Kind).ToLowerInvariant()}",
            new { documentId = draft.Id, kind = draft.Kind, language = draft.Language, change = "created", fromRepositoryDraft = request.FromRepositoryDraft },
            scope, ct);
        await scope.CommitAsync(ct);
        return (await FullAsync(draft.Id, ct), null);
    }

    public async Task<(AdminLegalDocumentDto? Document, AdminRefusal? Refusal)> UpdateDraftAsync(
        StaffActor actor, string id, UpdateLegalDraftRequest request, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        await using var scope = await unitOfWork.BeginAsync(ct);
        var doc = await legal.GetAsync(id, scope, forUpdate: true, ct);
        if (doc is null) return (null, NotFound);
        if (doc.Status != LegalDocumentStatuses.Draft) return (null, Frozen);

        await legal.UpdateDraftAsync(id, request.Title?.Trim() ?? doc.Title, request.Body ?? doc.Body,
            request.ChangeSummary?.Trim() ?? doc.ChangeSummary, Ids.Now(), scope, ct);
        await audit.RecordAsync(actor, "legal.draft", "legal_document", id,
            $"Edited a draft of the {LegalDocumentKinds.Label(doc.Kind).ToLowerInvariant()}",
            new { documentId = id, kind = doc.Kind, change = "edited" }, scope, ct);
        await scope.CommitAsync(ct);
        return (await FullAsync(id, ct), null);
    }

    public async Task<(bool Deleted, AdminRefusal? Refusal)> DeleteDraftAsync(StaffActor actor, string id, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Admin, ct) is { } refusal) return (false, refusal);

        await using var scope = await unitOfWork.BeginAsync(ct);
        var doc = await legal.GetAsync(id, scope, forUpdate: true, ct);
        if (doc is null) return (false, NotFound);
        if (doc.Status != LegalDocumentStatuses.Draft) return (false, Frozen);

        await legal.DeleteDraftAsync(id, scope, ct);
        await audit.RecordAsync(actor, "legal.draft", "legal_document", id,
            $"Deleted a draft of the {LegalDocumentKinds.Label(doc.Kind).ToLowerInvariant()}",
            new { documentId = id, kind = doc.Kind, change = "deleted" }, scope, ct);
        await scope.CommitAsync(ct);
        return (true, null);
    }

    public async Task<(AdminLegalDocumentDto? Document, AdminRefusal? Refusal)> PublishAsync(
        StaffActor actor, string id, PublishLegalRequest request, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        var now = Ids.Now();
        await using var scope = await unitOfWork.BeginAsync(ct);
        var doc = await legal.GetAsync(id, scope, forUpdate: true, ct);
        if (doc is null) return (null, NotFound);
        if (doc.Status != LegalDocumentStatuses.Draft) return (null, Frozen);
        if (string.IsNullOrWhiteSpace(doc.Body))
            return (null, new AdminRefusal(AdminFailure.Conflict, "The draft has no text"));

        var published = await legal.ListPublishedAsync(doc.Kind, doc.Language, scope, ct);
        var effectiveAt = request.EffectiveAt ?? now;
        if (published.Count > 0 && effectiveAt < published.Max(p => p.EffectiveAt!.Value))
            return (null, new AdminRefusal(AdminFailure.Conflict,
                "A version cannot take effect before the version published before it"));

        // The first version is what everyone accepts first: always material.
        var material = request.MaterialChange || published.Count == 0;
        var summary = request.ChangeSummary?.Trim() ?? doc.ChangeSummary;
        if (!material && summary.Length == 0)
            return (null, new AdminRefusal(AdminFailure.Conflict,
                "Say what a correction changed: people who accepted the last version are not asked again"));

        var approved = request.LegalReview == LegalReview.Approved;
        var reference = approved ? request.ApprovalReference!.Trim() : "";

        var version = await legal.PublishAsync(id, request.LegalReview!, reference, material, summary, effectiveAt, now, actor.UserId, scope, ct);
        if (version is null) return (null, Frozen);

        await audit.RecordAsync(actor, "legal.publish", "legal_document", id,
            $"Published version {version} of the {LegalDocumentKinds.Label(doc.Kind).ToLowerInvariant()} ({(approved ? "approved by a lawyer" : "pending legal review")})",
            new
            {
                documentId = id, kind = doc.Kind, language = doc.Language, version, legalReview = request.LegalReview,
                approvalReference = reference, materialChange = material, effectiveAt,
            }, scope, ct);
        await scope.CommitAsync(ct);
        return (await FullAsync(id, ct), null);
    }

    public async Task<(AdminLegalOutstandingPage? Page, AdminRefusal? Refusal)> OutstandingAsync(
        string callerId, string kind, int offset, int limit, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);
        if (!Owed.Contains(kind)) return (null, new AdminRefusal(AdminFailure.NotFound, "Only the terms and the privacy notice are owed"));

        if (await RequirementAsync(kind, Ids.Now(), null, ct) is not { } requirement)
            return (new AdminLegalOutstandingPage(kind, null, 0, []), null);

        var required = requirement.Required.Version!.Value;
        var rows = await legal.ListOutstandingAsync(kind, policy.Language, required, Math.Max(0, offset), Math.Clamp(limit, 1, 100), ct);
        await access.RecordAsync(callerId, StaffAccessKinds.LegalOutstanding, rows.Select(r => r.UserId), filters: new Dictionary<string, object?>
        {
            ["kind"] = kind, ["offset"] = offset > 0 ? offset : null,
        }, ct: ct);
        return (new AdminLegalOutstandingPage(kind, required,
            await legal.CountOutstandingAsync(kind, policy.Language, required, ct),
            [.. rows.Select(r => new AdminLegalOutstandingRow(r.UserId, r.Name, r.CreatedAt, r.LastLoginAt))]), null);
    }

    public async Task<(AdminUserLegalDto? Records, AdminRefusal? Refusal)> UserRecordsAsync(
        StaffActor actor, string userId, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);
        var consents = await legal.ListConsentsAsync(userId, ct);
        await access.RecordAsync(actor.UserId, StaffAccessKinds.UserLegal, [userId], userId, ct: ct);
        return (new AdminUserLegalDto(
            [.. (await legal.ListAcceptancesAsync(userId, ct)).Select(ToDto)],
            [.. (await legal.ListAcknowledgementsAsync(userId, ct)).Select(ToDto)],
            [.. consents.Select(c => new ConsentRecordDto(c.Id, c.Purpose, c.NoticeVersion, c.GrantedAt, c.Source, c.WithdrawnAt, c.WithdrawalSource))]), null);
    }

    // ── Shapes ───────────────────────────────────────────────────────────

    private static readonly AdminRefusal NotFound = new(AdminFailure.NotFound, "Legal document not found");

    private static readonly AdminRefusal Frozen = new(AdminFailure.Conflict,
        "A published version cannot be changed. Start a new draft instead.");

    private async Task<AdminLegalDocumentDto?> FullAsync(string id, CancellationToken ct)
    {
        var doc = await legal.GetAsync(id, ct: ct);
        if (doc is null) return null;
        var now = Ids.Now();
        var current = doc.Language == policy.Language ? (await RequirementAsync(doc.Kind, now, null, ct))?.Current : null;
        return new AdminLegalDocumentDto(Row(doc, StatusOf(doc, current, now)), doc.Body);
    }

    private static AdminLegalDocumentRow Row(LegalDocumentEntity d, string status) => new(
        d.Id, d.Kind, d.Language, d.Version, d.Title, status, d.LegalReview, d.ApprovalReference, d.MaterialChange,
        d.ChangeSummary, d.EffectiveAt, d.CreatedAt, d.CreatedByName, d.UpdatedAt, d.PublishedAt, d.PublishedByName, d.Recorded);

    private static LegalDocumentSummaryDto Summary(LegalDocumentEntity d, string status) => new(
        d.Id, d.Kind, d.Language, d.Version!.Value, d.Title, status, d.LegalReview, d.MaterialChange, d.ChangeSummary,
        d.EffectiveAt!.Value, d.PublishedAt!.Value);

    private static TermsAcceptanceDto ToDto(TermsAcceptanceEntity a)
        => new(a.DocumentId, a.Kind, a.Version, a.Title, a.AcceptedAt, a.Source, a.ConfirmedMinimumAge);

    private static NoticeAcknowledgementDto ToDto(NoticeAcknowledgementEntity a)
        => new(a.DocumentId, a.Version, a.Title, a.ShownAt, a.AcknowledgedAt, a.Source);
}
