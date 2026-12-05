using Leash.Core.Services.Interfaces;

namespace Leash.Api.Jobs;

/// <summary>
/// The restore gate at start (GDPR_PLAN.md Phase 5). Runs in
/// <see cref="StartingAsync"/> — before any hosted service starts, the web
/// server included — so a database restored from a backup taken before some
/// erasures never answers a single request until they are replayed.
///
/// <para>If any account on the deleted-accounts register is back, the API
/// <b>refuses to start</b> and says what to run:
/// <c>dotnet Leash.Api.dll --reconcile-restore</c>. An unreachable register
/// refuses to start as well: unknown is not reconciled.</para>
///
/// <para>Without a register (Development with none configured, or
/// <c>Privacy:Register:Provider=none</c>) there is nothing to compare, and it
/// says so once.</para>
/// </summary>
public sealed class RestoreGateCheck(IRestoreGate gate, ILogger<RestoreGateCheck> log) : IHostedLifecycleService
{
    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        var check = await gate.CheckAsync(cancellationToken);

        if (!check.RegisterEnabled)
        {
            log.LogWarning("No deleted-accounts register is configured: a restored backup would not be checked for erased accounts");
            return;
        }

        if (!check.Reconciled)
            throw new RestoreUnreconciledException(check.Returned.Count);
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>The database holds accounts the register says were erased. A count only: the ids are for the reconcile command.</summary>
public sealed class RestoreUnreconciledException(int count) : Exception(
    $"The database holds {count} account(s) that were erased after it was backed up: it looks restored and not yet " +
    "reconciled, so the API will not start. Run `dotnet Leash.Api.dll --reconcile-restore` with the same configuration " +
    "to erase them again, then start the API (deploy/README.md, \"Restoring a backup\").")
{
    public int Count { get; } = count;
}

/// <summary>
/// <c>dotnet Leash.Api.dll --reconcile-restore</c>: the operator's half of the
/// restore gate. Replays the Phase 3 erasure for every account on the register
/// that is back, prints counts, and exits — non-zero if any is still back.
/// The web server and the background jobs are never started.
/// </summary>
public static class RestoreReconcileCommand
{
    public const string Flag = "--reconcile-restore";

    public static async Task<int> RunAsync(IServiceProvider services)
    {
        var result = await services.GetRequiredService<IRestoreGate>().ReconcileAsync();
        Console.WriteLine($"Restore gate: {result.Found} erased account(s) were back; {result.Replayed} erased again; " +
                          $"{result.StillReturned.Count} still back.");
        return result.StillReturned.Count == 0 ? 0 : 1;
    }
}
