using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;

namespace Leash.Core.Repositories.Interfaces;

/// <summary>The request log's tables (006): written in batches, read by the admin monitoring screens.</summary>
public interface IMonitoringRepository
{
    /// <summary>
    /// One transaction: the rows by binary <c>COPY</c> into <c>api_requests</c>,
    /// and each delta added to its <c>api_stats_hourly</c> row. Pass the deltas
    /// in key order, so two servers flushing at once lock rows in the same order.
    /// </summary>
    Task WriteRequestsAsync(
        IReadOnlyList<ApiRequestRecord> rows, IReadOnlyList<ApiStatsDelta> deltas, CancellationToken ct = default);

    /// <summary>Newest first, keyset on (occurredAt, id). The total counts no further than <paramref name="countCap"/> + 1.</summary>
    Task<(IReadOnlyList<ApiRequestEntity> Rows, string? NextCursor, int Total)> ListRequestsAsync(
        ApiRequestQuery query, DateTimeOffset from, DateTimeOffset to, int limit, int countCap, CancellationToken ct = default);

    /// <summary>
    /// Traffic per <paramref name="step"/>, buckets aligned to the Unix epoch.
    /// <paramref name="raw"/>: read <c>api_requests</c> (short windows);
    /// otherwise the hourly summaries. Buckets with no traffic are absent.
    /// </summary>
    Task<IReadOnlyList<ApiSeriesRow>> SeriesAsync(
        DateTimeOffset from, DateTimeOffset to, TimeSpan step, bool raw, string? source, CancellationToken ct = default);

    /// <summary>The busiest routes in the window from the hourly summaries, busiest first.</summary>
    Task<IReadOnlyList<ApiRouteRow>> RoutesAsync(
        DateTimeOffset from, DateTimeOffset to, string? source, int take, CancellationToken ct = default);

    // ── Errors (Phase 2) ─────────────────────────────────────────────────

    /// <summary>
    /// One transaction: the occurrences into <c>error_events</c>, each delta
    /// added to its <c>error_groups</c> row — reopening a resolved problem when
    /// an occurrence is later than the resolution. Pass the deltas in
    /// fingerprint order.
    /// </summary>
    Task WriteErrorsAsync(
        IReadOnlyList<ErrorEventWrite> events, IReadOnlyList<ErrorGroupDelta> groups, CancellationToken ct = default);

    Task<(IReadOnlyList<ErrorGroupEntity> Rows, string? NextCursor, int Total)> ListErrorGroupsAsync(
        ErrorGroupQuery query, int limit, int countCap, CancellationToken ct = default);

    /// <summary>The problem, or null. Under a scope it is locked for the status change.</summary>
    Task<ErrorGroupEntity?> GetErrorGroupAsync(
        string fingerprint, Persistence.ITransactionScope? scope = null, CancellationToken ct = default);

    /// <summary>Its occurrences, newest first, keyset on (occurredAt, id).</summary>
    Task<(IReadOnlyList<ErrorEventEntity> Rows, string? NextCursor)> ListErrorEventsAsync(
        string fingerprint, string? cursor, int limit, CancellationToken ct = default);

    Task<int> UsersAffectedAsync(string fingerprint, CancellationToken ct = default);

    /// <summary>Set the status; resolving stamps when and by whom, anything else clears them.</summary>
    Task SetErrorStatusAsync(
        string fingerprint, string status, DateTimeOffset at, string byUserId,
        Persistence.ITransactionScope scope, CancellationToken ct = default);
}
