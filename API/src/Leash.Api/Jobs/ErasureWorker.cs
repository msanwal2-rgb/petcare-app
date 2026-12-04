using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;

namespace Leash.Api.Jobs;

/// <summary>
/// Works the erasure jobs that are due (GDPR_PLAN.md Phase 3): the ones whose
/// 7-day window has run out, the ones a request started and a crash or a
/// restart interrupted, and the ones waiting to retry the payment provider or
/// the confirmation email.
///
/// <c>Erasure:Worker:Enabled</c> (default true) and
/// <c>Erasure:Worker:IntervalSeconds</c> (default 60). Off under the
/// integration tests, which drive <see cref="IErasureRunner"/> directly.
///
/// <b>Safe on every instance</b>: jobs are claimed with <c>FOR UPDATE SKIP
/// LOCKED</c> under a lease that every batch renews, so two workers never work
/// the same job, and a dead worker's job is taken over once its lease runs out.
/// </summary>
public sealed class ErasureWorker(
    IServiceProvider services,
    IConfiguration config,
    ILogger<ErasureWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Erasure:Worker:Enabled", true))
        {
            log.LogInformation("Erasure worker disabled by configuration");
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Max(1, config.GetValue("Erasure:Worker:IntervalSeconds", 60)));
        using var timer = new PeriodicTimer(interval);

        do
        {
            try
            {
                var runner = services.GetRequiredService<IErasureRunner>();
                int claimed;
                do
                {
                    claimed = await runner.RunDueAsync(Ids.Now(), ct: stoppingToken);
                    if (claimed > 0) log.LogInformation("Erasure: worked {Count} job(s)", claimed);
                } while (claimed >= 5 && !stoppingToken.IsCancellationRequested);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                log.LogError(e, "Erasure worker failed; will retry next interval");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
