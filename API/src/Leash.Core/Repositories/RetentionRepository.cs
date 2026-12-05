using System.Text.Json;
using Dapper;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Privacy;
using Leash.Core.Repositories.Interfaces;
using Npgsql;

namespace Leash.Core.Repositories;

public sealed class RetentionRepository(NpgsqlDataSource db) : IRetentionRepository
{
    /// <summary>An arbitrary constant naming the retention lock ("LEASH" + 2; the telemetry job's is + 1).</summary>
    private const long LockKey = 0x4C_45_41_53_48_02;

    /// <summary>When an account was last seen: its last sign-in, or the newest app token it was issued, or its creation.</summary>
    private const string LastSeen =
        """
        GREATEST(COALESCE(u."lastLoginAt", u."createdAt"),
                 COALESCE((SELECT max(r."issuedAt") FROM refresh_tokens r WHERE r."userId" = u.id), u."createdAt"))
        """;

    /// <summary>
    /// Staff accounts are left to the people who run Leash: deleting the only
    /// person who can sign in to the console because they were on leave is not
    /// storage limitation, it is an outage.
    /// </summary>
    private const string NotStaff = """NOT u."isOps" AND COALESCE(cardinality(u."staffRoles"), 0) = 0""";

    /// <summary>An unclaimed guest account with nothing booked after the cut-off (D9).</summary>
    private const string ExpiredGuest =
        """
        u.status = ANY(@unclaimed) AND u."createdAt" < @cutoff
        AND NOT EXISTS (SELECT 1 FROM bookings b WHERE b."ownerId" = u.id AND b."endDateTime" >= @cutoff)
        AND NOT EXISTS (SELECT 1 FROM vet_appointments a WHERE a."ownerId" = u.id AND a."endDateTime" >= @cutoff)
        """;

    private static readonly string WarnedInactive =
        $"""
        u.status = @active AND {NotStaff}
        AND u."inactivityWarnedAt" < @warnedBefore
        AND {LastSeen} < u."inactivityWarnedAt"
        """;

    private static readonly string[] Unclaimed = [AccountStatus.Guest, AccountStatus.Pending];

