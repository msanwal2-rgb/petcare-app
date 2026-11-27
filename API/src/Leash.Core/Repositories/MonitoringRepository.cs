using System.Globalization;
using System.Net;
using Dapper;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services;
using Npgsql;
using NpgsqlTypes;

namespace Leash.Core.Repositories;

public sealed class MonitoringRepository(NpgsqlDataSource db) : IMonitoringRepository
{
    /// <summary>
    /// Every admin read runs under this. A filter the indexes cannot serve
    /// (an IP over a month, say) gives up with an error instead of grinding
    /// the database the live site runs on.
    /// </summary>
    private const string ReadTimeout = "SET LOCAL statement_timeout = '5s'";

    // ── Write ────────────────────────────────────────────────────────────

    public async Task WriteRequestsAsync(
        IReadOnlyList<ApiRequestRecord> rows, IReadOnlyList<ApiStatsDelta> deltas, CancellationToken ct = default)
    {
        if (rows.Count == 0) return;

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        // Binary COPY: one round trip for the whole batch, no SQL to parse
        // per row — the cheapest way PostgreSQL takes rows in.
        await using (var copy = await conn.BeginBinaryImportAsync(
            """
            COPY api_requests ("occurredAt", method, "routeTemplate", path, query, status, "durationMs",
                               "requestBytes", "responseBytes", "userId", ip, "userAgent", source, "appVersion", "requestId")
            FROM STDIN (FORMAT BINARY)
            """, ct))
        {
            foreach (var row in rows)
            {
                await copy.StartRowAsync(ct);
                await copy.WriteAsync(row.OccurredAt.ToUniversalTime(), NpgsqlDbType.TimestampTz, ct);
                await copy.WriteAsync(row.Method, NpgsqlDbType.Text, ct);
                await copy.WriteAsync(row.RouteTemplate, NpgsqlDbType.Text, ct);
                await copy.WriteAsync(row.Path, NpgsqlDbType.Text, ct);
                await copy.WriteAsync(row.Query, NpgsqlDbType.Text, ct);
                await copy.WriteAsync((short)Math.Clamp(row.Status, 0, 999), NpgsqlDbType.Smallint, ct);
                await copy.WriteAsync(row.DurationMs, NpgsqlDbType.Integer, ct);
                await WriteNullableIntAsync(copy, row.RequestBytes, ct);
                await WriteNullableIntAsync(copy, row.ResponseBytes, ct);
                if (row.UserId is null) await copy.WriteNullAsync(ct);
                else await copy.WriteAsync(row.UserId, NpgsqlDbType.Text, ct);
                if (row.Ip is not null && IPAddress.TryParse(row.Ip, out var ip))
                    await copy.WriteAsync(ip, NpgsqlDbType.Inet, ct);
                else
                    await copy.WriteNullAsync(ct);
                await copy.WriteAsync(row.UserAgent, NpgsqlDbType.Text, ct);
                await copy.WriteAsync(row.Source, NpgsqlDbType.Text, ct);
                await copy.WriteAsync(row.AppVersion, NpgsqlDbType.Text, ct);
                await copy.WriteAsync(row.RequestId, NpgsqlDbType.Text, ct);
            }

            await copy.CompleteAsync(ct);
        }

        // Added to, never replaced: every server adds its own batches, in any
        // order, and the sums come out the same.
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO api_stats_hourly (hour, "routeTemplate", method, "statusClass", source, count,
                                          "durationMsSum", "durationMsMax", "durationBuckets")
            VALUES (@Hour, @Route, @Method, @StatusClass, @Source, @Count, @DurationSum, @DurationMax, @Buckets)
            ON CONFLICT (hour, "routeTemplate", method, "statusClass", source) DO UPDATE SET
              count = api_stats_hourly.count + EXCLUDED.count,
              "durationMsSum" = api_stats_hourly."durationMsSum" + EXCLUDED."durationMsSum",
              "durationMsMax" = GREATEST(api_stats_hourly."durationMsMax", EXCLUDED."durationMsMax"),
              "durationBuckets" = leash_add_counts(api_stats_hourly."durationBuckets", EXCLUDED."durationBuckets")
            """,
            deltas, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
    }

    private static async Task WriteNullableIntAsync(NpgsqlBinaryImporter copy, long? value, CancellationToken ct)
    {
        if (value is null) await copy.WriteNullAsync(ct);
        else await copy.WriteAsync((int)Math.Clamp(value.Value, 0, int.MaxValue), NpgsqlDbType.Integer, ct);
    }

    // ── The list ─────────────────────────────────────────────────────────

    public async Task<(IReadOnlyList<ApiRequestEntity> Rows, string? NextCursor, int Total)> ListRequestsAsync(
        ApiRequestQuery query, DateTimeOffset from, DateTimeOffset to, int limit, int countCap, CancellationToken ct = default)
    {
        // Always time-bounded, so the planner reads only the day partitions
        // the window touches.
        var where = new List<string> { "r.\"occurredAt\" >= @from", "r.\"occurredAt\" < @to" };
        var args = new DynamicParameters();
        args.Add("from", from);
        args.Add("to", to);

        if (query.Status is { } status) { where.Add("r.status = @status"); args.Add("status", status); }
        if (query.StatusClass is { } cls)
        {
            where.Add("r.status >= @classLo AND r.status < @classHi");
            args.Add("classLo", cls * 100);
            args.Add("classHi", cls * 100 + 100);
        }
        if (query.Failed == true) where.Add("r.status >= 400");
        if (query.Method is { } method) { where.Add("r.method = @method"); args.Add("method", method.ToUpperInvariant()); }
        if (query.Route is { } route) { where.Add("r.\"routeTemplate\" = @route"); args.Add("route", route); }
        if (query.UserId is { } user) { where.Add("r.\"userId\" = @user"); args.Add("user", user); }
        if (query.Ip is { } ip) { where.Add("r.ip = CAST(@ip AS inet)"); args.Add("ip", ip); }
        if (query.Source is { } source) { where.Add("r.source = @source"); args.Add("source", source); }
        if (query.MinDurationMs is { } minMs) { where.Add("r.\"durationMs\" >= @minMs"); args.Add("minMs", minMs); }

        var filter = string.Join(" AND ", where);

        var keyset = "TRUE";
        if (Cursor.DecodeParts(query.Cursor, 2) is [var atRaw, var idRaw]
            && DateTimeOffset.TryParse(atRaw, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at)
            && long.TryParse(idRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var afterId))
        {
            keyset = "(r.\"occurredAt\", r.id) < (@at, @afterId)";
            args.Add("at", at);
            args.Add("afterId", afterId);
        }
        args.Add("take", limit + 1);
        args.Add("countLimit", countCap + 1);

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(ReadTimeout, transaction: tx, cancellationToken: ct));

        var rows = (await conn.QueryAsync<ApiRequestEntity>(new CommandDefinition(
            $"""
             SELECT r.id AS "Id", r."occurredAt" AS "OccurredAt", r.method AS "Method",
                    r."routeTemplate" AS "RouteTemplate", r.path AS "Path", r.query AS "Query",
                    r.status::int AS "Status", r."durationMs" AS "DurationMs",
                    r."requestBytes"::bigint AS "RequestBytes", r."responseBytes"::bigint AS "ResponseBytes",
                    r."userId" AS "UserId", u.name AS "UserName", u.email AS "UserEmail",
                    host(r.ip) AS "Ip", r."userAgent" AS "UserAgent", r.source AS "Source",
                    r."appVersion" AS "AppVersion", r."requestId" AS "RequestId"
             FROM api_requests r
             LEFT JOIN users u ON u.id = r."userId"
             WHERE {filter} AND {keyset}
             ORDER BY r."occurredAt" DESC, r.id DESC
             LIMIT @take
             """, args, tx, cancellationToken: ct))).ToList();

        // Counted no further than the cap: an exact count over millions of
        // rows on every page view is what makes log screens slow.
        var total = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT count(*)::int FROM (SELECT 1 FROM api_requests r WHERE {filter} LIMIT @countLimit) capped",
            args, tx, cancellationToken: ct));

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

    // ── The series and the routes ────────────────────────────────────────

    public async Task<IReadOnlyList<ApiSeriesRow>> SeriesAsync(
        DateTimeOffset from, DateTimeOffset to, TimeSpan step, bool raw, string? source, CancellationToken ct = default)
    {
        // Seconds, not a TimeSpan: Dapper sends TimeSpan as SQL `time`, which date_bin refuses.
        var args = new { from, to, stepSeconds = step.TotalSeconds, origin = DateTimeOffset.UnixEpoch, source };

        // Short windows read the raw rows (a 5-minute bucket is finer than the
        // summaries), with the histogram built in the same pass; longer ones
        // read the summaries, whose histograms are summed element by element.
        var sql = raw
            ? $"""
               SELECT date_bin(make_interval(secs => @stepSeconds), r."occurredAt", @origin) AS "At",
                      count(*) FILTER (WHERE r.status < 400) AS "Ok",
                      count(*) FILTER (WHERE r.status >= 400 AND r.status < 500) AS "ClientErrors",
                      count(*) FILTER (WHERE r.status >= 500) AS "ServerErrors",
                      coalesce(sum(r."durationMs"), 0)::bigint AS "DurationSum",
                      coalesce(max(r."durationMs"), 0) AS "DurationMax",
                      {HistogramOf("r.\"durationMs\"")} AS "Buckets"
               FROM api_requests r
               WHERE r."occurredAt" >= @from AND r."occurredAt" < @to
                 AND (CAST(@source AS text) IS NULL OR r.source = @source)
               GROUP BY 1
               ORDER BY 1
               """
            : """
              WITH f AS (
                SELECT date_bin(make_interval(secs => @stepSeconds), s.hour, @origin) AS bucket, s.*
                FROM api_stats_hourly s
                WHERE s.hour >= @from AND s.hour < @to
                  AND (CAST(@source AS text) IS NULL OR s.source = @source)
              ), agg AS (
                SELECT bucket,
                       coalesce(sum(count) FILTER (WHERE "statusClass" < 4), 0)::bigint AS ok,
                       coalesce(sum(count) FILTER (WHERE "statusClass" = 4), 0)::bigint AS c4,
                       coalesce(sum(count) FILTER (WHERE "statusClass" >= 5), 0)::bigint AS c5,
                       coalesce(sum("durationMsSum"), 0)::bigint AS dsum,
                       coalesce(max("durationMsMax"), 0) AS dmax
                FROM f GROUP BY bucket
              ), h AS (
                SELECT f.bucket, u.i, sum(u.v)::bigint AS v
                FROM f CROSS JOIN LATERAL unnest(f."durationBuckets") WITH ORDINALITY AS u(v, i)
                GROUP BY 1, 2
              )
              SELECT agg.bucket AS "At", agg.ok AS "Ok", agg.c4 AS "ClientErrors", agg.c5 AS "ServerErrors",
                     agg.dsum AS "DurationSum", agg.dmax AS "DurationMax",
                     coalesce((SELECT array_agg(h.v ORDER BY h.i) FROM h WHERE h.bucket = agg.bucket), '{}'::bigint[]) AS "Buckets"
              FROM agg
              ORDER BY 1
              """;

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(ReadTimeout, transaction: tx, cancellationToken: ct));
        var rows = (await conn.QueryAsync<ApiSeriesRow>(new CommandDefinition(sql, args, tx, cancellationToken: ct))).AsList();
        await tx.CommitAsync(ct);
        return rows;
    }

    public async Task<IReadOnlyList<ApiRouteRow>> RoutesAsync(
        DateTimeOffset from, DateTimeOffset to, string? source, int take, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(ReadTimeout, transaction: tx, cancellationToken: ct));

        var rows = (await conn.QueryAsync<ApiRouteRow>(new CommandDefinition(
            """
            WITH f AS (
              SELECT * FROM api_stats_hourly s
              WHERE s.hour >= @from AND s.hour < @to
                AND (CAST(@source AS text) IS NULL OR s.source = @source)
            ), top AS (
              SELECT "routeTemplate", method,
                     sum(count)::bigint AS n,
                     coalesce(sum(count) FILTER (WHERE "statusClass" = 4), 0)::bigint AS c4,
                     coalesce(sum(count) FILTER (WHERE "statusClass" >= 5), 0)::bigint AS c5,
                     coalesce(sum("durationMsSum"), 0)::bigint AS dsum,
                     coalesce(max("durationMsMax"), 0) AS dmax
              FROM f GROUP BY 1, 2
              ORDER BY n DESC, 1, 2
              LIMIT @take
            ), h AS (
              SELECT f."routeTemplate", f.method, u.i, sum(u.v)::bigint AS v
              FROM f
              JOIN top USING ("routeTemplate", method)
              CROSS JOIN LATERAL unnest(f."durationBuckets") WITH ORDINALITY AS u(v, i)
              GROUP BY 1, 2, 3
            )
            SELECT top.method AS "Method", top."routeTemplate" AS "Route", top.n AS "Requests",
                   top.c4 AS "ClientErrors", top.c5 AS "ServerErrors",
                   top.dsum AS "DurationSum", top.dmax AS "DurationMax",
                   coalesce((SELECT array_agg(h.v ORDER BY h.i) FROM h
                             WHERE h."routeTemplate" = top."routeTemplate" AND h.method = top.method), '{}'::bigint[]) AS "Buckets"
            FROM top
            ORDER BY top.n DESC, top."routeTemplate", top.method
            """,
            new { from, to, source, take }, tx, cancellationToken: ct))).AsList();

        await tx.CommitAsync(ct);
        return rows;
    }

    /// <summary>
    /// <c>ARRAY[count(*) FILTER (WHERE d &lt;= 10), count(*) FILTER (WHERE d &gt; 10 AND d &lt;= 25), …]</c>
    /// over <see cref="LatencyBuckets.UpperBoundsMs"/> — the same buckets the
    /// hourly summaries store, so the two reads estimate p95 the same way.
    /// </summary>
    private static string HistogramOf(string column)
    {
        var bounds = LatencyBuckets.UpperBoundsMs;
        var parts = new List<string>(bounds.Length + 1);
        for (var i = 0; i < bounds.Length; i++)
        {
            parts.Add(i == 0
                ? $"count(*) FILTER (WHERE {column} <= {bounds[0]})"
                : $"count(*) FILTER (WHERE {column} > {bounds[i - 1]} AND {column} <= {bounds[i]})");
        }
        parts.Add($"count(*) FILTER (WHERE {column} > {bounds[^1]})");
        return $"ARRAY[{string.Join(", ", parts)}]::bigint[]";
    }
}
