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

/// <summary>See <see cref="IErasureService"/>.</summary>
public sealed class ErasureService(
    IErasureRepository erasures,
    IAdminRepository admin,
    IRefreshTokenRepository refreshTokens,
    IVerificationTokenRepository tokens,
    IErasureRunner runner,
    IActivityLog activity,
    IAuditLog audit,
    IStaffAccessLog access,
    StaffGate gate,
    IUnitOfWork unitOfWork,
    IMailer mailer,
    AppOrigin origin,
    ILogger<ErasureService> log) : IErasureService
{
    /// <summary>
    /// How recent a sign-in must be to stand in for a password, for an account
    /// that has none (Google only). Signing in again is the re-authentication.
    /// </summary>
    public static readonly TimeSpan RecentSignIn = TimeSpan.FromMinutes(10);

    public async Task<ErasureOverviewDto?> OverviewAsync(string userId, CancellationToken ct = default)
    {
        await using var scope = await unitOfWork.BeginAsync(ct);
        var subject = await erasures.LockSubjectAsync(userId, scope, ct);
        if (subject is null) return null;

        var blockers = await erasures.FindBlockersAsync(userId, scope, ct);
        return new ErasureOverviewDto(
            blockers,
            subject.PasswordHash is null ? "recent_sign_in" : "password",
            IsRecent(subject.LastLoginAt));
    }

    public async Task<(ErasureJobDto? Job, string? CancelLink, ErasureRefusal? Refusal)> RequestAsync(
        string userId, ErasureRequest request, CancellationToken ct = default)
    {
        var now = Ids.Now();
        var window = request.When == ErasureWhen.InSevenDays;

        ErasureJobEntity job;
        string? rawToken = null;
        string email, name;

        await using (var scope = await unitOfWork.BeginAsync(ct))
        {
            // The admins' lock first, as every path that can take an admin away
            // does, so two of them never wait on each other in opposite orders.
            var admins = await admin.LockActiveAdminsAsync(scope, ct);

            var subject = await erasures.LockSubjectAsync(userId, scope, ct);
            if (subject is null) return (null, null, new ErasureRefusal(ErasureFailure.NotFound, "No such account"));
            if (subject.Status != AccountStatus.Active)
                return (null, null, new ErasureRefusal(ErasureFailure.AlreadyRequested, "This account is already being deleted"));

            // Re-authentication: a session left open on a shared computer is not
            // enough to delete somebody's account.
            if (subject.PasswordHash is not null)
            {
                if (request.Password is not { Length: > 0 } password || !Passwords.Verify(password, subject.PasswordHash))
                    return (null, null, new ErasureRefusal(ErasureFailure.WrongPassword, "That password isn't right"));
            }
            else if (!IsRecent(subject.LastLoginAt, now))
            {
                return (null, null, new ErasureRefusal(ErasureFailure.SignInAgain,
                    "For your security, sign out and sign in again, then delete your account within 10 minutes."));
            }

            if (admins.Contains(userId) && admins.Count <= 1)
                return (null, null, new ErasureRefusal(ErasureFailure.LastAdmin,
                    "You're the only admin. Give another account the admin role first."));

            var blockers = await erasures.FindBlockersAsync(userId, scope, ct);
            if (blockers.Count > 0)
                return (null, null, new ErasureRefusal(ErasureFailure.Blocked,
                    "Some things need to finish before your account can be deleted", blockers));

            job = NewJob(userId, ErasureSources.Self, userId, now, window ? now + ErasureWhen.Window : now, subject);
            await RestrictAsync(job, scope, ct);

            await activity.RecordAsync(new ActivityEntry(
                ActivityActions.ErasureRequested, ActivityActor.Account(userId), "user", userId,
                window ? "{actor} asked for their account to be deleted in 7 days" : "{actor} asked for their account to be deleted now",
                Metadata: new { when = request.When, jobId = job.Id }), scope, ct);

            // The way back during the window: the account cannot sign in, so
            // the emailed link is the only door. It expires when the work starts.
            if (window)
            {
                rawToken = LinkTokens.NewRaw();
                await tokens.CreateAsync(
                    Ids.New("tok"), userId, LinkTokens.Hash(rawToken), TokenTypes.CancelErasure,
                    job.DueAt, now, scope, ct);
            }

            email = subject.Email;
            name = subject.Name;
            await scope.CommitAsync(ct);
        }

        if (rawToken is null)
            return (await runner.RunNowAsync(job.Id, ct), null, null);

        var link = origin.Url($"/cancel-deletion{LinkTokens.Fragment(rawToken)}");
        await SendScheduledAsync(email, name, job.DueAt, link, ct);
        return (await JobDtoAsync(job.Id, ct), link, null);
    }

    public async Task<CancelErasureOutcome> CancelByTokenAsync(string rawToken, CancellationToken ct = default)
    {
        var now = Ids.Now();
        await using var scope = await unitOfWork.BeginAsync(ct);

        // Spent whatever happens next; a refusal below rolls the spend back
        // with everything else, so a "too late" link stays as useless as it is.
        var token = await tokens.ConsumeAsync(LinkTokens.Hash(rawToken), scope, ct);
        if (token is null || token.Type != TokenTypes.CancelErasure || token.ExpiresAt <= now)
            return CancelErasureOutcome.InvalidLink;

        var job = await erasures.GetOpenJobAsync(token.Identifier, scope, forUpdate: true, ct);
        if (job is null) return CancelErasureOutcome.InvalidLink;
        if (!await erasures.CancelAsync(job, now, scope, ct)) return CancelErasureOutcome.TooLate;

        await activity.RecordAsync(new ActivityEntry(
            ActivityActions.ErasureCancelled, ActivityActor.Account(job.UserId), "user", job.UserId,
            "{actor} cancelled their account deletion", Metadata: new { jobId = job.Id }), scope, ct);

        await scope.CommitAsync(ct);
        return CancelErasureOutcome.Cancelled;
    }

    public async Task<(ErasureJobDto? Job, ErasureRefusal? Refusal)> EraseAsStaffAsync(
        StaffActor actor, string userId, string? reason, CancellationToken ct = default)
    {
        var now = Ids.Now();
        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        string jobId;

        await using (var scope = await unitOfWork.BeginAsync(ct))
        {
            var admins = await admin.LockActiveAdminsAsync(scope, ct);
            var subject = await erasures.LockSubjectAsync(userId, scope, ct);
            if (subject is null) return (null, new ErasureRefusal(ErasureFailure.NotFound, "That user no longer exists"));
            if (subject.Status == AccountStatus.Deleted)
                return (null, new ErasureRefusal(ErasureFailure.AlreadyRequested, "This account has already been deleted"));
            if (admins.Contains(userId) && admins.Count <= 1)
                return (null, new ErasureRefusal(ErasureFailure.LastAdmin, "There has to be at least one active admin"));

            var blockers = await erasures.FindBlockersAsync(userId, scope, ct);
            if (blockers.Count > 0 && reason is null)
                return (null, new ErasureRefusal(ErasureFailure.Blocked,
                    "This account has things still under way. Give a reason to delete it anyway.", blockers));

            // A deletion the person already scheduled is brought forward rather
            // than duplicated: one job per person.
            var existing = await erasures.GetOpenJobAsync(userId, scope, forUpdate: true, ct);
            if (existing is null)
            {
                var job = NewJob(userId, ErasureSources.Admin, actor.UserId, now, now, subject);
                await RestrictAsync(job, scope, ct);
                jobId = job.Id;
            }
            else
            {
                await erasures.BringForwardAsync(existing.Id, now, scope, ct);
                jobId = existing.Id;
            }

            // Named by id, never by email (G3). The reason stays with the audit
            // row: it is written after the request, which the erasure's own
            // audit step does not touch.
            await audit.RecordAsync(actor, "user.delete", "user", userId, $"Deleted account {userId}",
                reason is null ? new { jobId } : new { jobId, reason, overrode = blockers.Select(b => b.Kind).ToArray() },
                scope, ct, subjectUserId: userId);

            await scope.CommitAsync(ct);
        }

        return (await runner.RunNowAsync(jobId, ct), null);
    }

    public async Task<(ErasureJobDto? Job, AdminRefusal? Refusal)> GetForStaffAsync(
        string callerId, string userId, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Support, ct) is { } refusal) return (null, refusal);

        var job = await erasures.GetLatestJobAsync(userId, ct);
        if (job is null) return (null, new AdminRefusal(AdminFailure.NotFound, "This account has never been asked to be deleted"));

        await access.RecordAsync(callerId, StaffAccessKinds.UserErasure, [userId], job.Id, ct: ct);
        return (job.ToDto(await erasures.ListStepsAsync(job.Id, ct)), null);
    }

    public async Task<(ErasureJobDto? Job, AdminRefusal? Refusal)> CancelAsStaffAsync(
        StaffActor actor, string userId, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        await using var scope = await unitOfWork.BeginAsync(ct);
        var job = await erasures.GetOpenJobAsync(userId, scope, forUpdate: true, ct);
        if (job is null) return (null, new AdminRefusal(AdminFailure.NotFound, "There is no deletion to cancel"));
        if (!await erasures.CancelAsync(job, Ids.Now(), scope, ct))
            return (null, new AdminRefusal(AdminFailure.Conflict, "The deletion has already started and can't be cancelled"));

        await audit.RecordAsync(actor, "user.erasure_cancel", "user", userId, $"Cancelled the deletion of account {userId}",
            new { jobId = job.Id }, scope, ct, subjectUserId: userId);
        await scope.CommitAsync(ct);

        return (await JobDtoAsync(job.Id, ct), null);
    }

    public async Task<SystemErasure> EraseBySystemAsync(
        string userId, string source, Func<ITransactionScope, Task<bool>>? stillDue = null, CancellationToken ct = default)
    {
        if (source is not (ErasureSources.Retention or ErasureSources.Restore))
            throw new ArgumentOutOfRangeException(nameof(source), source, "Only the retention job and the restore gate erase by themselves");

        var now = Ids.Now();
        await using var scope = await unitOfWork.BeginAsync(ct);

        var admins = await admin.LockActiveAdminsAsync(scope, ct);
        var subject = await erasures.LockSubjectAsync(userId, scope, ct);
        if (subject is null) return new(null, "no such account");
        if (subject.Status == AccountStatus.Deleted) return new(null, "already deleted");
        if (admins.Contains(userId) && admins.Count <= 1) return new(null, "the only admin");

        var existing = await erasures.GetOpenJobAsync(userId, scope, forUpdate: true, ct);
        if (existing is not null)
        {
            if (source != ErasureSources.Restore) return new(null, "already being deleted");
            await erasures.BringForwardAsync(existing.Id, now, scope, ct);
            await scope.CommitAsync(ct);
            return new(existing.Id, null);
        }

        if (stillDue is not null && !await stillDue(scope)) return new(null, "no longer due");
        if (source == ErasureSources.Retention && (await erasures.FindBlockersAsync(userId, scope, ct)).Count > 0)
            return new(null, "something is still under way");

        var job = NewJob(userId, source, "system", now, now, subject);

        // Only an account the person used and was warned about hears from us:
        // a guest never had an account in their eyes, and a restore replays
        // an erasure the person was already told about.
        if (source == ErasureSources.Restore || AccountStatus.IsUnclaimed(subject.Status)) job.NotifyEmail = null;

        await RestrictAsync(job, scope, ct);
        await activity.RecordAsync(new ActivityEntry(
            ActivityActions.ErasureRequested, ActivityActor.System, "user", userId,
            source == ErasureSources.Restore
                ? "An account a restored backup brought back was scheduled for deletion again"
                : "An account was scheduled for deletion under the retention rules",
            userId, new { source, jobId = job.Id }), scope, ct);

        await scope.CommitAsync(ct);
        return new(job.Id, null);
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private static ErasureJobEntity NewJob(
        string userId, string source, string requestedBy, DateTimeOffset now, DateTimeOffset dueAt, ErasureSubjectEntity subject) => new()
    {
        Id = Ids.New("era"),
        UserId = userId,
        Source = source,
        RequestedBy = requestedBy,
        RequestedAt = now,
        DueAt = dueAt,
        Status = ErasureJobStatuses.Scheduled,
        PriorStatus = subject.Status,
        // Captured now: by the time the confirmation goes, the account no longer has an address.
        NotifyEmail = subject.Email.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase) ? null : subject.Email,
        NextAttemptAt = dueAt,
    };

    /// <summary>Restrict at once, end every session, and write the job — all in the caller's transaction.</summary>
    private async Task RestrictAsync(ErasureJobEntity job, ITransactionScope scope, CancellationToken ct)
    {
        await erasures.RestrictAsync(job.UserId, job.RequestedAt, scope, ct);
        await refreshTokens.RevokeAllForUserAsync(job.UserId, job.RequestedAt, scope, ct);
        await erasures.CreateJobAsync(job, [.. ErasurePlan.Steps.Select(s => s.Name)], scope, ct);
    }

    private bool IsRecent(DateTimeOffset? lastLoginAt, DateTimeOffset? now = null)
        => lastLoginAt is { } at && (now ?? Ids.Now()) - at <= RecentSignIn;

    private async Task<ErasureJobDto?> JobDtoAsync(string jobId, CancellationToken ct)
        => await erasures.GetJobAsync(jobId, ct) is { } job ? job.ToDto(await erasures.ListStepsAsync(jobId, ct)) : null;

    /// <summary>
    /// Best effort: the request stands whether or not the mail goes. Nothing in
    /// it but the date and the way back.
    /// </summary>
    private async Task SendScheduledAsync(string email, string name, DateTimeOffset dueAt, string link, CancellationToken ct)
    {
        try
        {
            var (html, text) = MailTemplates.Action(
                "Your Leash account will be deleted",
                $"Hi {FirstName(name)}, as you asked, your Leash account and your data will be deleted on {dueAt:d MMMM yyyy}. " +
                "Until then you can't sign in. If you change your mind, cancel before that date.",
                link, "Keep my account");
            await mailer.SendAsync(new MailMessage(email, "Your Leash account will be deleted", html, text), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "The deletion-scheduled email could not be sent");
        }
    }

    private static string FirstName(string name)
        => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}
