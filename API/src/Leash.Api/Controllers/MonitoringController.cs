using Leash.Api.Auth;
using Leash.Api.Http;
using Leash.Core.Models.Dtos;
using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Leash.Api.Controllers;

/// <summary>
/// The admin monitoring area (STATUS §3-MON). <b>Admin only</b> (owner,
/// 2026-11-28) — checked by <see cref="IMonitoringService"/> on every call,
/// like the rest of the console (D1); <c>[Authorize]</c> here only means
/// "signed in". Read-only: nothing here edits or deletes a log row.
/// </summary>
[ApiController]
[Route("api/v1/admin/monitoring")]
[Authorize]
public sealed class MonitoringController(IMonitoringService monitoring, IRateLimitService rateLimits) : ControllerBase
{
    /// <summary>GET /admin/monitoring/requests → ApiRequestPage — the request log, newest first.</summary>
    [HttpGet("requests")]
    public async Task<IActionResult> Requests([FromQuery] ApiRequestQuery query, CancellationToken ct)
        => Respond(await monitoring.ListRequestsAsync(User.RequireUserId(), query, Ids.Now(), ct));

    /// <summary>GET /admin/monitoring/api-series → ApiSeriesDto — the success and failure charts.</summary>
    [HttpGet("api-series")]
    public async Task<IActionResult> Series([FromQuery] ApiStatsQuery query, CancellationToken ct)
        => Respond(await monitoring.ApiSeriesAsync(User.RequireUserId(), query, Ids.Now(), ct));

    /// <summary>GET /admin/monitoring/api-routes → ApiRoutesDto — the busiest routes, with their failures and latency.</summary>
    [HttpGet("api-routes")]
    public async Task<IActionResult> Routes([FromQuery] ApiStatsQuery query, CancellationToken ct)
        => Respond(await monitoring.ApiRoutesAsync(User.RequireUserId(), query, Ids.Now(), ct));

    // ── Errors (Phase 2) ─────────────────────────────────────────────────

    /// <summary>GET /admin/monitoring/errors → ErrorGroupPage — the problems, last seen first.</summary>
    [HttpGet("errors")]
    public async Task<IActionResult> Errors([FromQuery] ErrorGroupQuery query, CancellationToken ct)
        => Respond(await monitoring.ListErrorGroupsAsync(User.RequireUserId(), query, Ids.Now(), ct));

    /// <summary>GET /admin/monitoring/errors/{fingerprint} → ErrorGroupDetailDto — a problem and its occurrences.</summary>
    [HttpGet("errors/{fingerprint}")]
    public async Task<IActionResult> Error(string fingerprint, [FromQuery] ErrorEventQuery query, CancellationToken ct)
        => Respond(await monitoring.GetErrorGroupAsync(User.RequireUserId(), fingerprint, query, ct));

    /// <summary>PATCH /admin/monitoring/errors/{fingerprint} <c>{ status }</c> → ErrorGroupDto. Audited.</summary>
    [HttpPatch("errors/{fingerprint}")]
    public async Task<IActionResult> SetErrorStatus(
        string fingerprint, [FromBody] ErrorStatusRequest request, CancellationToken ct)
    {
        var verdict = await rateLimits.ConsumeAsync(RateLimits.AdminWrite, $"uid:{User.RequireUserId()}", ct);
        if (!verdict.Allowed)
            return ApiResults.TooManyRequests(verdict.Message ?? "Too many requests", verdict.Limit);

        var ip = ClientIp.Of(HttpContext) ?? "";
        var actor = new StaffActor(User.RequireUserId(), ip.Length > 100 ? ip[..100] : ip);
        return Respond(await monitoring.SetErrorStatusAsync(actor, fingerprint, request.Status!, ct));
    }

    // ── The business section (Phase 4) ───────────────────────────────────

    /// <summary>GET /admin/monitoring/business → BusinessOverviewDto — the booking and money tiles and leaderboards.</summary>
    [HttpGet("business")]
    public async Task<IActionResult> Business([FromQuery] BusinessQuery query, CancellationToken ct)
        => Respond(await monitoring.BusinessAsync(User.RequireUserId(), query, Ids.Now(), ct));

    // ── Activity (Phase 3) ───────────────────────────────────────────────

    /// <summary>GET /admin/monitoring/activity → ActivityPage — business actions, newest first.</summary>
    [HttpGet("activity")]
    public async Task<IActionResult> Activity([FromQuery] ActivityQuery query, CancellationToken ct)
        => Respond(await monitoring.ListActivityAsync(User.RequireUserId(), query, Ids.Now(), ct));

    /// <summary>GET /admin/monitoring/activity/actions → ActivityCatalogueDto — for the filters.</summary>
    [HttpGet("activity/actions")]
    public async Task<IActionResult> ActivityActions(CancellationToken ct)
        => Respond(await monitoring.ActivityCatalogueAsync(User.RequireUserId(), ct));

    private IActionResult Respond<T>((T? Value, AdminRefusal? Refusal) result) => result.Refusal switch
    {
        null => Ok(result.Value),
        { Kind: AdminFailure.NotFound } refusal => ApiResults.NotFound(refusal.Message),
        var refusal => ApiResults.Forbidden(refusal.Message),   // not an admin (D2)
    };
}
