using System.Globalization;
using Dapper;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Npgsql;

namespace Leash.Core.Repositories;

public sealed class ActivityRepository(NpgsqlDataSource db) : IActivityRepository
{
    /// <summary>As every admin read (MonitoringRepository): a filter the indexes cannot serve gives up rather than grinding the live database.</summary>
    private const string ReadTimeout = "SET LOCAL statement_timeout = '5s'";

    /// <summary>
    /// The account's own role, for an actor recorded without a capacity:
    /// staff first (a member of staff acting is acting as staff), then the
    /// professional roles, else owner — the customer everybody is.
    /// </summary>
    private const string AccountRole = """
        (SELECT CASE
                  WHEN cardinality(u."staffRoles") > 0 THEN 'staff'
                  WHEN 'vet' = ANY (u.roles) THEN 'vet'
                  WHEN 'caretaker' = ANY (u.roles) THEN 'caretaker'
                  WHEN 'shelter' = ANY (u.roles) THEN 'shelter'
                  ELSE 'owner'
                END
         FROM users u WHERE u.id = @ActorUserId)
        """;

    public Task InsertAsync(ActivityRow row, ITransactionScope scope, CancellationToken ct = default)
        => scope.Connection.ExecuteAsync(new CommandDefinition(
            $"""
             INSERT INTO activity_events
               ("occurredAt", "actorUserId", "actorRole", action, category, "targetType", "targetId",
                "subjectUserId", summary, metadata, ip, source, "requestId")
             VALUES
               (@OccurredAt, @ActorUserId, COALESCE(@ActorRole, {AccountRole}, 'owner'), @Action, @Category,
                @TargetType, @TargetId, @SubjectUserId, @Summary, CAST(@MetadataJson AS jsonb),
                CAST(@Ip AS inet), @Source, @RequestId)
             """,
            row, scope.Transaction, cancellationToken: ct));

    public Task<int> ClearIpForUserAsync(string userId, ITransactionScope scope, CancellationToken ct = default)
        => scope.Connection.ExecuteAsync(new CommandDefinition(
            // Across every month: the partial indexes on actor and subject find
            // the rows; no partition is skipped, because the account's whole
            // history is what is being cleared.
            """
            UPDATE activity_events SET ip = NULL
            WHERE ip IS NOT NULL AND ("actorUserId" = @userId OR "subjectUserId" = @userId)
            """,
            new { userId }, scope.Transaction, cancellationToken: ct));

    public async Task<(IReadOnlyList<ActivityEventEntity> Rows, string? NextCursor, int Total)> ListAsync(
        ActivityQuery query, DateTimeOffset from, DateTimeOffset to, int limit, int countCap, CancellationToken ct = default)
    {
        // Always time-bounded, so only the months the window touches are read.
        var where = new List<string> { "e.\"occurredAt\" >= @from", "e.\"occurredAt\" < @to" };
        var args = new DynamicParameters();
        args.Add("from", from);
        args.Add("to", to);

        if (query.Role is { } role) { where.Add("e.\"actorRole\" = @role"); args.Add("role", role); }
        if (query.Category is { } category) { where.Add("e.category = @category"); args.Add("category", category); }
        if (query.Action is { } action) { where.Add("e.action = @action"); args.Add("action", action); }
        if (query.TargetType is { } targetType) { where.Add("e.\"targetType\" = @targetType"); args.Add("targetType", targetType); }
        if (query.TargetId is { } targetId) { where.Add("e.\"targetId\" = @targetId"); args.Add("targetId", targetId); }
        if (query.Source is { } source) { where.Add("e.source = @source"); args.Add("source", source); }

        var filter = string.Join(" AND ", where);

        var keyset = "TRUE";
        if (Cursor.DecodeParts(query.Cursor, 2) is [var atRaw, var idRaw]
            && DateTimeOffset.TryParse(atRaw, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at)
            && long.TryParse(idRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var afterId))
        {
            keyset = "(e.\"occurredAt\", e.id) < (@at, @afterId)";
            args.Add("at", at);
            args.Add("afterId", afterId);
        }
        args.Add("take", limit + 1);
        args.Add("countLimit", countCap + 1);

        const string Order = "ORDER BY \"occurredAt\" DESC, id DESC";

        // "What this user did, and what was done to them": two index scans,
        // each already newest first and cut to a page, merged. The second
        // excludes rows the first returns (a user who is somehow both), so no
        // row appears twice and the keyset stays a strict order.
        string page, counted;
        if (query.UserId is { } user)
        {
            args.Add("user", user);
            page = $"""
                SELECT * FROM (
                  (SELECT e.* FROM activity_events e
                   WHERE {filter} AND {keyset} AND e."actorUserId" = @user
                   {Order} LIMIT @take)
                  UNION ALL
                  (SELECT e.* FROM activity_events e
                   WHERE {filter} AND {keyset} AND e."subjectUserId" = @user
                     AND e."actorUserId" IS DISTINCT FROM @user
                   {Order} LIMIT @take)
                ) merged
                {Order} LIMIT @take
                """;
            counted = $"""
                SELECT 1 FROM activity_events e
                WHERE {filter} AND (e."actorUserId" = @user OR e."subjectUserId" = @user)
                LIMIT @countLimit
                """;
        }
        else
        {
            page = $"SELECT e.* FROM activity_events e WHERE {filter} AND {keyset} {Order} LIMIT @take";
            counted = $"SELECT 1 FROM activity_events e WHERE {filter} LIMIT @countLimit";
        }

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(ReadTimeout, transaction: tx, cancellationToken: ct));

        var rows = (await conn.QueryAsync<ActivityEventEntity>(new CommandDefinition(
            $"""
             SELECT p.id AS "Id", p."occurredAt" AS "OccurredAt",
                    p."actorUserId" AS "ActorUserId", a.name AS "ActorName", a.email AS "ActorEmail",
                    p."actorRole" AS "ActorRole", p.action AS "Action", p.category AS "Category",
                    p."targetType" AS "TargetType", p."targetId" AS "TargetId",
                    p."subjectUserId" AS "SubjectUserId", s.name AS "SubjectName", s.email AS "SubjectEmail",
                    p.summary AS "Summary", p.metadata::text AS "Metadata", host(p.ip) AS "Ip",
                    p.source AS "Source", p."requestId" AS "RequestId"
             FROM ({page}) p
             LEFT JOIN users a ON a.id = p."actorUserId"
             LEFT JOIN users s ON s.id = p."subjectUserId"
             ORDER BY p."occurredAt" DESC, p.id DESC
             """, args, tx, cancellationToken: ct))).ToList();

        // Counted no further than the cap (see MonitoringRepository).
        var total = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT count(*)::int FROM ({counted}) capped", args, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);

        string? next = null;
        if (rows.Count > limit)
        {
            rows.RemoveAt(rows.Count - 1);
            var last = rows[^1];
            next = Cursor.EncodeParts(
                last.OccurredAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                last.Id.ToString(CultureInfo.InvariantCulture));
        }

        return (rows, next, total);
    }
}
