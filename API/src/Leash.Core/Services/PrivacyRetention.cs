using Leash.Core.Configuration;
using Leash.Core.Email;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Privacy;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Leash.Core.Services;

/// <summary>
/// <b>The retention job</b> (GDPR_PLAN.md Phase 5): every rule in
/// <see cref="RetentionRules"/>, in that order, on every run.
///
/// <para><b>Bounded.</b> Row rules work in batches of 5,000, each its own
/// short transaction, until a batch comes back short. The activity log's
/// whole months are dropped as partitions. Accounts are only ever erased
/// through the Phase 3 job, at most 200 per rule per run.</para>
///
/// <para><b>Idempotent.</b> Every rule selects only what is still past its
/// period, so a second run straight after the first finds nothing; the
/// tests hold each rule to that.</para>
///
/// <para><b>One rule failing is one rule failing.</b> Each runs on its own;
/// a failure is recorded against the run by rule name and error type, never
/// a message — a database error's text can quote the row it choked on.</para>
///
/// <para><b>One instance at a time</b>, under a PostgreSQL advisory lock;
/// the others skip the tick.</para>
/// </summary>
public sealed class PrivacyRetention(
    IRetentionRepository repository,
    ITelemetryMaintenanceRepository partitions,
    IErasureRepository erasures,
    IErasureService erasure,
    IDeletionRegister register,
    IRestoreGate restoreGate,
    IUnitOfWork unitOfWork,
    IMailer mailer,
    AppOrigin origin,
    StaffGate gate,
    IConfiguration config,
    ILogger<PrivacyRetention> log) : IPrivacyRetention
{
    public const int BatchSize = 5_000;

    /// <summary>Accounts warned, or handed to the erasure job, per rule per run. The rest wait for the next run.</summary>
    public const int AccountsPerRun = 200;

    /// <summary>Candidates looked at per rule per run, so accounts skipped for a blocker cannot hold the others back for ever.</summary>
    private const int CandidatesPerRun = 5_000;

    private const int PageSize = 500;

    public async Task<RetentionReport> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        await using var held = await repository.TryLockAsync(ct);
        if (held is null) return RetentionReport.SkippedRun;

        now = now.ToUniversalTime();
        var s = RetentionSettings.From(config);
        var runId = await repository.StartRunAsync(now, ct);
        var counts = new Dictionary<string, int>();
        var failures = new List<string>();

        async Task Apply(RetentionRule rule, Func<Task<int>> work)
        {
            try
            {
                counts[rule.Name] = await work();
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                counts[rule.Name] = 0;
                var what = e is PostgresException pg ? $"database error {pg.SqlState}" : e.GetType().Name;
                failures.Add($"{rule.Name}: {what}");
                log.LogError(e, "Retention rule {Rule} failed; the others carried on", rule.Name);
            }
        }

        await Apply(RetentionRules.SecurityActivity,
            () => TrimAsync(RetainedRows.SecurityActivity, now.AddMonths(-s.SecurityActivityMonths), ct));
        await Apply(RetentionRules.ActivityIp,
            () => TrimAsync(RetainedRows.ActivityIp, now.AddDays(-s.ActivityIpDays), ct));
        await Apply(RetentionRules.GeneralActivity,
            () => DropActivityAsync(now.AddMonths(-s.ActivityMonths), ct));
        await Apply(RetentionRules.AuditLog,
            () => TrimAsync(RetainedRows.AuditLog, now.AddYears(-s.AuditYears), ct));
        await Apply(RetentionRules.StaffAccess,
            () => TrimAsync(RetainedRows.StaffAccess, now.AddYears(-s.StaffAccessYears), ct));
        await Apply(RetentionRules.ErasureRecords,
            () => TrimAsync(RetainedRows.ErasureRecords, now.AddYears(-s.AuditYears), ct));
        await Apply(RetentionRules.PrivacyRequests,
            () => TrimAsync(RetainedRows.PrivacyRequests, now.AddYears(-s.PrivacyRequestYears), ct));
        await Apply(RetentionRules.RefreshTokens,
            () => TrimAsync(RetainedRows.RefreshTokens, now.AddDays(-s.RefreshTokenGraceDays), ct));
        await Apply(RetentionRules.VerificationTokens,
            () => TrimAsync(RetainedRows.VerificationTokens, now, ct));
        await Apply(RetentionRules.Notifications,
            () => TrimAsync(RetainedRows.Notifications, now.AddMonths(-s.NotificationMonths), ct));
        await Apply(RetentionRules.AdoptionAnswers,
            () => TrimAsync(RetainedRows.AdoptionAnswers, now.AddMonths(-s.AdoptionAnswerMonths), ct));
        await Apply(RetentionRules.WebhookPayloads,
            () => TrimAsync(RetainedRows.WebhookPayloads, now.AddDays(-s.WebhookDays), ct));
        await Apply(RetentionRules.GuestAccounts,
            () => EraseGuestsAsync(now.AddDays(-s.GuestDays), ct));
        await Apply(RetentionRules.InactiveWarned,
            () => WarnInactiveAsync(now, now.AddYears(-s.InactiveYears), s.InactiveWarningDays, ct));
        await Apply(RetentionRules.InactiveAccounts,
            () => EraseInactiveAsync(now.AddDays(-s.InactiveWarningDays), ct));
        await Apply(RetentionRules.DeletionRegister,
            () => register.ExpireAsync(now.AddDays(-(s.BackupDays + 30)), ct));
        await Apply(RetentionRules.RetentionRuns,
            () => TrimAsync(RetainedRows.RetentionRuns, now.AddMonths(-s.RunMonths), ct));

        await repository.FinishRunAsync(
            runId, failures.Count == 0 ? "completed" : "failed", Ids.Now(), counts,
            failures.Count == 0 ? null : string.Join("; ", failures), CancellationToken.None);

        return new RetentionReport(false, counts, failures);
    }

    public async Task<(RetentionOverviewDto? Overview, AdminRefusal? Refusal)> OverviewAsync(
        string callerId, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Privacy, ct) is { } refusal) return (null, refusal);

        var rules = RetentionRules.All
            .Select(r => new RetentionRuleDto(r.Name, r.What, r.Period, r.Decision.Id, r.Decision.Open))
            .ToList();
        var check = await restoreGate.CheckAsync(ct);

        return (new RetentionOverviewDto(
            rules,
            await repository.ListRunsAsync(20, ct),
            await register.SummaryAsync(ct),
            check.Returned.Count), null);
    }

    // ── Rules ────────────────────────────────────────────────────────────

    private async Task<int> TrimAsync(RetainedRows rows, DateTimeOffset cutoff, CancellationToken ct)
    {
        var total = 0;
        int done;
        do
        {
            done = await repository.TrimBatchAsync(rows, cutoff, BatchSize, ct);
            total += done;
        } while (done == BatchSize);
        return total;
    }

    /// <summary>
    /// Whole months first — one DROP each, no row-by-row delete and no vacuum
    /// debt — then whatever is left before the cut-off: the edge month and the
    /// default partition.
    /// </summary>
    private async Task<int> DropActivityAsync(DateTimeOffset cutoff, CancellationToken ct)
    {
        var total = 0;
        foreach (var name in await partitions.ListPartitionsAsync(PartitionedLog.ActivityEvents, ct))
        {
            if (TelemetryPartitions.ParseActivityMonth(name) is not { } month) continue;
            if (TelemetryPartitions.ActivityMonth(month.Year, month.Month).To > cutoff) continue;

            total += await repository.CountPartitionAsync(name, ct);
            await partitions.DropPartitionAsync(PartitionedLog.ActivityEvents, name, ct);
        }

        return total + await TrimAsync(RetainedRows.Activity, cutoff, ct);
    }

    private Task<int> EraseGuestsAsync(DateTimeOffset cutoff, CancellationToken ct)
        => EraseEachAsync(
            (after, limit) => repository.FindExpiredGuestsAsync(cutoff, after, limit, ct),
            (userId, scope) => repository.IsExpiredGuestAsync(userId, cutoff, scope, ct),
            ct);

    private Task<int> EraseInactiveAsync(DateTimeOffset warnedBefore, CancellationToken ct)
        => EraseEachAsync(
            (after, limit) => repository.FindWarnedInactiveAsync(warnedBefore, after, limit, ct),
            (userId, scope) => repository.IsWarnedInactiveAsync(userId, warnedBefore, scope, ct),
            ct);

    /// <summary>
    /// Hands each account to the Phase 3 erasure job, which the worker runs
    /// within the minute. The erasure service asks <paramref name="stillDue"/>
    /// again under the account's lock and refuses over a D2 blocker; a
    /// refused account is looked at again next run.
    /// </summary>
    private async Task<int> EraseEachAsync(
        Func<string?, int, Task<IReadOnlyList<string>>> page,
        Func<string, ITransactionScope, Task<bool>> stillDue,
        CancellationToken ct)
    {
        var scheduled = 0;
        var seen = 0;
        string? after = null;

        while (scheduled < AccountsPerRun && seen < CandidatesPerRun)
        {
            var ids = await page(after, PageSize);
            if (ids.Count == 0) break;

            foreach (var id in ids)
            {
                var result = await erasure.EraseBySystemAsync(id, ErasureSources.Retention, scope => stillDue(id, scope), ct);
                if (result.JobId is not null && ++scheduled >= AccountsPerRun) break;
            }

            seen += ids.Count;
            after = ids[^1];
            if (ids.Count < PageSize) break;
        }

        return scheduled;
    }

    /// <summary>
    /// D8's warning. An account with something under way (a D2 blocker — a
    /// live booking, a paid membership) is not warned: it would not be
    /// deleted, so telling it so would be untrue. The warning is recorded only
    /// once the email is accepted, so a mail outage delays the deletion
    /// instead of skipping the warning.
    /// </summary>
    private async Task<int> WarnInactiveAsync(DateTimeOffset now, DateTimeOffset cutoff, int warningDays, CancellationToken ct)
    {
        var warned = 0;
        var seen = 0;
        string? after = null;
        var deleteOn = now.AddDays(warningDays);

        while (warned < AccountsPerRun && seen < CandidatesPerRun)
        {
            var page = await repository.FindInactiveToWarnAsync(cutoff, after, PageSize, ct);
            if (page.Count == 0) break;

            foreach (var account in page)
            {
                bool blocked;
                await using (var scope = await unitOfWork.BeginAsync(ct))
                    blocked = (await erasures.FindBlockersAsync(account.Id, scope, ct)).Count > 0;
                if (blocked) continue;

                // An address that cannot receive mail has nobody to warn.
                if (!account.Email.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase)
                    && !await SendWarningAsync(account, deleteOn, now, ct))
                    continue;

                await repository.MarkWarnedAsync(account.Id, now, ct);
                if (++warned >= AccountsPerRun) break;
            }

            seen += page.Count;
            after = page[^1].Id;
            if (page.Count < PageSize) break;
        }

        return warned;
    }

    private async Task<bool> SendWarningAsync(InactiveAccount account, DateTimeOffset deleteOn, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            var first = account.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? account.Name;
            var (html, text) = MailTemplates.Action(
                "Your Leash account will be deleted",
                $"Hi {first}, you haven't used your Leash account for 3 years, so we will delete it and the personal " +
                $"data in it on {deleteOn:d MMMM yyyy}. To keep it, just sign in before then.",
                origin.Url("/login"), "Sign in to keep it");

            // Keyed on the account and the day: a rerun the same day cannot send it twice.
            await mailer.SendAsync(new MailMessage(
                account.Email, "Your Leash account will be deleted", html, text,
                $"inactive-{account.Id}-{now:yyyyMMdd}"), ct);
            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "The inactivity warning could not be sent; it will be tried again next run");
            return false;
        }
    }

    /// <summary>The <c>Privacy:Retention:*</c> settings, each clamped so a typo cannot empty a table.</summary>
    private sealed record RetentionSettings(
        int SecurityActivityMonths,
        int ActivityIpDays,
        int ActivityMonths,
        int AuditYears,
        int StaffAccessYears,
        int PrivacyRequestYears,
        int RefreshTokenGraceDays,
        int NotificationMonths,
        int AdoptionAnswerMonths,
        int WebhookDays,
        int GuestDays,
        int InactiveYears,
        int InactiveWarningDays,
        int BackupDays,
        int RunMonths)
    {
        public static RetentionSettings From(IConfiguration config)
        {
            int Get(string key, int fallback, int min) => Math.Max(min, config.GetValue($"Privacy:Retention:{key}", fallback));

            return new(
                SecurityActivityMonths: Get("SecurityActivityMonths", 12, 1),
                ActivityIpDays: Get("ActivityIpDays", 90, 1),
                ActivityMonths: Get("ActivityMonths", 24, 1),
                AuditYears: Get("AuditYears", 6, 1),
                // Not below 6: the table refuses to delete a younger record
                // (014_staff_access.sql). Shortening it is a schema change.
                StaffAccessYears: Get("StaffAccessYears", 6, 6),
                PrivacyRequestYears: Get("PrivacyRequestYears", 3, 1),
                RefreshTokenGraceDays: Get("RefreshTokenGraceDays", 7, 0),
                NotificationMonths: Get("NotificationMonths", 12, 1),
                AdoptionAnswerMonths: Get("AdoptionAnswerMonths", 6, 1),
                WebhookDays: Get("WebhookDays", 30, 1),
                GuestDays: Get("GuestDays", 90, 7),
                InactiveYears: Get("InactiveYears", 3, 1),
                InactiveWarningDays: Get("InactiveWarningDays", 30, 7),
                BackupDays: Get("BackupDays", 35, 1),
                RunMonths: Get("RunMonths", 12, 1));
        }
    }
}
