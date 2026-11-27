using Leash.Core.Models.Dtos;

namespace Leash.Core.Services.Interfaces;

/// <summary>
/// The admin monitoring reads (STATUS §3-MON). <b>Admin only</b> (owner,
/// 2026-11-28): every method checks the caller's <c>admin</c> staff role
/// itself, like every other console service (D1).
/// </summary>
public interface IMonitoringService
{
    Task<(ApiRequestPage? Page, AdminRefusal? Refusal)> ListRequestsAsync(
        string callerId, ApiRequestQuery query, DateTimeOffset now, CancellationToken ct = default);

    Task<(ApiSeriesDto? Series, AdminRefusal? Refusal)> ApiSeriesAsync(
        string callerId, ApiStatsQuery query, DateTimeOffset now, CancellationToken ct = default);

    Task<(ApiRoutesDto? Routes, AdminRefusal? Refusal)> ApiRoutesAsync(
        string callerId, ApiStatsQuery query, DateTimeOffset now, CancellationToken ct = default);
}

/// <summary>
/// The request log's write side: a bounded in-memory queue the middleware puts
/// each call on, drained in batches by a background writer.
///
/// <b>It never slows a request.</b> <see cref="TryEnqueue"/> does not wait:
/// when the queue is full the record is dropped and counted
/// (<see cref="Dropped"/>, shown on the monitoring screen). Losing log rows
/// under a flood is the accepted trade; holding requests up to log them is not.
/// One queue per API process; the writer is safe on every instance.
/// </summary>
public interface IApiRequestLog
{
    bool TryEnqueue(ApiRequestRecord record);

    /// <summary>Write everything queued now, in batches. Returns how many rows were written.</summary>
    Task<int> FlushAsync(CancellationToken ct = default);

    /// <summary>Completes when there is something to write.</summary>
    ValueTask<bool> WaitForWorkAsync(CancellationToken ct = default);

    /// <summary>Records this process could not log since it started.</summary>
    long Dropped { get; }
}
