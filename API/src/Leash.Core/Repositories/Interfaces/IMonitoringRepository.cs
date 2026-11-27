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
}
