using Leash.Core.Services.Interfaces;

namespace Leash.Api.Jobs;

/// <summary>
/// Drains the request log's queue into the database (STATUS §3-MON, Phase 1):
/// waits for the first record, lets a second's worth gather, then writes it
/// all in batches of 500 — one binary <c>COPY</c> and one hourly-summary
/// upsert per batch, off every request's path.
///
/// ── Configuration ──
///
/// <c>Telemetry:Requests:Enabled</c> (default true) turns the whole request
/// log off, middleware included. <c>Telemetry:Requests:WriterEnabled</c>
/// (default true) only this writer — the integration tests turn it off and
/// flush the queue themselves. <c>Telemetry:Requests:QueueCapacity</c>
/// (10,000) is how many records may wait before new ones are dropped.
///
/// ── Scaling out ──
///
/// <b>Safe on every instance</b>: each has its own queue, and the hourly
/// upsert adds rather than replaces.
///
/// ── When the database is down ──
///
/// The batch is dropped and counted (the monitoring screen shows the count),
/// and the writer carries on. Requests are never held up to be logged.
/// </summary>
public sealed class RequestLogWriter(
    IApiRequestLog requests,
    IConfiguration config,
    ILogger<RequestLogWriter> log) : BackgroundService
{
    private static readonly TimeSpan Gather = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Telemetry:Requests:Enabled", true)
            || !config.GetValue("Telemetry:Requests:WriterEnabled", true))
        {
            log.LogInformation("Request log writer disabled by configuration");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await requests.WaitForWorkAsync(stoppingToken)) break;
                await Task.Delay(Gather, stoppingToken);
                await requests.FlushAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                // A warning, not an error: the request log is best-effort, and
                // the error log (Phase 2) must not fill up with its own outage.
                log.LogWarning(e, "Request log write failed; the batch was dropped ({Dropped} dropped so far)",
                    requests.Dropped);
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }

        // What is still queued at shutdown gets one short chance.
        try
        {
            using var last = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await requests.FlushAsync(last.Token);
        }
        catch (Exception e)
        {
            log.LogWarning(e, "Request log: could not write the last records at shutdown");
        }
    }
}
