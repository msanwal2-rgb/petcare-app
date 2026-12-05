using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Privacy;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace Leash.Core.Services;

/// <summary>
/// See <see cref="IRestoreGate"/>. The comparison needs no marker to be set by
/// whoever restored the database: a restore that forgot the runbook is caught
/// the same way as one that followed it.
/// </summary>
public sealed class RestoreGate(
    IDeletionRegister register,
    IErasureRepository erasures,
    IErasureService erasure,
    IErasureRunner runner,
    ILogger<RestoreGate> log) : IRestoreGate
{
    private const int PageSize = 5_000;

    public async Task<RestoreCheck> CheckAsync(CancellationToken ct = default)
    {
        if (!register.Enabled) return new RestoreCheck(false, []);

        await register.EnsureSchemaAsync(ct);

        var returned = new List<string>();
        string? after = null;
        while (true)
        {
            var ids = await register.ListUserIdsAsync(after, PageSize, ct);
            if (ids.Count == 0) break;

            returned.AddRange(await erasures.FindReturnedAsync(ids, ct));
            if (ids.Count < PageSize) break;
            after = ids[^1];
        }

        return new RestoreCheck(true, returned);
    }

    public async Task<RestoreReconciliation> ReconcileAsync(CancellationToken ct = default)
    {
        var found = await CheckAsync(ct);
        var replayed = 0;

        foreach (var userId in found.Returned)
        {
            var result = await erasure.EraseBySystemAsync(userId, ErasureSources.Restore, ct: ct);
            if (result.JobId is null)
            {
                log.LogWarning("Restore gate: an account could not be scheduled again ({Reason})", result.Skipped);
                continue;
            }

            // Run now, not by the worker: the API is not started until this is done.
            var job = await runner.RunNowAsync(result.JobId, ct);
            if (job is not null && job.Status is ErasureJobStatuses.Completed or ErasureJobStatuses.PendingExternal) replayed++;
            else log.LogWarning("Restore gate: erasure job {JobId} ended {Status}; the worker carries on with it", result.JobId, job?.Status);
        }

        var after = await CheckAsync(ct);
        return new RestoreReconciliation(found.Returned.Count, replayed, after.Returned);
    }
}
