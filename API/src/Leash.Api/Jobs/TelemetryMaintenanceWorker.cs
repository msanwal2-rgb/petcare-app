using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;

namespace Leash.Api.Jobs;

/// <summary>
/// Runs <see cref="ITelemetryMaintenance"/> on an interval: the monitoring
/// tables' partitions ahead of time, their retention behind (STATUS §3-MON).
///
/// ── Configuration ──
///
/// <c>Telemetry:Maintenance:Enabled</c> (default true) and
/// <c>Telemetry:Maintenance:IntervalMinutes</c> (default 360). Retention is
/// <c>Telemetry:Retention:*</c>, read by the service. Off under the
/// integration tests, where creating and dropping partitions would take locks
/// the between-test truncate waits on.
///
/// ── Scaling out ──
///
/// <b>Safe on every instance.</b> The service takes a PostgreSQL advisory
/// lock, so one instance does the work and the others skip that tick.
///
/// ── If it never runs ──
///
/// Nothing breaks: rows land in each table's default partition, and the next
/// run moves them into place. It runs a few seconds after startup so a fresh
/// deployment has its partitions straight away.
/// </summary>
public sealed class TelemetryMaintenanceWorker(
    IServiceProvider services,
    IConfiguration config,
    ILogger<TelemetryMaintenanceWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Telemetry:Maintenance:Enabled", true))
        {
            log.LogInformation("Telemetry maintenance disabled by configuration");
            return;
        }

        var interval = TimeSpan.FromMinutes(
            Math.Max(5, config.GetValue("Telemetry:Maintenance:IntervalMinutes", 360)));

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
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
                var report = await services.GetRequiredService<ITelemetryMaintenance>()
                    .RunAsync(Ids.Now(), stoppingToken);

                if (report.DidAnything)
                {
                    log.LogInformation(
                        "Telemetry maintenance: created {Created}, dropped {Dropped}; deleted {Errors} error events, " +
                        "{Groups} error groups, {Stats} hourly summaries, {Stray} stray requests",
                        report.Created, report.Dropped, report.ErrorEventsDeleted, report.ErrorGroupsDeleted,
                        report.HourlyStatsDeleted, report.StrayRequestsDeleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                // Logged and survived: a lock timeout behind a long query is
                // expected now and then, and the next tick tries again.
                log.LogError(e, "Telemetry maintenance failed; will retry next interval");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
