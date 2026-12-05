using Leash.Core.Configuration;
using Leash.Core.Email;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Privacy;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Security;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace Leash.Core.Services;

/// <summary>See <see cref="IPrivacyService"/>.</summary>
public sealed class PrivacyService(
    IPrivacyRepository privacy,
    IVerificationTokenRepository tokens,
    IErasureService erasure,
    IActivityLog activity,
    IAuditLog audit,
    IStaffAccessLog access,
    StaffGate gate,
    IUnitOfWork unitOfWork,
    IMailer mailer,
    AppOrigin origin,
    ILogger<PrivacyService> log) : IPrivacyService
{
    /// <summary>Long enough for an email to sit unread overnight, as with verifying an address.</summary>
    public static readonly TimeSpan ChangeEmailTtl = TimeSpan.FromHours(24);

    public static readonly string[] Formats = ["json", "html"];

    // ── The person ───────────────────────────────────────────────────────

    public async Task<PrivacyOverviewDto?> OverviewAsync(string userId, CancellationToken ct = default)
    {
        var subject = await privacy.GetSubjectAsync(userId, ct: ct);
        if (subject is null) return null;

        var now = Ids.Now();
        var requests = await privacy.ListForUserAsync(userId, ct);
        return new PrivacyOverviewDto(
            subject.Email, subject.PendingEmail, subject.RestrictedAt, subject.ObjectedTo,
            subject.PasswordHash is null ? "recent_sign_in" : "password",
            IsRecent(subject.LastLoginAt, now),
            [.. requests.Select(r => r.ToDto(now))]);
    }

    public async Task<(PrivacyRequestDto? Request, PrivacyRefusal? Refusal)> RequestAsync(
        string userId, CreatePrivacyRequest request, CancellationToken ct = default)
    {
        var now = Ids.Now();
        var export = PrivacyRequestTypes.IsExport(request.Type);
        PrivacyRequestEntity row;

        await using (var scope = await unitOfWork.BeginAsync(ct))
        {
            var subject = await privacy.GetSubjectAsync(userId, scope, forUpdate: true, ct);
            if (subject is null || subject.Status != AccountStatus.Active)
                return (null, new PrivacyRefusal(PrivacyFailure.NotFound, "Account not found"));

            // A copy of everything is the most useful thing a session left open
            // on a shared computer could hand over: prove it is you first.
            if (export && Reauthenticate(subject, request.Password, now) is { } refusal) return (null, refusal);

            if (!export && (await privacy.ListForUserAsync(userId, ct))
                    .Any(r => r.Type == request.Type && r.Status == PrivacyRequestStatuses.Open))
                return (null, new PrivacyRefusal(PrivacyFailure.Conflict,
                    "You already have one of these waiting. We'll answer it, or you can withdraw it and ask again."));

            row = new PrivacyRequestEntity
            {
                Id = Ids.New("prq"),
                UserId = userId,
                ContactEmail = subject.Email,
                Type = request.Type,
                Channel = PrivacyChannels.SelfService,
                Details = request.Details?.Trim() ?? "",
                ReceivedAt = now,
                // Signed in, and for a download re-authenticated: that is the identity check.
                IdentityStatus = IdentityStatuses.Verified,
                DueAt = PrivacyDeadlines.Due(now),
                CreatedBy = userId,
                CreatedAt = now,
            };

            if (export)
            {
                // One live download per person and kind: asking again closes the last.
                await privacy.CloseDownloadsAsync(userId, request.Type, now, scope, ct);
                row.Status = PrivacyRequestStatuses.Completed;
                row.RespondedAt = now;
                row.AvailableUntil = now + PrivacyDeadlines.DownloadWindow;
                row.Outcome = "Ready to download";
            }

            await privacy.InsertAsync(row, scope, ct);
            await activity.RecordAsync(new ActivityEntry(
                ActivityActions.PrivacyRequested, ActivityActor.Account(userId), "privacy_request", row.Id,
                RequestedSummary(request.Type), Metadata: new { type = request.Type, requestId = row.Id }), scope, ct);
            await scope.CommitAsync(ct);
        }

        return (row.ToDto(now), null);
    }

    public async Task<(PrivacyRequestDto? Request, PrivacyRefusal? Refusal)> WithdrawAsync(
        string userId, string requestId, CancellationToken ct = default)
    {
        var now = Ids.Now();
        await using var scope = await unitOfWork.BeginAsync(ct);
        var row = await privacy.GetAsync(requestId, scope, forUpdate: true, ct);
        if (row is null || row.UserId != userId) return (null, new PrivacyRefusal(PrivacyFailure.NotFound, "Request not found"));
        if (row.Status != PrivacyRequestStatuses.Open)
            return (null, new PrivacyRefusal(PrivacyFailure.Conflict, "This request has already been answered"));

        row.Status = PrivacyRequestStatuses.Withdrawn;
        row.RespondedAt = now;
        row.Outcome = "Withdrawn by you";
        await privacy.UpdateAsync(row, scope, ct);
        await scope.CommitAsync(ct);
        return (row.ToDto(now), null);
    }

    public async Task<(ExportFile? File, PrivacyRefusal? Refusal)> DownloadAsync(
        string userId, string requestId, string format, CancellationToken ct = default)
    {
        if (!Formats.Contains(format)) return (null, new PrivacyRefusal(PrivacyFailure.Invalid, "Choose json or html"));

        var now = Ids.Now();
        var row = await privacy.GetAsync(requestId, ct: ct);
        if (row is null || row.UserId != userId || !PrivacyRequestTypes.IsExport(row.Type)
            || row.Status != PrivacyRequestStatuses.Completed)
            return (null, new PrivacyRefusal(PrivacyFailure.NotFound, "Download not found"));
        if (!row.Downloadable(now))
            return (null, new PrivacyRefusal(PrivacyFailure.Expired,
                "This download is no longer available. Ask for a new copy: it's ready straight away."));

        var subject = await privacy.GetSubjectAsync(userId, ct: ct);
        if (subject is null || subject.Status != AccountStatus.Active)
            return (null, new PrivacyRefusal(PrivacyFailure.NotFound, "Account not found"));

        var file = await BuildAsync(subject, row.Type, format, now, ct);

        await using var scope = await unitOfWork.BeginAsync(ct);
        await privacy.MarkDownloadedAsync(row.Id, now, scope, ct);
        await activity.RecordAsync(new ActivityEntry(
            ActivityActions.DataDownloaded, ActivityActor.Account(userId), "privacy_request", row.Id,
            "{actor} downloaded a copy of their data", Metadata: new { type = row.Type, format, requestId = row.Id }), scope, ct);
        await scope.CommitAsync(ct);
        return (file, null);
    }

    public async Task<(EmailChangeStartedDto? Started, PrivacyRefusal? Refusal)> ChangeEmailAsync(
        string userId, ChangeEmailRequest request, CancellationToken ct = default)
    {
        var now = Ids.Now();
        var email = EmailAddress.Normalize(request.NewEmail);
        var raw = LinkTokens.NewRaw();
        string name;

        await using (var scope = await unitOfWork.BeginAsync(ct))
        {
            var subject = await privacy.GetSubjectAsync(userId, scope, forUpdate: true, ct);
            if (subject is null || subject.Status != AccountStatus.Active)
                return (null, new PrivacyRefusal(PrivacyFailure.NotFound, "Account not found"));

            // Whoever controls the address can reset the password: changing it is
            // taking the account, so the session alone is not enough.
            if (Reauthenticate(subject, request.Password, now) is { } refusal) return (null, refusal);

            if (email == subject.Email)
                return (null, new PrivacyRefusal(PrivacyFailure.Conflict, "That's already your email"));
            if (await privacy.EmailTakenAsync(email, userId, scope, ct))
                return (null, new PrivacyRefusal(PrivacyFailure.Conflict, "Another account already uses that email"));

            await privacy.SetPendingEmailAsync(userId, email, scope, ct);
            // Replaces any earlier link: only the newest address can be confirmed.
            await tokens.CreateAsync(Ids.New("tok"), userId, LinkTokens.Hash(raw), TokenTypes.ChangeEmail,
                now + ChangeEmailTtl, now, scope, ct);
            await activity.RecordAsync(new ActivityEntry(
                ActivityActions.EmailChangeRequested, ActivityActor.Account(userId), "user", userId,
                "{actor} asked to change their email"), scope, ct);

            name = subject.Name;
            await scope.CommitAsync(ct);
        }

        var link = origin.Url($"/confirm-email{LinkTokens.Fragment(raw)}");
        await SendAsync(email, "Confirm your new Leash email", () => MailTemplates.Action(
            "Confirm your new email",
            $"Hi {FirstName(name)}, confirm this is the address you want to use for Leash. Until you do, we keep using your current one. The link works for 24 hours.",
            link, "Confirm my email"), ct);
        return (new EmailChangeStartedDto(email, link), null);
    }

    public async Task CancelEmailChangeAsync(string userId, CancellationToken ct = default)
    {
        await using var scope = await unitOfWork.BeginAsync(ct);
        await privacy.SetPendingEmailAsync(userId, null, scope, ct);
        await scope.CommitAsync(ct);
    }

    public async Task<ConfirmEmailOutcome> ConfirmEmailAsync(string rawToken, CancellationToken ct = default)
    {
        var now = Ids.Now();
        string oldEmail, name;

        await using (var scope = await unitOfWork.BeginAsync(ct))
        {
            var token = await tokens.ConsumeAsync(LinkTokens.Hash(rawToken), scope, ct);
            if (token is null || token.Type != TokenTypes.ChangeEmail || token.ExpiresAt <= now)
                return ConfirmEmailOutcome.InvalidLink;

            var subject = await privacy.GetSubjectAsync(token.Identifier, scope, forUpdate: true, ct);
            if (subject is null || subject.Status != AccountStatus.Active || subject.PendingEmail is null)
                return ConfirmEmailOutcome.InvalidLink;

            // The unique index would refuse it anyway; this says why.
            if (await privacy.EmailTakenAsync(subject.PendingEmail, subject.Id, scope, ct))
            {
                await privacy.SetPendingEmailAsync(subject.Id, null, scope, ct);
                await scope.CommitAsync(ct);
                return ConfirmEmailOutcome.Taken;
            }

            await privacy.ApplyPendingEmailAsync(subject.Id, scope, ct);
            await activity.RecordAsync(new ActivityEntry(
                ActivityActions.EmailChanged, ActivityActor.Account(subject.Id), "user", subject.Id,
                "{actor} changed their email"), scope, ct);

            oldEmail = subject.Email;
            name = subject.Name;
            await scope.CommitAsync(ct);
        }

        // The old address hears of it, without the new one: if this was not
        // them, it is the way they find out.
        await SendAsync(oldEmail, "Your Leash email was changed", () => MailTemplates.Notice(
            "Your Leash email was changed",
            $"Hi {FirstName(name)}, the email on your Leash account was just changed, and this address is no longer used for it.",
            "If you didn't do this, contact us straight away and we'll help you get your account back."), ct);
        return ConfirmEmailOutcome.Changed;
    }

    // ── Staff ────────────────────────────────────────────────────────────

    public async Task<(AdminPrivacyPage? Page, AdminRefusal? Refusal)> SearchAsync(
        string callerId, AdminPrivacyQuery query, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);
        var page = await privacy.SearchAsync(query, Ids.Now(), ct);
        await access.RecordAsync(callerId, StaffAccessKinds.PrivacyRequests, page.Items.Select(r => r.UserId), filters: new Dictionary<string, object?>
        {
            ["status"] = query.Status, ["type"] = query.Type, ["userId"] = query.UserId, ["page"] = query.Page > 1 ? query.Page : null,
        }, rowCount: page.Items.Count, ct: ct);
        return (page, null);
    }

    public async Task<(AdminPrivacyRequestDto? Request, AdminRefusal? Refusal)> GetAsync(
        StaffActor actor, string requestId, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);

        await using var scope = await unitOfWork.BeginAsync(ct);
        var row = await privacy.GetAsync(requestId, scope, ct: ct);
        if (row is null) return (null, NotFound);

        await audit.RecordAsync(actor, "privacy.view", "privacy_request", row.Id, $"Opened privacy request {row.Id}",
            new { requestId = row.Id, type = row.Type }, scope, ct, subjectUserId: row.UserId,
            activitySummary: row.UserId is null ? "{actor} opened a privacy request" : null);
        await scope.CommitAsync(ct);
        await access.RecordAsync(actor.UserId, StaffAccessKinds.PrivacyRequest, [row.UserId], row.Id, ct: ct);
        return (row.ToAdminDto(Ids.Now()), null);
    }

    public async Task<(AdminPrivacyRequestDto? Request, AdminRefusal? Refusal)> RecordAsync(
        StaffActor actor, AdminCreatePrivacyRequest request, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);

        var now = Ids.Now();
        var receivedAt = (request.ReceivedAt ?? now).ToUniversalTime();
        if (receivedAt > now)
            return (null, new AdminRefusal(AdminFailure.Conflict, "A request can't have been received in the future"));

        string id;
        await using (var scope = await unitOfWork.BeginAsync(ct))
        {
            var contact = string.IsNullOrWhiteSpace(request.ContactEmail) ? null : EmailAddress.Normalize(request.ContactEmail);
            if (request.UserId is { Length: > 0 } userId)
            {
                var subject = await privacy.GetSubjectAsync(userId, scope, ct: ct);
                if (subject is null) return (null, new AdminRefusal(AdminFailure.NotFound, "That user no longer exists"));
                contact ??= subject.Email;
            }

            var row = new PrivacyRequestEntity
            {
                Id = Ids.New("prq"),
                UserId = string.IsNullOrEmpty(request.UserId) ? null : request.UserId,
                ContactEmail = contact ?? "",
                Type = request.Type,
                Channel = request.Channel,
                Details = request.Details?.Trim() ?? "",
                ReceivedAt = receivedAt,
                // The clock runs from receipt, not from when it was typed in.
                DueAt = PrivacyDeadlines.Due(receivedAt),
                CreatedBy = actor.UserId,
                CreatedAt = now,
            };
            await privacy.InsertAsync(row, scope, ct);
            await audit.RecordAsync(actor, "privacy.record", "privacy_request", row.Id,
                $"Recorded a {row.Type} request ({row.Channel})", new { requestId = row.Id, type = row.Type, channel = row.Channel },
                scope, ct, subjectUserId: row.UserId,
                activitySummary: row.UserId is null ? "{actor} recorded a privacy request" : null);
            await scope.CommitAsync(ct);
            id = row.Id;
        }

        return (await AdminDtoAsync(id, ct), null);
    }

    public async Task<(AdminPrivacyRequestDto? Request, AdminRefusal? Refusal)> ApplyAsync(
        StaffActor actor, string requestId, AdminPrivacyActionRequest action, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);

        // Erasure runs through the erasure job, in its own transactions; the
        // request is closed after it, from a fresh read (the job empties the
        // request's own contact address and details).
        if (action.Action == "complete")
        {
            var peek = await privacy.GetAsync(requestId, ct: ct);
            if (peek is { Type: PrivacyRequestTypes.Erasure, Status: PrivacyRequestStatuses.Open })
            {
                if (Completable(peek) is { } blocked) return (null, blocked);
                var reason = string.IsNullOrWhiteSpace(action.Reason) ? null : $"Privacy request {peek.Id}: {action.Reason.Trim()}";
                var (_, erasureRefusal) = await erasure.EraseAsStaffAsync(actor, peek.UserId!, reason, ct);
                if (erasureRefusal is not null && erasureRefusal.Kind != ErasureFailure.AlreadyRequested)
                    return (null, new AdminRefusal(
                        erasureRefusal.Kind == ErasureFailure.NotFound ? AdminFailure.NotFound
                        : erasureRefusal.Kind == ErasureFailure.LastAdmin ? AdminFailure.LastAdmin : AdminFailure.Conflict,
                        erasureRefusal.Message) { Blockers = erasureRefusal.Blockers });
            }
        }

        var now = Ids.Now();
        Notice? notice = null;
        await using (var scope = await unitOfWork.BeginAsync(ct))
        {
            var row = await privacy.GetAsync(requestId, scope, forUpdate: true, ct);
            if (row is null) return (null, NotFound);

            var open = row.Status == PrivacyRequestStatuses.Open;
            object? note = null;
            switch (action.Action)
            {
                case "verify_identity" or "identity_failed":
                    if (!open) return (null, Answered);
                    row.IdentityStatus = action.Action == "verify_identity" ? IdentityStatuses.Verified : IdentityStatuses.Failed;
                    break;

                case "assign":
                    if (!open) return (null, Answered);
                    row.AssignedTo = actor.UserId;
                    break;

                case "extend":
                    if (!open) return (null, Answered);
                    if (row.ExtendedAt is not null)
                        return (null, new AdminRefusal(AdminFailure.Conflict, "This request has already been extended once"));
                    if (string.IsNullOrWhiteSpace(action.Reason))
                        return (null, new AdminRefusal(AdminFailure.Conflict, "Say why more time is needed: the person is told"));
                    row.ExtendedAt = now;
                    row.ExtensionReason = action.Reason.Trim();
                    row.DueAt = PrivacyDeadlines.Extended(row.ReceivedAt);
                    notice = new Notice("We need a little longer to answer your request",
                        $"We've received your {Label(row.Type)} request and need more time to answer it fully. We'll answer by {row.DueAt:d MMMM yyyy}.",
                        $"Why: {row.ExtensionReason}");
                    note = row.ExtensionReason;
                    break;

                case "complete":
                    if (!open) return (null, Answered);
                    if (Completable(row) is { } blocked) return (null, blocked);
                    if (await CompleteAsync(row, action, now, scope, ct) is { } failed) return (null, failed);
                    note = action.Outcome;
                    notice = new Notice("We've answered your privacy request",
                        $"Your {Label(row.Type)} request has been answered.", row.Outcome);
                    break;

                case "refuse":
                    if (!open) return (null, Answered);
                    if (string.IsNullOrWhiteSpace(action.Reason))
                        return (null, new AdminRefusal(AdminFailure.Conflict, "Give the reason: the person is told it, and how to complain"));
                    row.Status = PrivacyRequestStatuses.Refused;
                    row.RespondedAt = now;
                    row.Outcome = action.Reason.Trim();
                    notice = new Notice("About your privacy request",
                        $"We can't do what your {Label(row.Type)} request asked.", $"Why: {row.Outcome}",
                        "If you disagree, you can complain to your data protection authority.");
                    note = row.Outcome;
                    break;

                case "lift_restriction":
                    if (row.Type != PrivacyRequestTypes.Restriction || row.UserId is null || row.UserRestrictedAt is null)
                        return (null, new AdminRefusal(AdminFailure.Conflict, "This account is not restricted"));
                    await privacy.SetRestrictedAsync(row.UserId, null, scope, ct);
                    notice = new Notice("Your restriction has been lifted",
                        "The restriction you asked us to put on the use of your data has been lifted. The law asks us to tell you when this happens.");
                    break;

                default:
                    return (null, new AdminRefusal(AdminFailure.Conflict, $"Unknown action \"{action.Action}\""));
            }

            await privacy.UpdateAsync(row, scope, ct);
            await audit.RecordAsync(actor, "privacy.update", "privacy_request", row.Id, $"{action.Action} on privacy request {row.Id}",
                note is null ? new { requestId = row.Id, action = action.Action, purpose = action.Purpose }
                             : new { requestId = row.Id, action = action.Action, purpose = action.Purpose, note },
                scope, ct, subjectUserId: row.UserId,
                activitySummary: row.UserId is null ? "{actor} updated a privacy request" : null);
            await scope.CommitAsync(ct);

            if (notice is not null) notice = notice with { To = Recipient(row) };
        }

        if (notice is { To: { Length: > 0 } to })
            await SendAsync(to, notice.Title, () => MailTemplates.Notice(notice.Title, notice.Paragraphs), ct);
        return (await AdminDtoAsync(requestId, ct), null);
    }

    public async Task<(ExportFile? File, AdminRefusal? Refusal)> ExportAsync(
        StaffActor actor, string requestId, string format, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);
        if (!Formats.Contains(format)) return (null, new AdminRefusal(AdminFailure.Conflict, "Choose json or html"));

        var row = await privacy.GetAsync(requestId, ct: ct);
        if (row is null) return (null, NotFound);
        if (!PrivacyRequestTypes.IsExport(row.Type) || row.UserId is null)
            return (null, new AdminRefusal(AdminFailure.Conflict, "Only an access or portability request for an account has a download"));
        if (row.IdentityStatus != IdentityStatuses.Verified)
            return (null, new AdminRefusal(AdminFailure.Conflict, "Check who is asking first: a copy goes only to the person it is about"));

        var subject = await privacy.GetSubjectAsync(row.UserId, ct: ct);
        if (subject is null || subject.Status == AccountStatus.Deleted)
            return (null, new AdminRefusal(AdminFailure.NotFound, "This account no longer exists"));

        var now = Ids.Now();
        var file = await BuildAsync(subject, row.Type, format, now, ct);

        await using var scope = await unitOfWork.BeginAsync(ct);
        await audit.RecordAsync(actor, "privacy.export", "privacy_request", row.Id, $"Downloaded the data for privacy request {row.Id}",
            new { requestId = row.Id, type = row.Type, format }, scope, ct, subjectUserId: row.UserId);
        await scope.CommitAsync(ct);
        await access.RecordAsync(actor.UserId, StaffAccessKinds.PrivacyExport, [row.UserId], row.Id,
            new Dictionary<string, object?> { ["format"] = format }, ct: ct);
        return (file, null);
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private static readonly AdminRefusal NotFound = new(AdminFailure.NotFound, "Request not found");
    private static readonly AdminRefusal Answered = new(AdminFailure.Conflict, "This request has already been answered");

    private sealed record Notice(string Title, params string[] Paragraphs)
    {
        public string To { get; init; } = "";
    }

    /// <summary>What completing needs, whatever the type: a person shown to be who they say.</summary>
    private static AdminRefusal? Completable(PrivacyRequestEntity row)
    {
        if (row.IdentityStatus != IdentityStatuses.Verified)
            return new AdminRefusal(AdminFailure.Conflict, "Check who is asking first: mark their identity verified");
        if (row.UserId is null && row.Type is not (PrivacyRequestTypes.Access or PrivacyRequestTypes.Portability or PrivacyRequestTypes.Rectification))
            return new AdminRefusal(AdminFailure.Conflict, "This request isn't linked to an account, so there's nothing to apply it to. Refuse it, with the reason, if we hold nothing.");
        return null;
    }

    /// <summary>The type's own effect, in the action's transaction. Erasure has already run.</summary>
    private async Task<AdminRefusal?> CompleteAsync(
        PrivacyRequestEntity row, AdminPrivacyActionRequest action, DateTimeOffset now, ITransactionScope scope, CancellationToken ct)
    {
        var outcome = action.Outcome?.Trim();
        switch (row.Type)
        {
            case PrivacyRequestTypes.Access or PrivacyRequestTypes.Portability when row.UserId is not null:
                await privacy.CloseDownloadsAsync(row.UserId, row.Type, now, scope, ct);
                row.AvailableUntil = now + PrivacyDeadlines.DownloadWindow;
                row.Outcome = string.IsNullOrEmpty(outcome) ? "Ready to download" : outcome;
                break;

            case PrivacyRequestTypes.Erasure:
                row.Outcome = string.IsNullOrEmpty(outcome) ? "Account and data deleted" : outcome;
                break;

            case PrivacyRequestTypes.Restriction:
                await privacy.SetRestrictedAsync(row.UserId!, now, scope, ct);
                row.Outcome = string.IsNullOrEmpty(outcome) ? "Restricted: we keep your data but no longer use it beyond serving you" : outcome;
                break;

            case PrivacyRequestTypes.Objection:
                if (action.Purpose is not { } purpose || !ObjectablePurposes.All.Contains(purpose))
                    return new AdminRefusal(AdminFailure.Conflict, $"Say which purpose the objection is upheld for: {string.Join(", ", ObjectablePurposes.All)}");
                await privacy.AddObjectionAsync(row.UserId!, purpose, scope, ct);
                row.Outcome = string.IsNullOrEmpty(outcome) ? $"Upheld: we no longer use your data for {Purposes.All.First(p => p.Id == purpose).Name.ToLowerInvariant()}" : outcome;
                break;

            default:
                // Rectification, or an export for someone without an account:
                // the work was done elsewhere, so say what it was.
                if (string.IsNullOrEmpty(outcome))
                    return new AdminRefusal(AdminFailure.Conflict, "Say what was done: the person is told it");
                row.Outcome = outcome;
                break;
        }

        row.Status = PrivacyRequestStatuses.Completed;
        row.RespondedAt = now;
        return null;
    }

    private PrivacyRefusal? Reauthenticate(PrivacySubjectEntity subject, string? password, DateTimeOffset now)
    {
        if (subject.PasswordHash is not null)
            return password is { Length: > 0 } && Passwords.Verify(password, subject.PasswordHash)
                ? null
                : new PrivacyRefusal(PrivacyFailure.WrongPassword, "That password isn't right");
        return IsRecent(subject.LastLoginAt, now)
            ? null
            : new PrivacyRefusal(PrivacyFailure.SignInAgain, "For your security, sign out and sign in again, then try within 10 minutes.");
    }

    private static bool IsRecent(DateTimeOffset? lastLoginAt, DateTimeOffset now)
        => lastLoginAt is { } at && now - at <= ErasureService.RecentSignIn;

    private async Task<ExportFile> BuildAsync(
        PrivacySubjectEntity subject, string type, string format, DateTimeOffset now, CancellationToken ct)
    {
        var kind = type == PrivacyRequestTypes.Portability ? ExportKind.Portability : ExportKind.Access;
        var sections = await privacy.ReadExportAsync(subject.Id, kind, ct);
        var header = new ExportHeader(subject.Id, subject.Name, kind, now);
        var stem = $"leash-{(kind == ExportKind.Portability ? "portable-data" : "your-data")}-{now:yyyy-MM-dd}";
        return format == "html"
            ? new ExportFile(ExportDocument.Html(header, sections), "text/html; charset=utf-8", stem + ".html")
            : new ExportFile(ExportDocument.Json(header, sections), "application/json", stem + ".json");
    }

    private async Task<AdminPrivacyRequestDto?> AdminDtoAsync(string id, CancellationToken ct)
        => (await privacy.GetAsync(id, ct: ct))?.ToAdminDto(Ids.Now());

    /// <summary>Where to tell the person: the address they wrote from, else the account's. Never an erased placeholder.</summary>
    private static string Recipient(PrivacyRequestEntity row)
    {
        var to = row.ContactEmail is { Length: > 0 } c ? c : row.UserEmail ?? "";
        return to.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase) ? "" : to;
    }

    private static string RequestedSummary(string type) => type switch
    {
        PrivacyRequestTypes.Access => "{actor} asked for a copy of their data",
        PrivacyRequestTypes.Portability => "{actor} asked for their data to take elsewhere",
        PrivacyRequestTypes.Rectification => "{actor} asked for their data to be corrected",
        PrivacyRequestTypes.Restriction => "{actor} asked for the use of their data to be restricted",
        PrivacyRequestTypes.Objection => "{actor} objected to a use of their data",
        _ => "{actor} made a privacy request",
    };

    private static string Label(string type) => type switch
    {
        PrivacyRequestTypes.Access => "access",
        PrivacyRequestTypes.Portability => "data portability",
        PrivacyRequestTypes.Rectification => "correction",
        PrivacyRequestTypes.Erasure => "deletion",
        PrivacyRequestTypes.Restriction => "restriction",
        PrivacyRequestTypes.Objection => "objection",
        _ => "privacy",
    };

    /// <summary>Best effort: what was done stands whether or not the mail goes.</summary>
    private async Task SendAsync(string to, string subject, Func<(string Html, string Text)> body, CancellationToken ct)
    {
        try
        {
            var (html, text) = body();
            await mailer.SendAsync(new MailMessage(to, subject, html, text), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "A privacy email could not be sent ({Subject})", subject);
        }
    }

    private static string FirstName(string name)
        => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}
