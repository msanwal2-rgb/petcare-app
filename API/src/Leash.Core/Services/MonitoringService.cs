using System.Threading.Channels;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.Configuration;

namespace Leash.Core.Services;

/// <summary>
/// Request durations are counted into ten fixed buckets — the same in the raw
/// reads and in <c>api_stats_hourly."durationBuckets"</c> — so latency can be
/// summed across hours, routes and servers, which a stored percentile cannot.
/// The price is that p95 is an estimate: the upper bound of the bucket where
/// 95% of requests are reached ("95% finished within 250 ms").
/// </summary>
public static class LatencyBuckets
{
    /// <summary>Upper bounds in ms; the tenth bucket is everything slower than the last.</summary>
    public static readonly int[] UpperBoundsMs = [10, 25, 50, 100, 250, 500, 1_000, 2_500, 5_000];

    public const int Count = 10;

    public static int Index(int ms)
    {
        for (var i = 0; i < UpperBoundsMs.Length; i++)
            if (ms <= UpperBoundsMs[i]) return i;
        return Count - 1;
    }

    /// <summary>The p95 estimate, or null with no requests. Past the last bound it is the slowest request seen.</summary>
    public static int? P95(IReadOnlyList<long> buckets, int maxMs)
    {
        var total = buckets.Sum();
        if (total == 0) return null;

        var threshold = (long)Math.Ceiling(total * 0.95);
        long seen = 0;
        for (var i = 0; i < buckets.Count; i++)
        {
            seen += buckets[i];
            if (seen >= threshold) return i < UpperBoundsMs.Length ? UpperBoundsMs[i] : maxMs;
        }
        return maxMs;
    }

    public static long[] Merge(IEnumerable<long[]> histograms)
    {
        var merged = new long[Count];
        foreach (var histogram in histograms)
            for (var i = 0; i < Math.Min(Count, histogram.Length); i++)
                merged[i] += histogram[i];
        return merged;
    }
}

