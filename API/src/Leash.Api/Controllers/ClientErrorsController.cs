using Leash.Api.Auth;
using Leash.Api.Http;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Leash.Api.Controllers;

/// <summary>
/// <c>POST /client-errors</c> — the web app reporting its own crash (STATUS
/// §3-MON, Phase 2; owner, 2026-11-28: browser errors included).
///
/// Public, because a crash can happen signed out; the user is attached when
/// there is a session. Rate-limited per client before anything is queued.
/// The page is a path on this site (validated), filed under its template so
/// one page is one problem, with its query redacted; the message, stack and
/// component stack are scrubbed of emails, tokens and passwords when the
/// error log writes them. Answers 202 — accepted, written shortly.
/// </summary>
[ApiController]
[Route("api/v1")]
public sealed class ClientErrorsController(IErrorLog errors, IRateLimitService rateLimits) : ControllerBase
{
    [HttpPost("client-errors")]
    public async Task<IActionResult> Report([FromBody] ClientErrorReport report, CancellationToken ct)
    {
        var verdict = await rateLimits.ConsumeAsync(RateLimits.ClientErrors, ClientKeys.For(Request, rateLimits), ct);
        if (!verdict.Allowed)
            return ApiResults.TooManyRequests(verdict.Message ?? "Too many requests", verdict.Limit);

        var page = report.Page!;
        var questionMark = page.IndexOf('?');
        var path = questionMark < 0 ? page : page[..questionMark];
        var query = questionMark < 0 ? "" : QueryRedaction.Redact(page[(questionMark + 1)..]);
        var agent = Request.Headers.UserAgent.FirstOrDefault() ?? "";
        var version = ClientSource.AppVersion(Request.Headers) is { Length: > 0 } fromHeader
            ? fromHeader
            : report.AppVersion ?? "";

        errors.TryEnqueue(new ErrorRecord(
            Ids.Now(), ErrorOrigins.Browser, "error",
            string.IsNullOrWhiteSpace(report.Name) ? "Error" : report.Name!,
            report.Message!, report.Stack ?? "", "",
            ErrorCapture.PageTemplate(path),
            path + (query.Length > 0 ? "?" + query : ""),
            null, User.UserId(), ClientIp.Of(HttpContext),
            agent.Length > 512 ? agent[..512] : agent,
            ClientSource.Detect(Request.Headers), version, HttpContext.TraceIdentifier,
            string.IsNullOrWhiteSpace(report.ComponentStack)
                ? null
                : new Dictionary<string, string> { ["componentStack"] = report.ComponentStack! }));

        return StatusCode(StatusCodes.Status202Accepted, new { received = true });
    }
}
