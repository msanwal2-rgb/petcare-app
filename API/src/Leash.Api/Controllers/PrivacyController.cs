using Leash.Api.Auth;
using Leash.Api.Http;
using Leash.Core.Email;
using Leash.Core.Models.Dtos;
using Leash.Core.Services.Interfaces;
using Leash.Core.Validation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Leash.Api.Controllers;

/// <summary>
/// A person's privacy rights (GDPR_PLAN.md Phase 4): the "Your data" page, a
/// copy of their data, the requests staff answer, and changing their email.
/// The staff side is in <see cref="AdminController"/>; the work is in
/// <see cref="IPrivacyService"/>.
/// </summary>
[ApiController]
[Route("api/v1")]
public sealed class PrivacyController(
    IPrivacyService privacy,
    IRateLimitService rateLimits,
    EmailDevMode devMode) : ControllerBase
{
    /// <summary>GET /me/privacy → the address, any pending change, the account's privacy state, and the requests.</summary>
    [HttpGet("me/privacy")]
    [Authorize]
    public async Task<IActionResult> Overview(CancellationToken ct)
    {
        var overview = await privacy.OverviewAsync(User.RequireUserId(), ct);
        return overview is null ? ApiResults.NotFound("Account not found") : Ok(overview);
    }

    /// <summary>
    /// POST /me/privacy-requests <c>{ type, details?, password? }</c> → 201 with
    /// the request. Access and portability need the password (or a recent
    /// sign-in) and come back answered, ready to download.
    /// </summary>
    [HttpPost("me/privacy-requests")]
    [Authorize]
    public async Task<IActionResult> Create(CreatePrivacyRequest request, CancellationToken ct)
    {
        var userId = User.RequireUserId();
        if (await ThrottleAsync($"uid:{userId}", ct) is { } limited) return limited;

        var (created, refusal) = await privacy.RequestAsync(userId, request, ct);
        return refusal is not null ? Refused(refusal) : StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>POST /me/privacy-requests/{id}/withdraw → the request, withdrawn. Only while open.</summary>
    [HttpPost("me/privacy-requests/{id}/withdraw")]
    [Authorize]
    public async Task<IActionResult> Withdraw(string id, CancellationToken ct)
    {
        var (request, refusal) = await privacy.WithdrawAsync(User.RequireUserId(), id, ct);
        return refusal is not null ? Refused(refusal) : Ok(request);
    }

    /// <summary>
    /// GET /me/privacy-requests/{id}/download?format=json|html → the file,
    /// generated now. Never cached: it is everything held about the person.
    /// </summary>
    [HttpGet("me/privacy-requests/{id}/download")]
    [Authorize]
    public async Task<IActionResult> Download(string id, [FromQuery] string format = "json", CancellationToken ct = default)
    {
        var userId = User.RequireUserId();
        if (await ThrottleAsync($"uid:{userId}", ct) is { } limited) return limited;

        var (file, refusal) = await privacy.DownloadAsync(userId, id, format, ct);
        if (refusal is not null) return Refused(refusal);
        return Files.NoStore(this, file!);
    }

    /// <summary>
    /// POST /me/email <c>{ newEmail, password? }</c> → 202. The new address gets
    /// a link; the current one stays in force until it is used.
    /// </summary>
    [HttpPost("me/email")]
    [Authorize]
    public async Task<IActionResult> ChangeEmail(ChangeEmailRequest request, CancellationToken ct)
    {
        var userId = User.RequireUserId();
        if (await ThrottleAsync($"uid:{userId}", ct) is { } limited) return limited;

        var (started, refusal) = await privacy.ChangeEmailAsync(userId, request, ct);
        if (refusal is not null) return Refused(refusal);
        return Accepted(started! with { DevLink = devMode.Enabled ? started.DevLink : null });
    }

    /// <summary>DELETE /me/email/pending → the change is dropped; its link stops working.</summary>
    [HttpDelete("me/email/pending")]
    [Authorize]
    public async Task<IActionResult> CancelEmailChange(CancellationToken ct)
    {
        await privacy.CancelEmailChangeAsync(User.RequireUserId(), ct);
        return Ok(new OkResponse(true));
    }

    /// <summary>
    /// POST /auth/email/confirm <c>{ token }</c>. Anonymous: the link may be
    /// opened on another device. The token proves the inbox.
    /// </summary>
    [HttpPost("auth/email/confirm")]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailRequest request, CancellationToken ct)
    {
        if (await ThrottleAsync(ClientKeys.For(Request, rateLimits), ct) is { } limited) return limited;

        return await privacy.ConfirmEmailAsync(request.Token, ct) switch
        {
            ConfirmEmailOutcome.Changed => Ok(new OkResponse(true)),
            ConfirmEmailOutcome.Taken => ApiResults.Conflict(ConflictCode.EmailTaken, "Another account started using that email in the meantime."),
            _ => ApiResults.BadRequest("This link is invalid or has expired."),
        };
    }

    private async Task<IActionResult?> ThrottleAsync(string key, CancellationToken ct)
    {
        var verdict = await rateLimits.ConsumeAsync(RateLimits.Privacy, key, ct);
        return verdict.Allowed ? null : ApiResults.TooManyRequests(verdict.Message ?? "Too many requests", verdict.Limit);
    }

    private static IActionResult Refused(PrivacyRefusal refusal) => refusal.Kind switch
    {
        PrivacyFailure.NotFound => ApiResults.NotFound(refusal.Message),
        PrivacyFailure.Invalid => ApiResults.BadRequest(refusal.Message),
        PrivacyFailure.WrongPassword or PrivacyFailure.SignInAgain => ApiResults.Forbidden(refusal.Message),
        PrivacyFailure.Expired => ApiResults.Gone(refusal.Message),
        _ => ApiResults.Conflict(ConflictCode.InvalidState, refusal.Message),
    };
}

/// <summary>A generated file, sent as an attachment and kept out of every cache.</summary>
internal static class Files
{
    public static IActionResult NoStore(ControllerBase controller, ExportFile file)
    {
        controller.Response.Headers.CacheControl = "no-store";
        return controller.File(file.Content, file.ContentType, file.FileName);
    }
}
