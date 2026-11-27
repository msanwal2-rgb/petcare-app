using Dapper;
using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Npgsql;

namespace Leash.Core.Repositories;

public sealed class TelemetryMaintenanceRepository(NpgsqlDataSource db) : ITelemetryMaintenanceRepository
{
    /// <summary>An arbitrary constant naming the maintenance lock ("LEASH" + 1).</summary>
    private const long LockKey = 0x4C_45_41_53_48_01;

    /// <summary>
    /// How long a partition change waits for its table lock before giving up
    /// until the next run. Short on purpose: while it waits, PostgreSQL queues
    /// every later insert into the table behind it.
    /// </summary>
    private const string LockTimeout = "SET LOCAL lock_timeout = '5s'";

    public async Task<IAsyncDisposable?> TryLockAsync(CancellationToken ct = default)
    {
        var conn = await db.OpenConnectionAsync(ct);
        try
        {
            var acquired = await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
                "SELECT pg_try_advisory_lock(@key)", new { key = LockKey }, cancellationToken: ct));
            if (acquired) return new HeldLock(conn);
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }

        await conn.DisposeAsync();
        return null;
    }

    public async Task<bool> EnsurePartitionAsync(
        PartitionedLog table, TelemetryPartition partition, CancellationToken ct = default)
    {
        RequireManaged(partition.Name);

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(LockTimeout, transaction: tx, cancellationToken: ct));

        var created = await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT leash_ensure_partition(@parent, @name, @from, @to)",
            new { parent = Parent(table), name = partition.Name, from = partition.From, to = partition.To },
            tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
        return created;
    }

    public async Task<IReadOnlyList<string>> ListPartitionsAsync(PartitionedLog table, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var names = await conn.QueryAsync<string>(new CommandDefinition(
            """
            SELECT c.relname
            FROM pg_inherits i
            JOIN pg_class c ON c.oid = i.inhrelid
            WHERE i.inhparent = ('public.' || @parent)::regclass
            ORDER BY c.relname
            """,
            new { parent = Parent(table) }, cancellationToken: ct));
        return names.AsList();
    }

    public async Task DropPartitionAsync(PartitionedLog table, string partition, CancellationToken ct = default)
    {
        // The name goes into DDL, where it cannot be a parameter — so only a
        // name of the exact managed shape (letters, digits, underscore) gets
        // this far, and it must belong to the table it is dropped from.
        RequireManaged(partition);
        if (!partition.StartsWith(Parent(table) + "_p", StringComparison.Ordinal))
            throw new ArgumentException($"{partition} is not a partition of {Parent(table)}.", nameof(partition));

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(LockTimeout, transaction: tx, cancellationToken: ct));
        await conn.ExecuteAsync(new CommandDefinition(
            $"DROP TABLE IF EXISTS public.\"{partition}\"", transaction: tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
    }

    public async Task<int> DeleteBatchBeforeAsync(
        RetainedLog log, DateTimeOffset cutoff, int batchSize, CancellationToken ct = default)
    {
        // A bounded batch, so one run never holds a long transaction or bloats
        // the WAL in one go; the caller loops until a batch comes back short.
        var sql = log switch
        {
            RetainedLog.ErrorEvents =>
                """
                DELETE FROM error_events WHERE id IN (
                  SELECT id FROM error_events WHERE "occurredAt" < @cutoff LIMIT @batchSize)
                """,
            RetainedLog.ErrorGroups =>
                """
                DELETE FROM error_groups WHERE fingerprint IN (
                  SELECT fingerprint FROM error_groups WHERE "lastSeenAt" < @cutoff LIMIT @batchSize)
                """,
            RetainedLog.HourlyStats =>
                """
                DELETE FROM api_stats_hourly WHERE ctid = ANY(ARRAY(
                  SELECT ctid FROM api_stats_hourly WHERE hour < @cutoff LIMIT @batchSize))
                """,
            RetainedLog.StrayRequests =>
                """
                DELETE FROM api_requests_default WHERE ctid = ANY(ARRAY(
                  SELECT ctid FROM api_requests_default WHERE "occurredAt" < @cutoff LIMIT @batchSize))
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(log)),
        };

        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.ExecuteAsync(new CommandDefinition(
            sql, new { cutoff, batchSize }, cancellationToken: ct));
    }

    private static string Parent(PartitionedLog table) => table switch
    {
        PartitionedLog.ApiRequests => TelemetryPartitions.ApiRequests,
        PartitionedLog.ActivityEvents => TelemetryPartitions.ActivityEvents,
        _ => throw new ArgumentOutOfRangeException(nameof(table)),
    };

    private static void RequireManaged(string name)
    {
        if (!TelemetryPartitions.IsManagedName(name))
            throw new ArgumentException($"{name} is not a partition name this job manages.", nameof(name));
    }

    /// <summary>
    /// The advisory lock is the connection's: unlocked explicitly on dispose,
    /// and released by PostgreSQL anyway if the connection dies first.
    /// </summary>
    private sealed class HeldLock(NpgsqlConnection conn) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await conn.ExecuteAsync("SELECT pg_advisory_unlock(@key)", new { key = LockKey });
            }
            finally
            {
                await conn.DisposeAsync();
            }
        }
    }
}
