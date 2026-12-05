using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;

namespace Leash.Api.Jobs;

/// <summary>
/// Runs <see cref="IPrivacyRetention"/> on an interval (GDPR_PLAN.md Phase 5):
/// every retention rule, in bounded batches.
///
/// ── Configuration ──
///
/// <c>Privacy:Retention:Enabled</c> (default true) and
/// <c>Privacy:Retention:IntervalMinutes</c> (default 360). The periods are
/// <c>Privacy:Retention:*</c>, read by the service. Off under the integration
/// tests, which drive the service with their own clock.
///
/// ── Scaling out ──
///
/// <b>Safe on every instance.</b> The service takes a PostgreSQL advisory
/// lock, so one instance does the work and the others skip that tick. It runs
/// in every deployment — unlike the payment housekeeping it took the webhook
/// payloads over from (G16).
///
/// ── If it never runs ──
///
/// Data is kept longer than its period, which is the breach this job exists
/// to prevent: the admin Retention page shows when it last ran.
/// </summary>
public sealed class PrivacyRetentionWorker(
    IServiceProvider services,
    IConfiguration config,
    ILogger<PrivacyRetentionWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Privacy:Retention:Enabled", true))
        {
            log.LogInformation("Privacy retention disabled by configuration");
            return;
        }

        var interval = TimeSpan.FromMinutes(
            Math.Max(5, config.GetValue("Privacy:Retention:IntervalMinutes", 360)));

        try
        {
            // After the telemetry job's first run, which makes this month's partitions.
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        using var timer = new PeriodicTimer(interval);

        do
        {
            try
            {
                var report = await services.GetRequiredService<IPrivacyRetention>().RunAsync(Ids.Now(), stoppingToken);

                // Rule names and counts only: nothing about anybody.
                if (report.Failures.Count > 0)
                    log.LogError("Privacy retention finished with failures: {Failures}", string.Join("; ", report.Failures));
                else if (report.DidAnything)
                    log.LogInformation("Privacy retention: {Counts}",
                        string.Join(", ", report.Counts.Where(c => c.Value > 0).Select(c => $"{c.Key} {c.Value}")));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                log.LogError(e, "Privacy retention failed; will retry next interval");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
