using Leash.Api.Auth;
using Leash.Api.Http;
using Leash.Core.Models.Dtos;
using Leash.Core.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Leash.Api.Controllers;

/// <summary>
/// Notices, acceptances and consents (GDPR_PLAN.md Phase 2): the published
/// documents for anyone, and a person's own records. The staff side is
/// <see cref="AdminLegalController"/>; the work is in <see cref="ILegalService"/>.
/// </summary>
[ApiController]
[Route("api/v1")]
public sealed class LegalController(ILegalService legal) : ControllerBase
{
    // ── Anyone ───────────────────────────────────────────────────────────

    /// <summary>GET /legal/current → the versions in effect (without their text), and the age to confirm.</summary>
    [HttpGet("legal/current")]
    public async Task<IActionResult> Current(CancellationToken ct)
        => Ok(await legal.CurrentAsync(ct));

    /// <summary>GET /legal/{kind}?version= → a published version with its text: the current one, or the one asked for. Never a draft.</summary>
    [HttpGet("legal/{kind}")]
    public async Task<IActionResult> Document(string kind, [FromQuery] int? version, CancellationToken ct)
        => await legal.GetPublishedAsync(kind, version, ct) is { } doc
            ? Ok(doc)
            : ApiResults.NotFound("No published version of that document");

    /// <summary>GET /legal/{kind}/versions → every published version, newest first.</summary>
    [HttpGet("legal/{kind}/versions")]
    public async Task<IActionResult> Versions(string kind, CancellationToken ct)
        => Ok(await legal.VersionsAsync(kind, ct));

    // ── The person ───────────────────────────────────────────────────────

    /// <summary>GET /me/legal → what is still to accept or acknowledge, and the history.</summary>
    [HttpGet("me/legal")]
    [Authorize]
    public async Task<IActionResult> Status(CancellationToken ct)
        => Ok(await legal.StatusAsync(User.RequireUserId(), ct));

    /// <summary>
    /// POST /me/legal <c>{ termsId?, noticeId?, ageConfirmed? }</c> → the new
    /// status. The update prompt: accepts the current terms, acknowledges the
    /// current notice. 409 <c>documents_changed</c> if either moved on since
    /// the prompt was shown.
    /// </summary>
    [HttpPost("me/legal")]
    [Authorize]
    public async Task<IActionResult> Respond(RespondLegalRequest request, CancellationToken ct)
    {
        var (status, refusal) = await legal.RespondAsync(User.RequireUserId(), request, ct);
        return refusal is not null ? LegalResults.Refused(refusal) : Ok(status);
    }

    /// <summary>GET /me/consents → every optional purpose, whether it is offered and given, and the history.</summary>
    [HttpGet("me/consents")]
    [Authorize]
    public async Task<IActionResult> Consents(CancellationToken ct)
        => Ok(await legal.ConsentsAsync(User.RequireUserId(), ct));

    /// <summary>
    /// PUT /me/consents/{purpose} <c>{ granted }</c> → the consents. Granting
    /// needs the purpose to be offered; withdrawing always works.
    /// </summary>
    [HttpPut("me/consents/{purpose}")]
    [Authorize]
    public async Task<IActionResult> SetConsent(string purpose, SetConsentRequest request, CancellationToken ct)
    {
        var (consents, refusal) = await legal.SetConsentAsync(User.RequireUserId(), purpose, request.Granted, ct);
        return refusal is not null ? LegalResults.Refused(refusal) : Ok(consents);
    }
}
