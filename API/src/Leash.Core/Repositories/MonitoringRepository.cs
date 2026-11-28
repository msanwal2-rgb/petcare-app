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

    /// <summary>
    /// For the reads that group the hourly summaries. A 30-day window is about
    /// 250,000 summary rows; at the default 4 MB the grouping spills to disk
    /// and took ~430 ms on the Phase 5 load database, in memory ~120 ms.
    /// Transaction-local, admin-only, and a handful of these run at a time.
    /// </summary>
    private const string SummaryMemory = "SET LOCAL work_mem = '32MB'";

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
        // read the summaries, whose histograms are summed element by element —
        // in the same single grouped pass, one sum per bucket. (The first
        // version unnested every histogram in a CTE and picked each bucket's
        // back out with a correlated subquery, which the planner ran as a
        // rescan of the whole window per bucket: 2.2 s for 7 days and 268 s
        // for 400 on the Phase 5 load database.)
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
            : $"""
               SELECT date_bin(make_interval(secs => @stepSeconds), s.hour, @origin) AS "At",
                      coalesce(sum(s.count) FILTER (WHERE s."statusClass" < 4), 0)::bigint AS "Ok",
                      coalesce(sum(s.count) FILTER (WHERE s."statusClass" = 4), 0)::bigint AS "ClientErrors",
                      coalesce(sum(s.count) FILTER (WHERE s."statusClass" >= 5), 0)::bigint AS "ServerErrors",
                      coalesce(sum(s."durationMsSum"), 0)::bigint AS "DurationSum",
                      coalesce(max(s."durationMsMax"), 0) AS "DurationMax",
                      {SummedHistogram("s.\"durationBuckets\"")} AS "Buckets"
               FROM api_stats_hourly s
               WHERE s.hour >= @from AND s.hour < @to
                 AND (CAST(@source AS text) IS NULL OR s.source = @source)
               GROUP BY 1
               ORDER BY 1
               """;

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(ReadTimeout, transaction: tx, cancellationToken: ct));
        if (!raw) await conn.ExecuteAsync(new CommandDefinition(SummaryMemory, transaction: tx, cancellationToken: ct));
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
        await conn.ExecuteAsync(new CommandDefinition(SummaryMemory, transaction: tx, cancellationToken: ct));

        // One grouped pass, the histogram summed bucket by bucket beside the
        // counts (see SeriesAsync for the shape this replaced: 3.4 s → ~120 ms
        // for 30 days on the Phase 5 load database).
        var rows = (await conn.QueryAsync<ApiRouteRow>(new CommandDefinition(
            $"""
             SELECT s.method AS "Method", s."routeTemplate" AS "Route", sum(s.count)::bigint AS "Requests",
                    coalesce(sum(s.count) FILTER (WHERE s."statusClass" = 4), 0)::bigint AS "ClientErrors",
                    coalesce(sum(s.count) FILTER (WHERE s."statusClass" >= 5), 0)::bigint AS "ServerErrors",
                    coalesce(sum(s."durationMsSum"), 0)::bigint AS "DurationSum",
                    coalesce(max(s."durationMsMax"), 0) AS "DurationMax",
                    {SummedHistogram("s.\"durationBuckets\"")} AS "Buckets"
             FROM api_stats_hourly s
             WHERE s.hour >= @from AND s.hour < @to
               AND (CAST(@source AS text) IS NULL OR s.source = @source)
             GROUP BY s."routeTemplate", s.method
             ORDER BY "Requests" DESC, s."routeTemplate", s.method
             LIMIT @take
             """,
            new { from, to, source, take }, tx, cancellationToken: ct))).AsList();

        await tx.CommitAsync(ct);
        return rows;
    }

    // ── Errors (Phase 2) ─────────────────────────────────────────────────

    private const string GroupColumns =
        """
        g.fingerprint AS "Fingerprint", g.origin AS "Origin", g.title AS "Title",
        g."exceptionType" AS "ExceptionType", g."routeTemplate" AS "RouteTemplate", g.status AS "Status",
        g."eventCount" AS "EventCount", g."firstSeenAt" AS "FirstSeenAt", g."lastSeenAt" AS "LastSeenAt",
        g."resolvedAt" AS "ResolvedAt", g."resolvedBy" AS "ResolvedBy",
        u.name AS "ResolvedByName", u.email AS "ResolvedByEmail"
        """;

    public async Task WriteErrorsAsync(
        IReadOnlyList<ErrorEventWrite> events, IReadOnlyList<ErrorGroupDelta> groups, CancellationToken ct = default)
    {
        if (events.Count == 0) return;

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        // Errors are few, so a plain multi-row INSERT rather than COPY.
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO error_events (fingerprint, "occurredAt", origin, level, "exceptionType", message, "stackTrace",
                                      method, "routeTemplate", path, status, "userId", ip, "userAgent", source,
                                      "appVersion", "requestId", metadata)
            VALUES (@Fingerprint, @OccurredAt, @Origin, @Level, @ExceptionType, @Message, @StackTrace,
                    @Method, @Route, @Path, @Status, @UserId, CAST(@Ip AS inet), @UserAgent, @Source,
                    @AppVersion, @RequestId, CAST(@Metadata AS jsonb))
            """,
            events.Select(e => new
            {
                e.Fingerprint, e.OccurredAt, e.Origin, e.Level, e.ExceptionType, e.Message, e.StackTrace,
                e.Method, e.Route, e.Path, e.Status, e.UserId,
                Ip = e.Ip is not null && IPAddress.TryParse(e.Ip, out _) ? e.Ip : null,
                e.UserAgent, e.Source, e.AppVersion, e.RequestId, e.Metadata,
            }),
            tx, cancellationToken: ct));

        // Counts are added, never replaced. A resolved problem reopens only
        // when this batch saw it after the resolution — an occurrence queued
        // before the fix shipped must not undo it. An ignored one stays so.
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO error_groups (fingerprint, origin, title, "exceptionType", "routeTemplate", status,
                                      "eventCount", "firstSeenAt", "lastSeenAt")
            VALUES (@Fingerprint, @Origin, @Title, @ExceptionType, @Route, 'open', @Count, @FirstSeenAt, @LastSeenAt)
            ON CONFLICT (fingerprint) DO UPDATE SET
              "eventCount" = error_groups."eventCount" + EXCLUDED."eventCount",
              "firstSeenAt" = LEAST(error_groups."firstSeenAt", EXCLUDED."firstSeenAt"),
              "lastSeenAt" = GREATEST(error_groups."lastSeenAt", EXCLUDED."lastSeenAt"),
              title = CASE WHEN EXCLUDED."lastSeenAt" >= error_groups."lastSeenAt"
                           THEN EXCLUDED.title ELSE error_groups.title END,
              status = CASE WHEN error_groups.status = 'resolved' AND EXCLUDED."lastSeenAt" > error_groups."resolvedAt"
                            THEN 'open' ELSE error_groups.status END,
              "resolvedBy" = CASE WHEN error_groups.status = 'resolved' AND EXCLUDED."lastSeenAt" > error_groups."resolvedAt"
                                  THEN NULL ELSE error_groups."resolvedBy" END,
              "resolvedAt" = CASE WHEN error_groups.status = 'resolved' AND EXCLUDED."lastSeenAt" > error_groups."resolvedAt"
                                  THEN NULL ELSE error_groups."resolvedAt" END
            """,
            groups, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
    }

    public async Task<(IReadOnlyList<ErrorGroupEntity> Rows, string? NextCursor, int Total)> ListErrorGroupsAsync(
        ErrorGroupQuery query, int limit, int countCap, CancellationToken ct = default)
    {
        var where = new List<string> { "TRUE" };
        var args = new DynamicParameters();

        if (query.Status is { } status) { where.Add("g.status = @status"); args.Add("status", status); }
        if (query.Origin is { } origin) { where.Add("g.origin = @origin"); args.Add("origin", origin); }
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            where.Add(@"g.title ILIKE @q ESCAPE '\'");
            args.Add("q", "%" + query.Q.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%");
        }
        if (query.From is { } from) { where.Add("g.\"lastSeenAt\" >= @from"); args.Add("from", from); }
        if (query.To is { } to) { where.Add("g.\"lastSeenAt\" < @to"); args.Add("to", to); }

        var filter = string.Join(" AND ", where);

        var keyset = "TRUE";
        if (Cursor.DecodeParts(query.Cursor, 2) is [var atRaw, var afterFingerprint]
            && DateTimeOffset.TryParse(atRaw, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at))
        {
            keyset = "(g.\"lastSeenAt\", g.fingerprint) < (@at, @afterFingerprint)";
            args.Add("at", at);
            args.Add("afterFingerprint", afterFingerprint);
        }
        args.Add("take", limit + 1);
        args.Add("countLimit", countCap + 1);

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(ReadTimeout, transaction: tx, cancellationToken: ct));

        var rows = (await conn.QueryAsync<ErrorGroupEntity>(new CommandDefinition(
            $"""
             SELECT {GroupColumns}
             FROM error_groups g LEFT JOIN users u ON u.id = g."resolvedBy"
             WHERE {filter} AND {keyset}
             ORDER BY g."lastSeenAt" DESC, g.fingerprint DESC
             LIMIT @take
             """, args, tx, cancellationToken: ct))).ToList();

        var total = await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT count(*)::int FROM (SELECT 1 FROM error_groups g WHERE {filter} LIMIT @countLimit) capped",
            args, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);

        string? next = null;
        if (rows.Count > limit)
        {
            rows.RemoveAt(rows.Count - 1);
            var last = rows[^1];
            next = Cursor.EncodeParts(
                last.LastSeenAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture), last.Fingerprint);
        }

        return (rows, next, total);
    }

    public async Task<ErrorGroupEntity?> GetErrorGroupAsync(
        string fingerprint, ITransactionScope? scope = null, CancellationToken ct = default)
    {
        await using var session = await DbSession.OpenAsync(db, scope, ct);
        return await session.Connection.QuerySingleOrDefaultAsync<ErrorGroupEntity>(new CommandDefinition(
            $"""
             SELECT {GroupColumns}
             FROM error_groups g LEFT JOIN users u ON u.id = g."resolvedBy"
             WHERE g.fingerprint = @fingerprint
             {(scope is null ? "" : "FOR UPDATE OF g")}
             """,
            new { fingerprint }, session.Transaction, cancellationToken: ct));
    }

    public async Task<(IReadOnlyList<ErrorEventEntity> Rows, string? NextCursor)> ListErrorEventsAsync(
        string fingerprint, string? cursor, int limit, CancellationToken ct = default)
    {
        var args = new DynamicParameters();
        args.Add("fingerprint", fingerprint);
        args.Add("take", limit + 1);

        var keyset = "TRUE";
        if (Cursor.DecodeParts(cursor, 2) is [var atRaw, var idRaw]
            && DateTimeOffset.TryParse(atRaw, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at)
            && long.TryParse(idRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var afterId))
        {
            keyset = "(e.\"occurredAt\", e.id) < (@at, @afterId)";
            args.Add("at", at);
            args.Add("afterId", afterId);
        }

        await using var conn = await db.OpenConnectionAsync(ct);
        var rows = (await conn.QueryAsync<ErrorEventEntity>(new CommandDefinition(
            $"""
             SELECT e.id AS "Id", e."occurredAt" AS "OccurredAt", e.level AS "Level",
                    e."exceptionType" AS "ExceptionType", e.message AS "Message", e."stackTrace" AS "StackTrace",
                    e.method AS "Method", e."routeTemplate" AS "RouteTemplate", e.path AS "Path",
                    e.status::int AS "Status", e."userId" AS "UserId", u.name AS "UserName", u.email AS "UserEmail",
                    host(e.ip) AS "Ip", e."userAgent" AS "UserAgent", e.source AS "Source",
                    e."appVersion" AS "AppVersion", e."requestId" AS "RequestId", e.metadata::text AS "Metadata"
             FROM error_events e LEFT JOIN users u ON u.id = e."userId"
             WHERE e.fingerprint = @fingerprint AND {keyset}
             ORDER BY e."occurredAt" DESC, e.id DESC
             LIMIT @take
             """, args, cancellationToken: ct))).ToList();

        string? next = null;
        if (rows.Count > limit)
        {
            rows.RemoveAt(rows.Count - 1);
            var last = rows[^1];
            next = Cursor.EncodeParts(
                last.OccurredAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                last.Id.ToString(CultureInfo.InvariantCulture));
        }

        return (rows, next);
    }

    public async Task<int> UsersAffectedAsync(string fingerprint, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(DISTINCT \"userId\")::int FROM error_events WHERE fingerprint = @fingerprint",
            new { fingerprint }, cancellationToken: ct));
    }

    public async Task SetErrorStatusAsync(
        string fingerprint, string status, DateTimeOffset at, string byUserId,
        ITransactionScope scope, CancellationToken ct = default)
    {
        await using var session = await DbSession.OpenAsync(db, scope, ct);
        await session.Connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE error_groups SET
              status = @status,
              "resolvedAt" = CASE WHEN @status = 'resolved' THEN @at ELSE NULL END,
              "resolvedBy" = CASE WHEN @status = 'resolved' THEN @byUserId ELSE NULL END
            WHERE fingerprint = @fingerprint
            """,
            new { fingerprint, status, at, byUserId }, session.Transaction, cancellationToken: ct));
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

    /// <summary>
    /// <c>ARRAY[coalesce(sum(h[1]), 0), …, coalesce(sum(h[n]), 0)]</c> — the
    /// summaries' stored histograms added element by element inside a GROUP
    /// BY, one bucket per <see cref="LatencyBuckets.UpperBoundsMs"/> bound plus
    /// the slower-than-all bucket (the arrays the writer stores).
    /// </summary>
    private static string SummedHistogram(string column)
    {
        var parts = Enumerable.Range(1, LatencyBuckets.UpperBoundsMs.Length + 1)
            .Select(i => $"coalesce(sum({column}[{i}]), 0)");
        return $"ARRAY[{string.Join(", ", parts)}]::bigint[]";
    }
}
