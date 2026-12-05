using Leash.Core.Email;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Models.Enums;
using Leash.Core.Payments;
using Leash.Core.Persistence;
using Leash.Core.Privacy;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Leash.Core.Services;

/// <summary>
/// See <see cref="IErasureRunner"/>. One job at a time, its steps in
/// <see cref="ErasurePlan"/> order; a step already marked done is skipped, so
/// a job picked up after a crash carries on from the step it was in.
///
/// <para><b>Never a false "completed".</b> The job completes only after every
/// Database step, the payment provider, the verification and the
/// confirmation email. A provider or mail outage leaves it
/// <c>pending_external</c> and retried; verification that finds anything
/// left fails it, for staff to look at.</para>
///
/// <para>Errors are recorded by type and step only. A database error's text
/// can quote the row it choked on, and that row is the data being erased.</para>
/// </summary>
public sealed class ErasureRunner(
    IErasureRepository erasures,
    IDeletionRegister register,
    ISubscriptionProvider subscriptions,
    IMailer mailer,
    IActivityLog activity,
    IUnitOfWork unitOfWork,
    ILogger<ErasureRunner> log) : IErasureRunner
{
    /// <summary>How long a claim lasts. Renewed by every batch, so only a dead worker's claim runs out.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(10);

    /// <summary>Attempts at the in-Leash work before the job is marked failed. External steps retry without limit.</summary>
    public const int MaxAttempts = 8;

    public async Task<int> RunDueAsync(DateTimeOffset now, int limit = 5, CancellationToken ct = default)
    {
        var jobs = await erasures.ClaimAsync(now, now - Lease, limit, ct: ct);
        foreach (var job in jobs) await WorkAsync(job, ct);
        return jobs.Count;
    }

    public async Task<ErasureJobDto?> RunNowAsync(string jobId, CancellationToken ct = default)
    {
        var now = Ids.Now();
        foreach (var job in await erasures.ClaimAsync(now, now - Lease, 1, jobId, ct))
            await WorkAsync(job, ct);

        return await erasures.GetJobAsync(jobId, ct) is { } current
            ? current.ToDto(await erasures.ListStepsAsync(jobId, ct))
            : null;
    }

    private async Task WorkAsync(ErasureJobEntity job, CancellationToken ct)
    {
        var lease = job.LockedAt!.Value;
        var steps = await erasures.ListStepsAsync(job.Id, ct);

        foreach (var row in steps.Where(s => s.Status != ErasureStepStatuses.Done))
        {
            var step = ErasurePlan.Get(row.Step);
            try
            {
                switch (step.Kind)
                {
                    case ErasureStepKind.Database:
                        // Batches until one comes back short: the predicate found
                        // fewer rows than it was allowed, so none are left.
                        int changed;
                        do
                        {
                            var now = Ids.Now();
                            changed = await erasures.RunBatchAsync(job, step.Name, lease, now, ErasurePlan.BatchSize, ct);
                            lease = now;
                        } while (changed == ErasurePlan.BatchSize);
                        break;

                    case ErasureStepKind.Register:
                        // Outside the main database, before anything in it is
                        // erased. The provider reference rides along only while
                        // the provider has still to forget the customer.
                        await register.RecordAsync(new ErasedAccount(
                            job.UserId, Ids.Now(), job.Id,
                            await erasures.GetProviderCustomerAsync(job.UserId, ct),
                            await erasures.HasFinanceRecordsAsync(job.UserId, ct)), ct);
                        break;

                    case ErasureStepKind.Verify:
                        if (await VerifyAsync(job, ct) is { } left)
                        {
                            await erasures.FinishAttemptAsync(job.Id, ErasureJobStatuses.Failed, Ids.Now(),
                                $"Verification found data left in: {left}", null, ct: ct);
                            log.LogError("Erasure job {JobId} failed verification: data left in {Places}", job.Id, left);
                            return;
                        }
                        break;

                    case ErasureStepKind.External when step.Name == ErasurePlan.StripeCustomer:
                        if (await erasures.GetProviderCustomerAsync(job.UserId, ct) is { } customer)
                        {
                            await subscriptions.DeleteCustomerAsync(customer, ct);
                            await erasures.ClearProviderCustomerAsync(job.UserId, ct);
                        }
                        await register.ClearProviderRefAsync(job.UserId, ct);
                        break;

                    case ErasureStepKind.External when step.Name == ErasurePlan.ConfirmationEmail:
                        if (job.NotifyEmail is { } to)
                        {
                            await SendConfirmationAsync(job, to, ct);
                            await erasures.ClearNotifyEmailAsync(job.Id, ct);
                            job.NotifyEmail = null;
                        }
                        break;

                    default:
                        throw new InvalidOperationException($"No runner for erasure step {step.Name}");
                }

                await erasures.MarkStepDoneAsync(job.Id, step.Name, Ids.Now(), ct);
            }
            catch (ErasureLeaseLostException)
            {
                // Another worker took over after this one stalled past its
                // lease. It carries on; two at once would only race each other.
                log.LogWarning("Erasure job {JobId} was taken over by another worker", job.Id);
                return;
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                await FailAttemptAsync(job, step, e, ct);
                return;
            }
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        var done = Ids.Now();
        await erasures.FinishAttemptAsync(job.Id, ErasureJobStatuses.Completed, done, null, done, scope, ct);
        await activity.RecordAsync(new ActivityEntry(
            ActivityActions.Erased, ActivityActor.System, "user", job.UserId,
            "An account and its data were deleted", job.UserId,
            new { jobId = job.Id, source = job.Source }), scope, ct);
        await scope.CommitAsync(ct);
    }

    /// <summary>
    /// Every Database step's predicate must match nothing, and the address the
    /// account had must be nowhere it could still identify them. Returns where
    /// something was found, by step or column name only; null when clean.
    /// </summary>
    private async Task<string?> VerifyAsync(ErasureJobEntity job, CancellationToken ct)
    {
        var left = new List<string>();
        foreach (var step in ErasurePlan.Steps.Where(s => s.Kind == ErasureStepKind.Database))
        {
            if (await erasures.CountRemainingAsync(job, step.Name, ct) > 0) left.Add(step.Name);
        }

        if (job.NotifyEmail is { } email) left.AddRange(await erasures.FindEmailAsync(job.UserId, email, ct));

        return left.Count == 0 ? null : string.Join(", ", left);
    }

    private async Task FailAttemptAsync(ErasureJobEntity job, ErasureStep step, Exception e, CancellationToken ct)
    {
        // The type, and for a database error its SQLSTATE — never the message.
        var error = e is PostgresException pg ? $"{step.Name}: database error {pg.SqlState}" : $"{step.Name}: {e.GetType().Name}";
        var external = step.Kind == ErasureStepKind.External;
        var now = Ids.Now();

        var status = external ? ErasureJobStatuses.PendingExternal
            : job.Attempts >= MaxAttempts ? ErasureJobStatuses.Failed
            : ErasureJobStatuses.Running;

        // 1, 2, 4 … minutes, at most 6 hours apart.
        var backoff = TimeSpan.FromMinutes(Math.Min(Math.Pow(2, Math.Max(0, job.Attempts - 1)), 360));

        // A fresh token: the caller's may be what was cancelled, and the
        // attempt must be recorded whatever happened to the request.
        await erasures.RecordStepFailureAsync(job.Id, step.Name, error, CancellationToken.None);
        await erasures.FinishAttemptAsync(job.Id, status, now + backoff, error, null, ct: CancellationToken.None);

        if (status == ErasureJobStatuses.Failed || job.Attempts >= 3)
            log.LogError(e, "Erasure job {JobId} failed at {Step} (attempt {Attempt}); status {Status}", job.Id, step.Name, job.Attempts, status);
        else
            log.LogWarning(e, "Erasure job {JobId} failed at {Step} (attempt {Attempt}); will retry", job.Id, step.Name, job.Attempts);
    }

    private async Task SendConfirmationAsync(ErasureJobEntity job, string to, CancellationToken ct)
    {
        var (html, text) = MailTemplates.Notice(
            "Your Leash account has been deleted",
            job.Source == ErasureSources.Retention
                ? "As we wrote 30 days ago, your Leash account had not been used for 3 years, so it and the personal data in it have now been deleted."
                : "As you asked, your Leash account and the personal data in it have been deleted.",
            "A few records are kept because the law requires it — invoices and payment records, for the period " +
            "tax law sets — and are seen only by our finance team. Messages you sent read \"Message deleted\", and " +
            "your star ratings stay in providers' averages without your name.",
            "This is the last email we will send to this address.");

        // Keyed on the job: a retry after a lost answer cannot send it twice.
        await mailer.SendAsync(new MailMessage(to, "Your Leash account has been deleted", html, text, $"erasure-{job.Id}"), ct);
    }
}