/// <summary>See <see cref="IMonitoringService"/>.</summary>
public sealed class MonitoringService(
    IMonitoringRepository repository,
    StaffGate gate,
    IApiRequestLog requestLog,
    IUnitOfWork unitOfWork,
    IAuditLog audit,
    IActivityRepository activity,
    IBusinessRepository business,
    IStaffAccessLog access) : IMonitoringService
{
    private const int CountCap = 10_000;
    private const int RouteTake = 50;
    private static readonly TimeSpan DefaultWindow = TimeSpan.FromHours(24);

    public async Task<(ApiRequestPage? Page, AdminRefusal? Refusal)> ListRequestsAsync(
        string callerId, ApiRequestQuery query, DateTimeOffset now, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        var (from, to) = Window(query.From, query.To, now);
        var limit = Math.Clamp(query.Limit ?? 50, 1, 100);

        var (rows, next, total) = await repository.ListRequestsAsync(query, from, to, limit, CountCap, ct);
        var requests = rows.Select(r => r.ToDto()).ToArray();
        await access.RecordAsync(callerId, StaffAccessKinds.Requests, requests.Select(r => r.User?.Id), filters: Filters(query), rowCount: requests.Length, ct: ct);

        return (new ApiRequestPage(requests, next, Math.Min(total, CountCap), total > CountCap), null);
    }

    public async Task<(ApiSeriesDto? Series, AdminRefusal? Refusal)> ApiSeriesAsync(
        string callerId, ApiStatsQuery query, DateTimeOffset now, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        var (requestedFrom, to) = Window(query.From, query.To, now);
        var (label, step, raw) = BucketFor(to - requestedFrom);

        // Whole buckets: the first point starts at or before the window, so
        // no point is a fraction of a bucket that reads as a dip.
        var from = Floor(requestedFrom, step);

        var rows = await repository.SeriesAsync(from, to, step, raw, query.Source, ct);
        var byStart = rows.ToDictionary(r => r.At.UtcTicks);

        var points = new List<ApiSeriesPointDto>();
        for (var at = from; at < to; at += step)
        {
            points.Add(byStart.TryGetValue(at.UtcTicks, out var row)
                ? Point(row)
                : new ApiSeriesPointDto(at, 0, 0, 0, 0, null, null));
        }

        var span = to - from;
        var previous = await repository.SeriesAsync(from - span, from, step, raw, query.Source, ct);

        return (new ApiSeriesDto(
            label, from, to, [.. points], Summarise(rows), Summarise(previous), requestLog.Dropped), null);
    }

    public async Task<(ApiRoutesDto? Routes, AdminRefusal? Refusal)> ApiRoutesAsync(
        string callerId, ApiStatsQuery query, DateTimeOffset now, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        var (from, to) = Window(query.From, query.To, now);
        var rows = await repository.RoutesAsync(Floor(from, TimeSpan.FromHours(1)), to, query.Source, RouteTake, ct);

        return (new ApiRoutesDto([.. rows.Select(r => new ApiRouteStatDto(
            r.Method, r.Route, r.Requests, r.ClientErrors, r.ServerErrors,
            Average(r.DurationSum, r.Requests), LatencyBuckets.P95(r.Buckets, r.DurationMax), r.DurationMax))]), null);
    }

    // ── Errors (Phase 2) ─────────────────────────────────────────────────

    public async Task<(ErrorGroupPage? Page, AdminRefusal? Refusal)> ListErrorGroupsAsync(
        string callerId, ErrorGroupQuery query, DateTimeOffset now, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        var limit = Math.Clamp(query.Limit ?? 50, 1, 100);
        var (rows, next, total) = await repository.ListErrorGroupsAsync(query, limit, CountCap, ct);

        return (new ErrorGroupPage(
            [.. rows.Select(r => r.ToDto())], next, Math.Min(total, CountCap), total > CountCap), null);
    }

    public async Task<(ErrorGroupDetailDto? Detail, AdminRefusal? Refusal)> GetErrorGroupAsync(
        string callerId, string fingerprint, ErrorEventQuery query, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        var group = await repository.GetErrorGroupAsync(fingerprint, ct: ct);
        if (group is null) return (null, NoSuchError);

        var limit = Math.Clamp(query.Limit ?? 20, 1, 100);
        var (events, next) = await repository.ListErrorEventsAsync(fingerprint, query.Cursor, limit, ct);
        var users = await repository.UsersAffectedAsync(fingerprint, ct);
        ErrorEventDto[] shown = [.. events.Select(e => e.ToDto())];
        await access.RecordAsync(callerId, StaffAccessKinds.ErrorEvents, shown.Select(e => e.User?.Id), fingerprint,
            new Dictionary<string, object?> { ["page"] = query.Cursor is null ? null : "next" }, shown.Length, ct);

        return (new ErrorGroupDetailDto(group.ToDto(), users, shown, next), null);
    }

    public async Task<(ErrorGroupDto? Group, AdminRefusal? Refusal)> SetErrorStatusAsync(
        StaffActor actor, string fingerprint, string status, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(actor.UserId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        await using var scope = await unitOfWork.BeginAsync(ct);

        var group = await repository.GetErrorGroupAsync(fingerprint, scope, ct);
        if (group is null) return (null, NoSuchError);
        if (group.Status == status) return (group.ToDto(), null);

        await repository.SetErrorStatusAsync(fingerprint, status, Ids.Now(), actor.UserId, scope, ct);

        var action = status switch
        {
            ErrorStatuses.Resolved => "error.resolve",
            ErrorStatuses.Ignored => "error.ignore",
            _ => "error.reopen",
        };
        await audit.RecordAsync(
            actor, action, "error_group", fingerprint, $"Marked \"{group.Title}\" {status}",
            new { from = group.Status, to = status }, scope, ct);

        var updated = await repository.GetErrorGroupAsync(fingerprint, scope, ct);
        await scope.CommitAsync(ct);
        return (updated!.ToDto(), null);
    }

    private static readonly AdminRefusal NoSuchError = new(AdminFailure.NotFound, "No such error.");

    // ── Activity (Phase 3) ───────────────────────────────────────────────

    private static readonly TimeSpan DefaultActivityWindow = TimeSpan.FromDays(7);

    public async Task<(ActivityPage? Page, AdminRefusal? Refusal)> ListActivityAsync(
        string callerId, ActivityQuery query, DateTimeOffset now, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        var to = query.To ?? now;
        var from = query.From ?? to - DefaultActivityWindow;
        var limit = Math.Clamp(query.Limit ?? 50, 1, 100);

        var (rows, next, total) = await activity.ListAsync(query, from, to, limit, CountCap, ct);
        ActivityEventDto[] shown = [.. rows.Select(r => r.ToDto())];
        await access.RecordAsync(callerId, StaffAccessKinds.Activity, shown.SelectMany(e => new[] { e.Actor?.Id, e.Subject?.Id }),
            filters: Filters(query), rowCount: shown.Length, ct: ct);

        return (new ActivityPage(shown, next, Math.Min(total, CountCap), total > CountCap), null);
    }

    // ── The business section (Phase 4) ───────────────────────────────────

    private const int LeaderboardSize = 10;

    public async Task<(BusinessOverviewDto? Overview, AdminRefusal? Refusal)> BusinessAsync(
        string callerId, BusinessQuery query, DateTimeOffset now, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        var (from, to) = Window(query.From, query.To, now);
        var all = query.IncludeCancelled == true;
        var rows = await business.ReadAsync(from, to, all, LeaderboardSize, ct);

        static BusinessTilesDto Tiles(TilesRow t) => new(t.Bookings, t.Visits, t.CompletedCareCents, t.LeashTakingsCents);
        static LeaderDto[] Board(IReadOnlyList<LeaderRow> r) => [.. r.Select(l => new LeaderDto(l.UserId, l.Name, l.ProfileId, l.Value))];

        // The leaderboards name people and what they spent or earned.
        IEnumerable<LeaderRow> boards = [.. rows.OwnersBooking, .. rows.VetsBooked, .. rows.CaretakersBooked, .. rows.VetsEarning, .. rows.CaretakersEarning];
        await access.RecordAsync(callerId, StaffAccessKinds.Business,
            [.. boards.Select(l => l.UserId), .. rows.OwnersSpending.Select(s => s.UserId)],
            filters: new Dictionary<string, object?> { ["includeCancelled"] = all ? true : null }, ct: ct);

        return (new BusinessOverviewDto(
            from, to, all, Tiles(rows.Tiles), Tiles(rows.Previous),
            Board(rows.OwnersBooking), Board(rows.VetsBooked), Board(rows.CaretakersBooked),
            Board(rows.VetsEarning), Board(rows.CaretakersEarning),
            [.. rows.OwnersSpending.Select(s => new SpenderDto(
                s.UserId, s.Name, s.ThroughLeashCents, s.SettledOfflineCents, s.TotalCents))]), null);
    }

    public async Task<(ActivityCatalogueDto? Catalogue, AdminRefusal? Refusal)> ActivityCatalogueAsync(
        string callerId, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        return (new ActivityCatalogueDto(
            [.. ActivityActions.All.Select(a => new ActivityActionDto(a.Name, a.Category, a.Label))],
            ActivityCategories.All, ActorRoles.All), null);
    }

    /// <summary>
    /// Five-minute buckets from the raw requests up to six hours; hourly from
    /// the summaries up to eight days; daily beyond. Each keeps a chart at
    /// 12–200 points, which is what fits a screen.
    /// </summary>
    private static (string Label, TimeSpan Step, bool Raw) BucketFor(TimeSpan span)
        => span <= TimeSpan.FromHours(6) ? ("5m", TimeSpan.FromMinutes(5), true)
         : span <= TimeSpan.FromDays(8) ? ("1h", TimeSpan.FromHours(1), false)
         : ("1d", TimeSpan.FromDays(1), false);

    /// <summary>The request log's filters, as a staff access record keeps them: an IP filter is recorded as used, not its value.</summary>
    private static Dictionary<string, object?> Filters(ApiRequestQuery q) => new()
    {
        ["status"] = q.Status, ["statusClass"] = q.StatusClass, ["failed"] = q.Failed, ["method"] = q.Method, ["route"] = q.Route,
        ["userId"] = q.UserId, ["ip"] = StaffAccessLog.Typed(q.Ip), ["source"] = q.Source, ["minDurationMs"] = q.MinDurationMs,
        ["page"] = q.Cursor is null ? null : "next",
    };

    private static Dictionary<string, object?> Filters(ActivityQuery q) => new()
    {
        ["userId"] = q.UserId, ["role"] = q.Role, ["category"] = q.Category, ["action"] = q.Action, ["targetType"] = q.TargetType,
        ["targetId"] = q.TargetId, ["source"] = q.Source, ["page"] = q.Cursor is null ? null : "next",
    };

    private static (DateTimeOffset From, DateTimeOffset To) Window(
        DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset now)
    {
        var end = (to ?? now).ToUniversalTime();
        return ((from ?? end - DefaultWindow).ToUniversalTime(), end);
    }

    /// <summary>Down to a whole step since the Unix epoch — the same alignment <c>date_bin</c> uses in the repository.</summary>
    private static DateTimeOffset Floor(DateTimeOffset at, TimeSpan step)
    {
        var ticks = (at.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) / step.Ticks * step.Ticks;
        return new DateTimeOffset(DateTimeOffset.UnixEpoch.UtcTicks + ticks, TimeSpan.Zero);
    }

    private static ApiSeriesPointDto Point(ApiSeriesRow row)
    {
        var total = row.Ok + row.ClientErrors + row.ServerErrors;
        return new ApiSeriesPointDto(
            row.At, row.Ok, row.ClientErrors, row.ServerErrors, total,
            Average(row.DurationSum, total), LatencyBuckets.P95(row.Buckets, row.DurationMax));
    }

    private static ApiSummaryDto Summarise(IReadOnlyList<ApiSeriesRow> rows)
    {
        var ok = rows.Sum(r => r.Ok);
        var client = rows.Sum(r => r.ClientErrors);
        var server = rows.Sum(r => r.ServerErrors);
        var total = ok + client + server;
        var max = rows.Count == 0 ? 0 : rows.Max(r => r.DurationMax);

        return new ApiSummaryDto(
            total, ok, client, server,
            total == 0 ? null : (double)ok / total,
            Average(rows.Sum(r => r.DurationSum), total),
            LatencyBuckets.P95(LatencyBuckets.Merge(rows.Select(r => r.Buckets)), max));
    }

    private static int? Average(long sum, long count)
        => count == 0 ? null : (int)Math.Round((double)sum / count);
}

/// <summary>See <see cref="IApiRequestLog"/>.</summary>
public sealed class ApiRequestLog : IApiRequestLog
{
    private const int BatchSize = 500;

    private readonly IMonitoringRepository _repository;
    private readonly Channel<ApiRequestRecord> _queue;
    private long _dropped;

    public ApiRequestLog(IMonitoringRepository repository, IConfiguration config)
    {
        _repository = repository;

        // Bounded, and TryWrite on a full "Wait" channel returns false rather
        // than waiting — which is what lets a full queue be counted.
        var capacity = Math.Clamp(config.GetValue("Telemetry:Requests:QueueCapacity", 10_000), 1, 1_000_000);
        _queue = Channel.CreateBounded<ApiRequestRecord>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
        });
    }

    public long Dropped => Interlocked.Read(ref _dropped);

    public bool TryEnqueue(ApiRequestRecord record)
    {
        if (_queue.Writer.TryWrite(record)) return true;
        Interlocked.Increment(ref _dropped);
        return false;
    }

    public ValueTask<bool> WaitForWorkAsync(CancellationToken ct = default) => _queue.Reader.WaitToReadAsync(ct);

    public async Task<int> FlushAsync(CancellationToken ct = default)
    {
        var written = 0;
        var batch = new List<ApiRequestRecord>(BatchSize);

        while (true)
        {
            batch.Clear();
            while (batch.Count < BatchSize && _queue.Reader.TryRead(out var record)) batch.Add(record);
            if (batch.Count == 0) return written;

            try
            {
                await _repository.WriteRequestsAsync(batch, Summarise(batch), ct);
            }
            catch
            {
                // The batch is gone either way; say so on the screen.
                Interlocked.Add(ref _dropped, batch.Count);
                throw;
            }

            written += batch.Count;
            if (batch.Count < BatchSize) return written;
        }
    }

    /// <summary>
    /// The batch as additions to its hourly rows, in key order — so two
    /// servers flushing at once lock the summary rows in the same order and
    /// cannot deadlock each other.
    /// </summary>
    public static IReadOnlyList<ApiStatsDelta> Summarise(IReadOnlyList<ApiRequestRecord> batch)
        => [.. batch
            .GroupBy(r => (
                Hour: HourOf(r.OccurredAt),
                r.RouteTemplate,
                r.Method,
                StatusClass: Math.Clamp(r.Status / 100, 1, 5),
                r.Source))
            .OrderBy(g => g.Key.Hour)
            .ThenBy(g => g.Key.RouteTemplate, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Method, StringComparer.Ordinal)
            .ThenBy(g => g.Key.StatusClass)
            .ThenBy(g => g.Key.Source, StringComparer.Ordinal)
            .Select(g =>
            {
                var buckets = new long[LatencyBuckets.Count];
                foreach (var r in g) buckets[LatencyBuckets.Index(r.DurationMs)]++;
                return new ApiStatsDelta(
                    g.Key.Hour, g.Key.RouteTemplate, g.Key.Method, g.Key.StatusClass, g.Key.Source,
                    g.LongCount(), g.Sum(r => (long)r.DurationMs), g.Max(r => r.DurationMs), buckets);
            })];

    private static DateTimeOffset HourOf(DateTimeOffset at)
    {
        var utc = at.ToUniversalTime();
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
    }
}