    public async Task<IAsyncDisposable?> TryLockAsync(CancellationToken ct = default)
    {
        var conn = await db.OpenConnectionAsync(ct);
        try
        {
            if (await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
                    "SELECT pg_try_advisory_lock(@key)", new { key = LockKey }, cancellationToken: ct)))
                return new HeldLock(conn);
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }

        await conn.DisposeAsync();
        return null;
    }

    public async Task<int> TrimBatchAsync(RetainedRows rows, DateTimeOffset cutoff, int limit, CancellationToken ct = default)
    {
        var sql = rows switch
        {
            RetainedRows.SecurityActivity =>
                """
                DELETE FROM activity_events WHERE "occurredAt" < @cutoff AND (id, "occurredAt") IN (
                  SELECT id, "occurredAt" FROM activity_events
                  WHERE "occurredAt" < @cutoff AND category = ANY(@security) LIMIT @limit)
                """,
            RetainedRows.ActivityIp =>
                """
                UPDATE activity_events SET ip = NULL WHERE "occurredAt" < @cutoff AND (id, "occurredAt") IN (
                  SELECT id, "occurredAt" FROM activity_events
                  WHERE "occurredAt" < @cutoff AND ip IS NOT NULL LIMIT @limit)
                """,
            RetainedRows.Activity =>
                """
                DELETE FROM activity_events WHERE "occurredAt" < @cutoff AND (id, "occurredAt") IN (
                  SELECT id, "occurredAt" FROM activity_events WHERE "occurredAt" < @cutoff LIMIT @limit)
                """,
            RetainedRows.AuditLog =>
                """
                DELETE FROM admin_audit_log WHERE id IN (
                  SELECT id FROM admin_audit_log WHERE "createdAt" < @cutoff LIMIT @limit)
                """,
            RetainedRows.StaffAccess =>
                """
                DELETE FROM staff_access_log WHERE id IN (
                  SELECT id FROM staff_access_log WHERE "createdAt" < @cutoff LIMIT @limit)
                """,
            RetainedRows.ErasureRecords =>
                """
                DELETE FROM erasure_jobs WHERE id IN (
                  SELECT id FROM erasure_jobs
                  WHERE status = ANY(@finished) AND COALESCE("completedAt", "cancelledAt", "requestedAt") < @cutoff
                  LIMIT @limit)
                """,
            RetainedRows.PrivacyRequests =>
                """
                DELETE FROM privacy_requests WHERE id IN (
                  SELECT id FROM privacy_requests
                  WHERE status <> 'open' AND COALESCE("respondedAt", "receivedAt") < @cutoff LIMIT @limit)
                """,
            RetainedRows.RefreshTokens =>
                """
                DELETE FROM refresh_tokens WHERE id IN (
                  SELECT id FROM refresh_tokens WHERE "expiresAt" < @cutoff LIMIT @limit)
                """,
            RetainedRows.VerificationTokens =>
                """
                DELETE FROM verification_tokens WHERE id IN (
                  SELECT id FROM verification_tokens WHERE "expiresAt" < @cutoff LIMIT @limit)
                """,
            RetainedRows.Notifications =>
                """
                DELETE FROM notifications WHERE id IN (
                  SELECT id FROM notifications WHERE "createdAt" < @cutoff LIMIT @limit)
                """,
            // The same columns, to the same empty values, as the erasure step
            // (ErasureRepository "adoption-answers"); the outcome — status,
            // dates, pet, fee — stays for the shelter (U7).
            RetainedRows.AdoptionAnswers =>
                """
                UPDATE adoption_applications SET
                  "householdAdults" = 0, "householdChildren" = 0, "hasOtherPets" = false, "otherPetsNotes" = '',
                  "homeType" = '', "fencedYard" = false, "ownsHome" = false, "hoursAlonePerDay" = 0,
                  experience = '', message = '', "decisionNote" = ''
                WHERE id IN (
                  SELECT id FROM adoption_applications
                  WHERE status = ANY(@decided) AND "updatedAt" < @cutoff
                    AND ("householdAdults" <> 0 OR "householdChildren" <> 0 OR "hasOtherPets" OR "otherPetsNotes" <> ''
                      OR "homeType" <> '' OR "fencedYard" OR "ownsHome" OR "hoursAlonePerDay" <> 0
                      OR experience <> '' OR message <> '' OR "decisionNote" <> '')
                  LIMIT @limit)
                """,
            RetainedRows.WebhookPayloads =>
                """
                DELETE FROM webhook_events WHERE id IN (
                  SELECT id FROM webhook_events WHERE "receivedAt" < @cutoff LIMIT @limit)
                """,
            RetainedRows.RetentionRuns =>
                """
                DELETE FROM retention_runs WHERE id IN (
                  SELECT id FROM retention_runs WHERE "startedAt" < @cutoff LIMIT @limit)
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(rows)),
        };

        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.ExecuteAsync(new CommandDefinition(sql, new
        {
            cutoff,
            limit,
            security = RetentionRules.SecurityCategories,
            finished = new[] { ErasureJobStatuses.Completed, ErasureJobStatuses.Cancelled },
            decided = new[] { ApplicationStatuses.Completed, ApplicationStatuses.Rejected, ApplicationStatuses.Withdrawn },
        }, cancellationToken: ct));
    }

    public async Task<int> CountPartitionAsync(string partition, CancellationToken ct = default)
    {
        // Into SQL as an identifier, so only the exact managed shape gets here.
        if (TelemetryPartitions.ParseActivityMonth(partition) is null)
            throw new ArgumentException($"{partition} is not an activity partition.", nameof(partition));

        await using var conn = await db.OpenConnectionAsync(ct);
        return (int)await conn.ExecuteScalarAsync<long>(new CommandDefinition(
            $"SELECT count(*) FROM public.\"{partition}\"", cancellationToken: ct));
    }

    public async Task<IReadOnlyList<string>> FindExpiredGuestsAsync(
        DateTimeOffset cutoff, string? after, int limit, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var ids = await conn.QueryAsync<string>(new CommandDefinition(
            $"""
            SELECT u.id FROM users u
            WHERE {ExpiredGuest} AND (@after::text IS NULL OR u.id > @after)
            ORDER BY u.id LIMIT @limit
            """, new { cutoff, after, limit, unclaimed = Unclaimed }, cancellationToken: ct));
        return ids.AsList();
    }

    public async Task<bool> IsExpiredGuestAsync(
        string userId, DateTimeOffset cutoff, ITransactionScope scope, CancellationToken ct = default)
        => await scope.Connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            $"SELECT EXISTS (SELECT 1 FROM users u WHERE u.id = @userId AND {ExpiredGuest})",
            new { userId, cutoff, unclaimed = Unclaimed }, scope.Transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<InactiveAccount>> FindInactiveToWarnAsync(
        DateTimeOffset cutoff, string? after, int limit, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<InactiveAccount>(new CommandDefinition(
            $"""
            SELECT u.id AS "Id", u.email AS "Email", u.name AS "Name" FROM users u
            WHERE u.status = @active AND {NotStaff}
              AND {LastSeen} < @cutoff
              AND (u."inactivityWarnedAt" IS NULL OR u."inactivityWarnedAt" < {LastSeen})
              AND (@after::text IS NULL OR u.id > @after)
            ORDER BY u.id LIMIT @limit
            """, new { cutoff, after, limit, active = AccountStatus.Active }, cancellationToken: ct));
        return rows.AsList();
    }

    public async Task MarkWarnedAsync(string userId, DateTimeOffset at, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """UPDATE users SET "inactivityWarnedAt" = @at WHERE id = @userId""", new { userId, at }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<string>> FindWarnedInactiveAsync(
        DateTimeOffset warnedBefore, string? after, int limit, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var ids = await conn.QueryAsync<string>(new CommandDefinition(
            $"""
            SELECT u.id FROM users u
            WHERE {WarnedInactive} AND (@after::text IS NULL OR u.id > @after)
            ORDER BY u.id LIMIT @limit
            """, new { warnedBefore, after, limit, active = AccountStatus.Active }, cancellationToken: ct));
        return ids.AsList();
    }

    public async Task<bool> IsWarnedInactiveAsync(
        string userId, DateTimeOffset warnedBefore, ITransactionScope scope, CancellationToken ct = default)
        => await scope.Connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            $"SELECT EXISTS (SELECT 1 FROM users u WHERE u.id = @userId AND {WarnedInactive})",
            new { userId, warnedBefore, active = AccountStatus.Active }, scope.Transaction, cancellationToken: ct));

    public async Task<string> StartRunAsync(DateTimeOffset at, CancellationToken ct = default)
    {
        var id = Ids.New("ret");
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """INSERT INTO retention_runs (id, "startedAt", status) VALUES (@id, @at, 'running')""",
            new { id, at }, cancellationToken: ct));
        return id;
    }

    public async Task FinishRunAsync(
        string runId, string status, DateTimeOffset at, IReadOnlyDictionary<string, int> counts, string? error,
        CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            UPDATE retention_runs SET "finishedAt" = @at, status = @status, counts = @counts::jsonb, error = @error
            WHERE id = @runId
            """,
            new { runId, status, at, counts = JsonSerializer.Serialize(counts), error }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<RetentionRunDto>> ListRunsAsync(int limit, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<RunRow>(new CommandDefinition(
            """
            SELECT id AS "Id", "startedAt" AS "StartedAt", "finishedAt" AS "FinishedAt", status AS "Status",
                   counts::text AS "Counts", error AS "Error"
            FROM retention_runs ORDER BY "startedAt" DESC, id DESC LIMIT @limit
            """, new { limit }, cancellationToken: ct));
        return rows.Select(r => new RetentionRunDto(
            r.Id, r.StartedAt, r.FinishedAt, r.Status,
            JsonSerializer.Deserialize<Dictionary<string, int>>(r.Counts) ?? [], r.Error)).ToList();
    }

    private sealed class RunRow
    {
        public string Id { get; set; } = "";
        public DateTimeOffset StartedAt { get; set; }
        public DateTimeOffset? FinishedAt { get; set; }
        public string Status { get; set; } = "";
        public string Counts { get; set; } = "{}";
        public string? Error { get; set; }
    }

    /// <summary>The advisory lock is the connection's: unlocked on dispose, released by PostgreSQL anyway if the connection dies.</summary>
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
