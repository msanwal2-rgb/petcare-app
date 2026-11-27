using Leash.Core.Persistence;

namespace Leash.Core.Repositories.Interfaces;

/// <summary>The two partitioned monitoring tables. An enum so no table name reaches DDL from a string.</summary>
public enum PartitionedLog
{
    ApiRequests,
    ActivityEvents,
}

/// <summary>The rows retention trims row by row, rather than by dropping a partition.</summary>
public enum RetainedLog
{
    /// <summary><c>error_events</c> by <c>"occurredAt"</c>.</summary>
    ErrorEvents,

    /// <summary><c>error_groups</c> by <c>"lastSeenAt"</c> — a problem not seen within retention.</summary>
    ErrorGroups,

    /// <summary><c>api_stats_hourly</c> by <c>hour</c>.</summary>
    HourlyStats,

    /// <summary>Requests left in <c>api_requests_default</c> — written while no partition existed for their day.</summary>
    StrayRequests,
}

/// <summary>
/// The DDL and bulk deletes behind <c>ITelemetryMaintenance</c>. Each call runs
/// in its own short transaction with a lock timeout, so a partition change
/// waiting behind a long admin query gives up instead of queueing every insert
/// into the table behind it.
/// </summary>
public interface ITelemetryMaintenanceRepository
{
    /// <summary>
    /// The maintenance lock — a PostgreSQL advisory lock held on a dedicated
    /// connection until disposed — or null when another instance holds it.
    /// </summary>
    Task<IAsyncDisposable?> TryLockAsync(CancellationToken ct = default);

    /// <summary>Create the partition if it does not exist (moving any stray rows into it). True when created.</summary>
    Task<bool> EnsurePartitionAsync(PartitionedLog table, TelemetryPartition partition, CancellationToken ct = default);

    /// <summary>The names of the table's current partitions, the default included.</summary>
    Task<IReadOnlyList<string>> ListPartitionsAsync(PartitionedLog table, CancellationToken ct = default);

    /// <summary>Drop one partition. Refuses any name <see cref="TelemetryPartitions"/> did not make, and the default.</summary>
    Task DropPartitionAsync(PartitionedLog table, string partition, CancellationToken ct = default);

    /// <summary>Delete up to <paramref name="batchSize"/> rows older than the cut-off. Returns how many went.</summary>
    Task<int> DeleteBatchBeforeAsync(RetainedLog log, DateTimeOffset cutoff, int batchSize, CancellationToken ct = default);
}
