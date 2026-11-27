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
public sealed class MonitoringController(IMonitoringService monitoring) : ControllerBase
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

    private IActionResult Respond<T>((T? Value, AdminRefusal? Refusal) result)
        => result.Refusal is null
            ? Ok(result.Value)
            : ApiResults.Forbidden(result.Refusal.Message);   // the only refusal a read has: not an admin (D2)
}
