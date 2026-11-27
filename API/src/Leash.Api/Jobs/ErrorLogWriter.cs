using Leash.Api.Http;
using Leash.Core.Services.Interfaces;

namespace Leash.Api.Jobs;

/// <summary>
/// Drains the error log's queue into <c>error_events</c> and
/// <c>error_groups</c> (STATUS §3-MON, Phase 2) — the same shape as
/// <see cref="RequestLogWriter"/>. Flushes run inside
/// <see cref="ErrorCapture.Suppress"/>, so a failure to write the error log is
/// a logged warning, never a new error for the error log.
///
/// <c>Telemetry:Errors:Enabled</c> (default true) turns capture and this
/// writer off; <c>Telemetry:Errors:WriterEnabled</c> only this writer (the
/// tests flush by hand); <c>Telemetry:Errors:QueueCapacity</c> (2,000). Safe on
/// every instance.
/// </summary>
public sealed class ErrorLogWriter(
    IErrorLog errors,
    IConfiguration config,
    ILogger<ErrorLogWriter> log) : BackgroundService
{
    private static readonly TimeSpan Gather = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Telemetry:Errors:Enabled", true)
            || !config.GetValue("Telemetry:Errors:WriterEnabled", true))
        {
            log.LogInformation("Error log writer disabled by configuration");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await errors.WaitForWorkAsync(stoppingToken)) break;
                await Task.Delay(Gather, stoppingToken);
                using (ErrorCapture.Suppress())
                    await errors.FlushAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                log.LogWarning(e, "Error log write failed; the batch was dropped ({Dropped} dropped so far)",
                    errors.Dropped);
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }

        try
        {
            using var last = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using (ErrorCapture.Suppress())
                await errors.FlushAsync(last.Token);
        }
        catch (Exception e)
        {
            log.LogWarning(e, "Error log: could not write the last errors at shutdown");
        }
    }
}
