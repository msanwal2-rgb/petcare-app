namespace Leash.Core.Models.Dtos;

// ── The request log (STATUS §3-MON, Phase 1) ─────────────────────────────

/// <summary>
/// One API call as the middleware captured it, on its way to
/// <c>api_requests</c>. Never a body, a cookie or an Authorization header;
/// the query string arrives already redacted.
/// </summary>
public sealed record ApiRequestRecord(
    DateTimeOffset OccurredAt,
    string Method,
    string RouteTemplate,
    string Path,
    string Query,
    int Status,
    int DurationMs,
    long? RequestBytes,
    long? ResponseBytes,
    string? UserId,
    string? Ip,
    string UserAgent,
    string Source,
    string AppVersion,
    string RequestId);

/// <summary>A batch's contribution to one row of <c>api_stats_hourly</c>.</summary>
public sealed record ApiStatsDelta(
    DateTimeOffset Hour,
    string Route,
    string Method,
    int StatusClass,
    string Source,
    long Count,
    long DurationSum,
    int DurationMax,
    long[] Buckets);

// ── Queries (bound from the query string) ────────────────────────────────

/// <summary>
/// <c>GET /admin/monitoring/requests</c>. The window defaults to the last 24
/// hours and spans at most 31 days — the retention (owner, 2026-11-28).
/// </summary>
public sealed class ApiRequestQuery
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public int? Status { get; set; }

    /// <summary>The hundreds digit: 2, 3, 4 or 5 (1 for the rare informational).</summary>
    public int? StatusClass { get; set; }

    /// <summary>True: every 4xx and 5xx.</summary>
    public bool? Failed { get; set; }

    public string? Method { get; set; }

    /// <summary>A route template exactly as recorded, e.g. <c>/api/v1/pets/{id}</c>.</summary>
    public string? Route { get; set; }

    public string? UserId { get; set; }
    public string? Ip { get; set; }
    public string? Source { get; set; }
    public int? MinDurationMs { get; set; }
    public string? Cursor { get; set; }
    public int? Limit { get; set; }
}

/// <summary>
/// <c>GET /admin/monitoring/api-series</c> and <c>/api-routes</c>. The window
/// defaults to the last 24 hours and spans at most 400 days (the hourly
/// summaries are kept 13 months).
/// </summary>
public sealed class ApiStatsQuery
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? Source { get; set; }
}

// ── Responses ────────────────────────────────────────────────────────────

public sealed record MonitoringUserDto(string Id, string Name, string Email);

public sealed record ApiRequestDto(
    long Id,
    DateTimeOffset OccurredAt,
    string Method,
    string Route,
    string Path,
    string Query,
    int Status,
    int DurationMs,
    long? RequestBytes,
    long? ResponseBytes,
    MonitoringUserDto? User,
    string? Ip,
    string UserAgent,
    string Source,
    string AppVersion,
    string RequestId);

/// <summary>
/// One page, newest first. <see cref="Total"/> stops counting at 10,000
/// (<see cref="TotalCapped"/>): counting millions of rows exactly on every page
/// is the usual way a log screen becomes slow.
/// </summary>
public sealed record ApiRequestPage(ApiRequestDto[] Items, string? NextCursor, int Total, bool TotalCapped);

/// <summary>
/// One bucket of the success and failure charts. <see cref="Ok"/> is 1xx–3xx,
/// <see cref="ClientErrors"/> 4xx, <see cref="ServerErrors"/> 5xx.
/// <see cref="P95Ms"/> is estimated from the duration histogram: the upper
/// bound of the bucket where 95% of requests are reached.
/// </summary>
public sealed record ApiSeriesPointDto(
    DateTimeOffset At, long Ok, long ClientErrors, long ServerErrors, long Total, int? AvgMs, int? P95Ms);

public sealed record ApiSummaryDto(
    long Requests, long Ok, long ClientErrors, long ServerErrors, double? SuccessRate, int? AvgMs, int? P95Ms);

/// <param name="Bucket"><c>5m</c> (read from the raw requests), <c>1h</c> or <c>1d</c> (from the hourly summaries).</param>
/// <param name="Previous">The same span immediately before, for the tiles' comparison.</param>
/// <param name="DroppedByThisServer">Requests this API process could not record since it started (queue full or a failed write).</param>
public sealed record ApiSeriesDto(
    string Bucket,
    DateTimeOffset From,
    DateTimeOffset To,
    ApiSeriesPointDto[] Points,
    ApiSummaryDto Summary,
    ApiSummaryDto Previous,
    long DroppedByThisServer);

public sealed record ApiRouteStatDto(
    string Method, string Route, long Requests, long ClientErrors, long ServerErrors,
    int? AvgMs, int? P95Ms, int MaxMs);

/// <summary>The busiest 50 routes in the window, busiest first.</summary>
public sealed record ApiRoutesDto(ApiRouteStatDto[] Items);
