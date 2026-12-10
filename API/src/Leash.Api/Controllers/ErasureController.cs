using Leash.Api.Auth;
using Leash.Api.Http;
using Leash.Core.Email;
using Leash.Core.Models.Dtos;
using Leash.Core.Services.Interfaces;
using Leash.Core.Validation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Leash.Api.Controllers;

/// <summary>
/// Deleting one's own account (GDPR_PLAN.md Phase 3): what is in the way, the
/// request itself, and the emailed link that cancels it inside the window.
/// The work is in <see cref="IErasureService"/> and <see cref="IErasureRunner"/>.
/// </summary>
[ApiController]
[Route("api/v1")]
public sealed class ErasureController(
    IErasureService erasure,
    IRateLimitService rateLimits,
    EmailDevMode devMode) : ControllerBase
{
    /// <summary>GET /me/erasure → what stands in the way, and how the person will confirm.</summary>
    [HttpGet("me/erasure")]
    [Authorize]
    public async Task<IActionResult> Overview(CancellationToken ct)
    {
        var overview = await erasure.OverviewAsync(User.RequireUserId(), ct);
        return overview is null ? ApiResults.NotFound("Account not found") : Ok(overview);
    }

    /// <summary>
    /// POST /me/erasure <c>{ password?, when }</c> → 202 with the job. The account
    /// is restricted and signed out at once; "now" is done before the answer,
    /// "in_7_days" emails a link to cancel.
    /// </summary>
    [HttpPost("me/erasure")]
    [Authorize]
    public async Task<IActionResult> RequestErasure(ErasureRequest request, CancellationToken ct)
    {
        var userId = User.RequireUserId();
        var verdict = await rateLimits.ConsumeAsync(RateLimits.Erasure, $"uid:{userId}", ct);
        if (!verdict.Allowed) return ApiResults.TooManyRequests(verdict.Message ?? "Too many requests", verdict.Limit);

        var (job, cancelLink, refusal) = await erasure.RequestAsync(userId, request, ct);
        if (refusal is not null) return Refused(refusal);

        // Every session already ended in the request's transaction; this one's
        // cookie goes too, so the browser is not left holding a dead session.
        await HttpContext.SignOutAsync(AuthSchemes.Cookie);
        return Accepted(new ErasureAcceptedDto(job!, devMode.Enabled ? cancelLink : null));
    }

    /// <summary>
    /// POST /auth/erasure/cancel <c>{ token }</c>. Anonymous, because the account
    /// cannot sign in while its deletion is scheduled: the emailed link is the
    /// way back. Afterwards the person signs in as before.
    /// </summary>
    [HttpPost("auth/erasure/cancel")]
    public async Task<IActionResult> Cancel(CancelErasureRequest request, CancellationToken ct)
    {
        var verdict = await rateLimits.ConsumeAsync(RateLimits.Erasure, ClientKeys.For(Request, rateLimits), ct);
        if (!verdict.Allowed) return ApiResults.TooManyRequests(verdict.Message ?? "Too many requests", verdict.Limit);

        return await erasure.CancelByTokenAsync(request.Token, ct) switch
        {
            CancelErasureOutcome.Cancelled => Ok(new OkResponse(true)),
            CancelErasureOutcome.TooLate => ApiResults.Conflict(
                ConflictCode.TooLate, "Your account is already being deleted, so it can't be cancelled any more."),
            _ => ApiResults.BadRequest("This link is invalid or has expired."),
        };
    }

    private static IActionResult Refused(ErasureRefusal refusal) => refusal.Kind switch
    {
        ErasureFailure.NotFound => ApiResults.NotFound(refusal.Message),
        ErasureFailure.WrongPassword or ErasureFailure.SignInAgain =>
            ApiResults.Forbidden(refusal.Message),
        ErasureFailure.Blocked => ApiResults.Conflict(ConflictCode.Blocked, refusal.Message, new { blockers = refusal.Blockers }),
        _ => ApiResults.Conflict(
            refusal.Kind == ErasureFailure.LastAdmin ? ConflictCode.LastAdmin : ConflictCode.AlreadyRequested,
            refusal.Message),
    };
}
