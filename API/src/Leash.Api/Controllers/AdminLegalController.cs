using Leash.Api.Auth;
using Leash.Api.Http;
using Leash.Core.Models.Dtos;
using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Leash.Api.Controllers;

/// <summary>
/// Legal documents in the admin console (GDPR_PLAN.md Phase 2). As in
/// <see cref="AdminController"/>, <c>[Authorize]</c> only means signed in:
/// the service checks the role on every call — <c>privacy</c> to read,
/// <c>admin</c> to draft and publish. Every change is audited. A published
/// version cannot be changed by anyone; the database refuses it too.
/// </summary>
[ApiController]
[Route("api/v1/admin")]
[Authorize]
public sealed class AdminLegalController(ILegalService legal, IRateLimitService rateLimits) : ControllerBase
{
    /// <summary>GET /admin/legal → every version (drafts included, without text), who still owes the current ones, and the settings.</summary>
    [HttpGet("legal")]
    public async Task<IActionResult> Overview(CancellationToken ct)
        => Respond(await legal.AdminOverviewAsync(User.RequireUserId(), ct));

    /// <summary>GET /admin/legal/templates/{kind} → the repository's draft text (docs/legal/).</summary>
    [HttpGet("legal/templates/{kind}")]
    public async Task<IActionResult> Template(string kind, CancellationToken ct)
    {
        var (body, refusal) = await legal.AdminTemplateAsync(User.RequireUserId(), kind, ct);
        return refusal is null ? Ok(new { kind, body }) : AdminResults.Refused(refusal);
    }

    /// <summary>GET /admin/legal/outstanding?kind=terms&amp;offset=&amp;limit= → active accounts that have not accepted (acknowledged) the required version.</summary>
    [HttpGet("legal/outstanding")]
    public async Task<IActionResult> Outstanding(
        [FromQuery] string kind = "terms", [FromQuery] int offset = 0, [FromQuery] int limit = 50, CancellationToken ct = default)
        => Respond(await legal.OutstandingAsync(User.RequireUserId(), kind, offset, limit, ct));

    /// <summary>GET /admin/legal/{id} → one version with its text.</summary>
    [HttpGet("legal/{id}")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
        => Respond(await legal.AdminGetAsync(User.RequireUserId(), id, ct));

    /// <summary>POST /admin/legal <c>{ kind, title?, body?, language?, fromRepositoryDraft? }</c> → 201, the draft.</summary>
    [HttpPost("legal")]
    public async Task<IActionResult> Create(CreateLegalDraftRequest request, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        var (doc, refusal) = await legal.CreateDraftAsync(Actor(), request, ct);
        return refusal is null ? StatusCode(StatusCodes.Status201Created, doc) : AdminResults.Refused(refusal);
    }

    /// <summary>PATCH /admin/legal/{id} <c>{ title?, body?, changeSummary? }</c> → the draft. Drafts only (409 once published).</summary>
    [HttpPatch("legal/{id}")]
    public async Task<IActionResult> Update(string id, UpdateLegalDraftRequest request, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        return Respond(await legal.UpdateDraftAsync(Actor(), id, request, ct));
    }

    /// <summary>DELETE /admin/legal/{id} → 204. Drafts only.</summary>
    [HttpDelete("legal/{id}")]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        var (_, refusal) = await legal.DeleteDraftAsync(Actor(), id, ct);
        return refusal is null ? NoContent() : AdminResults.Refused(refusal);
    }

    /// <summary>
    /// POST /admin/legal/{id}/publish <c>{ legalReview, approvalReference?,
    /// materialChange, changeSummary?, effectiveAt? }</c> → the published
    /// version. <c>legalReview</c> is required — <c>pending</c> or
    /// <c>approved</c> with its reference — so nothing is published as
    /// approved by default.
    /// </summary>
    [HttpPost("legal/{id}/publish")]
    public async Task<IActionResult> Publish(string id, PublishLegalRequest request, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        return Respond(await legal.PublishAsync(Actor(), id, request, ct));
    }

    /// <summary>GET /admin/users/{id}/legal → the person's acceptances, acknowledgements and consents.</summary>
    [HttpGet("users/{id}/legal")]
    public async Task<IActionResult> UserRecords(string id, CancellationToken ct)
        => Respond(await legal.UserRecordsAsync(Actor(), id, ct));

    private StaffActor Actor()
    {
        var ip = ClientIp.Of(HttpContext) ?? "";
        return new StaffActor(User.RequireUserId(), ip.Length > 100 ? ip[..100] : ip);
    }

    private IActionResult Respond<T>((T? Value, AdminRefusal? Refusal) result)
        => result.Refusal is null ? Ok(result.Value) : AdminResults.Refused(result.Refusal);

    private async Task<IActionResult?> ThrottleAsync(CancellationToken ct)
    {
        var verdict = await rateLimits.ConsumeAsync(RateLimits.AdminWrite, $"uid:{User.RequireUserId()}", ct);
        return verdict.Allowed ? null : ApiResults.TooManyRequests(verdict.Message ?? "Too many requests", verdict.Limit);
    }
}
