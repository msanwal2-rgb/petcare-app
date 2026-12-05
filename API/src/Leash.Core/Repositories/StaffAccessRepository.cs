using System.Globalization;
using Dapper;
using Leash.Core.Models.Dtos;
using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Npgsql;

namespace Leash.Core.Repositories;

/// <summary>See <see cref="IStaffAccessRepository"/>.</summary>
public sealed class StaffAccessRepository(NpgsqlDataSource db) : IStaffAccessRepository
{
    public async Task InsertAsync(
        string actorUserId, string what, string[] subjectUserIds, string targetId, string? filtersJson, int rowCount,
        DateTimeOffset at, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO staff_access_log (id, "actorUserId", what, "subjectUserIds", "targetId", filters, "rowCount", "createdAt")
            VALUES (@id, @actorUserId, @what, @subjectUserIds, @targetId, CAST(@filtersJson AS jsonb), @rowCount, @at)
            """,
            new { id = Ids.New("acc"), actorUserId, what, subjectUserIds, targetId, filtersJson, rowCount, at },
            cancellationToken: ct));
    }

    public async Task<(IReadOnlyList<StaffAccessRow> Rows, string? NextCursor, int Total)> ListAsync(
        StaffAccessQuery query, int limit, CancellationToken ct = default)
    {
        var where = new List<string>();
        var args = new DynamicParameters();

        if (query.SubjectUserId is { Length: > 0 } subject)
        {
            where.Add("a.\"subjectUserIds\" @> ARRAY[@subject]::text[]");
            args.Add("subject", subject);
        }
        if (query.ActorUserId is { Length: > 0 } actor) { where.Add("a.\"actorUserId\" = @actor"); args.Add("actor", actor); }
        if (query.What is { Length: > 0 } what) { where.Add("a.what = @what"); args.Add("what", what); }

        var filter = where.Count == 0 ? "TRUE" : string.Join(" AND ", where);
        var keyset = "TRUE";
        if (Cursor.DecodeParts(query.Cursor, 2) is [var atRaw, var seqRaw]
            && DateTimeOffset.TryParse(atRaw, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at)
            && long.TryParse(seqRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seq))
        {
            keyset = "(a.\"createdAt\", a.seq) < (@at, @seq)";
            args.Add("at", at);
            args.Add("seq", seq);
        }
        args.Add("take", limit + 1);

        await using var conn = await db.OpenConnectionAsync(ct);
        var rows = (await conn.QueryAsync<StaffAccessRow>(new CommandDefinition(
            $"""
             SELECT a.id AS "Id", a."actorUserId" AS "ActorUserId", COALESCE(u.name, '') AS "ActorName",
                    a.what AS "What", a."subjectUserIds" AS "SubjectUserIds", a."targetId" AS "TargetId",
                    a.filters::text AS "Filters", a."rowCount" AS "RowCount",
                    a."createdAt" AS "CreatedAt", a.seq AS "Seq"
             FROM staff_access_log a LEFT JOIN users u ON u.id = a."actorUserId"
             WHERE {filter} AND {keyset}
             ORDER BY a."createdAt" DESC, a.seq DESC
             LIMIT @take
             """, args, cancellationToken: ct))).ToList();

        var total = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT count(*)::int FROM staff_access_log a WHERE {filter}", args, cancellationToken: ct));

        string? next = null;
        if (rows.Count > limit)
        {
            rows.RemoveAt(rows.Count - 1);
            var last = rows[^1];
            next = Cursor.EncodeParts(
                last.CreatedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                last.Seq.ToString(CultureInfo.InvariantCulture));
        }

        return (rows, next, total);
    }
}
