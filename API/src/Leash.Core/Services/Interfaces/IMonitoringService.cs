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

    // ── Errors (Phase 2) ─────────────────────────────────────────────────

    Task<(ErrorGroupPage? Page, AdminRefusal? Refusal)> ListErrorGroupsAsync(
        string callerId, ErrorGroupQuery query, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>A problem with a page of its occurrences. NotFound for an unknown fingerprint.</summary>
    Task<(ErrorGroupDetailDto? Detail, AdminRefusal? Refusal)> GetErrorGroupAsync(
        string callerId, string fingerprint, ErrorEventQuery query, CancellationToken ct = default);

    /// <summary>
    /// Resolve, ignore or reopen a problem — audited in the same transaction
    /// (<c>error.resolve</c>, <c>error.ignore</c>, <c>error.reopen</c>). Setting
    /// the status it already has changes and audits nothing.
    /// </summary>
    Task<(ErrorGroupDto? Group, AdminRefusal? Refusal)> SetErrorStatusAsync(
        StaffActor actor, string fingerprint, string status, CancellationToken ct = default);

    // ── Activity (Phase 3) ───────────────────────────────────────────────

    /// <summary>
    /// The activity log, newest first. The same gate as the rest of the area —
    /// the admin user page's Activity section reads this too, so a support
    /// member who can open that page still cannot read the timeline.
    /// </summary>
    Task<(ActivityPage? Page, AdminRefusal? Refusal)> ListActivityAsync(
        string callerId, ActivityQuery query, DateTimeOffset now, CancellationToken ct = default);

    // ── The business section (Phase 4) ───────────────────────────────────

    /// <summary>
    /// Bookings and money for the Overview: the tiles against the span before,
    /// and the top-10 leaderboards. Booked by <c>createdAt</c>; earned is
    /// completed work at its recorded price; spent is payments through Leash
    /// net of refunds plus completed care settled offline.
    /// </summary>
    Task<(BusinessOverviewDto? Overview, AdminRefusal? Refusal)> BusinessAsync(
        string callerId, BusinessQuery query, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>The catalogue of actions, categories and roles, for the filters.</summary>
    Task<(ActivityCatalogueDto? Catalogue, AdminRefusal? Refusal)> ActivityCatalogueAsync(
        string callerId, CancellationToken ct = default);
}

/// <summary>
/// The error log's write side (Phase 2), the same shape as
/// <see cref="IApiRequestLog"/>: a bounded queue that drops and counts rather
/// than waits, drained by a background writer. Everything is scrubbed and
/// fingerprinted at flush, off the request path.
/// </summary>
public interface IErrorLog
{
    bool TryEnqueue(ErrorRecord error);
    Task<int> FlushAsync(CancellationToken ct = default);
    ValueTask<bool> WaitForWorkAsync(CancellationToken ct = default);
    long Dropped { get; }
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
