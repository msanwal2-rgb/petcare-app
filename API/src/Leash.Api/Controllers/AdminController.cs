using Leash.Api.Auth;
using Leash.Api.Http;
using Leash.Core.Models.Dtos;
using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Leash.Api.Controllers;

/// <summary>
/// The admin console (REQUIREMENTS.md §10.2).
///
/// <c>[Authorize]</c> here only means "signed in". <b>The staff role is checked
/// by every service method</b> (D1), so this controller decides nothing — a
/// route added later that forgets a check cannot open anything, because there
/// is no check here to forget. A signed-in caller without the role gets 403
/// and a sentence saying which role (D2); route existence is not a secret.
///
/// Every write is throttled per member of staff, and passes the request's IP
/// to the audit row as context — header-derived and spoofable, so recorded and
/// never used to decide anything.
/// </summary>
[ApiController]
[Route("api/v1/admin")]
[Authorize]
public sealed class AdminController(
    IAdminUserService users,
    IAdminProfessionalService professionals,
    IAdminFinanceService finance,
    IAdminConsoleService console,
    IAuditLog audit,
    IAdoptionTransferService adoptions,
    IErasureService erasure,
    IPrivacyService privacy,
    IPrivacyRetention retention,
    IStaffAccessLog accessLog,
    IRateLimitService rateLimits) : ControllerBase
{
    // ── Overview — any staff ─────────────────────────────────────────────

    [HttpGet("stats")]
    public async Task<IActionResult> Stats(CancellationToken ct)
        => Respond(await console.GetStatsAsync(User.RequireUserId(), Ids.Now(), ct));

    // ── Users — support (staff roles and deletion: admin) ────────────────

    [HttpGet("users")]
    public async Task<IActionResult> SearchUsers([FromQuery] AdminUserQuery query, CancellationToken ct)
        => Respond(await users.SearchAsync(User.RequireUserId(), query, ct));

    [HttpGet("users/{id}")]
    public async Task<IActionResult> GetUser(string id, CancellationToken ct)
        => Respond(await users.GetAsync(User.RequireUserId(), id, ct));

    /// <summary>PATCH /admin/users/{id} <c>{ action, … }</c> → User. One action per request.</summary>
    [HttpPatch("users/{id}")]
    public async Task<IActionResult> ActOnUser(string id, [FromBody] AdminUserActionRequest action, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        return Respond(await users.ApplyAsync(Actor(), id, action, ct));
    }

    /// <summary>
    /// DELETE /admin/users/{id} <c>{ reason? }</c> → User. The account is erased
    /// through the same job as a person's own request (GDPR_PLAN.md Phase 3), with
    /// no window; the row survives, scrubbed. 409 with <c>blockers</c> when
    /// something is under way, unless a reason says why to go ahead.
    /// </summary>
    [HttpDelete("users/{id}")]
    public async Task<IActionResult> DeleteUser(
        string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AdminErasureRequest? request, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        return Respond(await users.DeleteAsync(Actor(), id, request?.Reason, ct));
    }

    /// <summary>GET /admin/users/{id}/erasure → the newest erasure job and its steps. Support.</summary>
    [HttpGet("users/{id}/erasure")]
    public async Task<IActionResult> GetErasure(string id, CancellationToken ct)
        => Respond(await erasure.GetForStaffAsync(User.RequireUserId(), id, ct));

    /// <summary>POST /admin/users/{id}/erasure/cancel → the job, cancelled. Only before it has started. Admin.</summary>
    [HttpPost("users/{id}/erasure/cancel")]
    public async Task<IActionResult> CancelErasure(string id, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        return Respond(await erasure.CancelAsStaffAsync(Actor(), id, ct));
    }

    // ── Professionals — support ──────────────────────────────────────────

    [HttpGet("professionals")]
    public async Task<IActionResult> SearchProfessionals([FromQuery] AdminProfessionalQuery query, CancellationToken ct)
        => Respond(await professionals.SearchAsync(User.RequireUserId(), query, ct));

    /// <summary>
    /// PATCH /admin/professionals/{id} <c>{ kind, status, note? }</c>. The id is a
    /// profile id and <c>kind</c> says which table — two things, not polymorphism.
    /// </summary>
    [HttpPatch("professionals/{id}")]
    public async Task<IActionResult> SetVerification(
        string id, [FromBody] AdminVerificationRequest request, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        var refusal = await professionals.SetVerificationAsync(Actor(), id, request, ct);
        return refusal is null ? Ok(new { ok = true }) : Refused(refusal);
    }

    // ── Adoptions — support ──────────────────────────────────────────────

    /// <summary>
    /// POST /admin/adoptions/{id}/reverse <c>{ reason }</c> → <c>{ pet }</c>. Puts a
    /// completed adoption back (R8), audited as <c>adoption.reverse</c>. Does not
    /// refund — that is a conversation between a shelter and a person.
    /// </summary>
    [HttpPost("adoptions/{id}/reverse")]
    public async Task<IActionResult> ReverseAdoption(
        string id, [FromBody] ReverseAdoptionRequest request, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        return Respond(await adoptions.ReverseAsync(Actor(), id, request.Reason.Trim(), ct));
    }

    // ── Finance — finance ────────────────────────────────────────────────

    [HttpGet("payments")]
    public async Task<IActionResult> SearchPayments([FromQuery] AdminPaymentQuery query, CancellationToken ct)
        => Respond(await finance.SearchPaymentsAsync(User.RequireUserId(), query, ct));

    /// <summary>POST /admin/payments/{id}/refund → <c>{ refundId, amountCents, pending }</c>.</summary>
    [HttpPost("payments/{id}/refund")]
    public async Task<IActionResult> Refund(string id, [FromBody] AdminRefundRequest request, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        return Respond(await finance.RefundAsync(Actor(), id, request, ct));
    }

    [HttpGet("subscriptions")]
    public async Task<IActionResult> SearchSubscriptions([FromQuery] AdminSubscriptionQuery query, CancellationToken ct)
        => Respond(await finance.SearchSubscriptionsAsync(User.RequireUserId(), query, ct));

    /// <summary>PATCH /admin/subscriptions/{id} <c>{ action: cancel | resume | extend_grace, … }</c>.</summary>
    [HttpPatch("subscriptions/{id}")]
    public async Task<IActionResult> ActOnSubscription(
        string id, [FromBody] AdminSubscriptionActionRequest request, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        var refusal = await finance.ApplySubscriptionActionAsync(Actor(), id, request, ct);
        return refusal is null ? Ok(new { ok = true }) : Refused(refusal);
    }

    // ── Privacy requests — privacy (GDPR_PLAN.md Phase 4) ────────────────

    /// <summary>GET /admin/privacy-requests → the register, open requests first, the most overdue at the top.</summary>
    [HttpGet("privacy-requests")]
    public async Task<IActionResult> SearchPrivacyRequests([FromQuery] AdminPrivacyQuery query, CancellationToken ct)
        => Respond(await privacy.SearchAsync(User.RequireUserId(), query, ct));

    /// <summary>GET /admin/privacy-requests/{id} → one request. Every view is audited.</summary>
    [HttpGet("privacy-requests/{id}")]
    public async Task<IActionResult> GetPrivacyRequest(string id, CancellationToken ct)
        => Respond(await privacy.GetAsync(Actor(), id, ct));

    /// <summary>POST /admin/privacy-requests → a request that came by email, phone, post or in person. 201.</summary>
    [HttpPost("privacy-requests")]
    public async Task<IActionResult> RecordPrivacyRequest(AdminCreatePrivacyRequest request, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        var (created, refusal) = await privacy.RecordAsync(Actor(), request, ct);
        return refusal is null ? StatusCode(StatusCodes.Status201Created, created) : Refused(refusal);
    }

    /// <summary>PATCH /admin/privacy-requests/{id} <c>{ action, reason?, outcome?, purpose? }</c> → the request.</summary>
    [HttpPatch("privacy-requests/{id}")]
    public async Task<IActionResult> ActOnPrivacyRequest(string id, AdminPrivacyActionRequest action, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        return Respond(await privacy.ApplyAsync(Actor(), id, action, ct));
    }

    /// <summary>
    /// GET /admin/privacy-requests/{id}/export?format=json|html → the person's
    /// data, for staff to send to someone who asked by another channel.
    /// Identity must be verified first. Audited; never cached.
    /// </summary>
    [HttpGet("privacy-requests/{id}/export")]
    public async Task<IActionResult> ExportPrivacyRequest(string id, [FromQuery] string format = "json", CancellationToken ct = default)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        var (file, refusal) = await privacy.ExportAsync(Actor(), id, format, ct);
        return refusal is null ? Files.NoStore(this, file!) : Refused(refusal);
    }

    /// <summary>
    /// GET /admin/retention → the retention rules, the latest runs (counts
    /// only), the deleted-accounts register's size, and how many erased
    /// accounts a restored backup brought back (GDPR_PLAN.md Phase 5).
    /// </summary>
    [HttpGet("retention")]
    public async Task<IActionResult> Retention(CancellationToken ct)
        => Respond(await retention.OverviewAsync(User.RequireUserId(), ct));

    // ── Audit and settings — admin ───────────────────────────────────────

    [HttpGet("audit")]
    public async Task<IActionResult> Audit([FromQuery] AdminAuditQuery query, CancellationToken ct)
        => Respond(await audit.ListAsync(User.RequireUserId(), query, ct));

    /// <summary>
    /// GET /admin/access-log?subjectUserId=&amp;actorUserId=&amp;what= → who
    /// opened whose personal data in this console, newest first (GDPR_PLAN.md
    /// Phase 6). Admin. Reading it is not itself recorded: it shows staff
    /// activity, and the people in it only by id.
    /// </summary>
    [HttpGet("access-log")]
    public async Task<IActionResult> AccessLog([FromQuery] StaffAccessQuery query, CancellationToken ct)
        => Respond(await accessLog.ListAsync(User.RequireUserId(), query, ct));

    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings(CancellationToken ct)
        => Respond(await console.GetSettingsAsync(User.RequireUserId(), ct));

    [HttpPatch("settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] SettingsPatchRequest patch, CancellationToken ct)
    {
        if (await ThrottleAsync(ct) is { } limited) return limited;
        return Respond(await console.UpdateSettingsAsync(Actor(), patch, ct));
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private StaffActor Actor()
    {
        // Resolved through the trusted proxies (NetworkSetup) — recorded, never trusted.
        var ip = ClientIp.Of(HttpContext) ?? "";
        return new StaffActor(User.RequireUserId(), ip.Length > 100 ? ip[..100] : ip);
    }

    private IActionResult Respond<T>((T? Value, AdminRefusal? Refusal) result)
        => result.Refusal is null ? Ok(result.Value) : Refused(result.Refusal);

    private static IActionResult Refused(AdminRefusal refusal) => AdminResults.Refused(refusal);

    private async Task<IActionResult?> ThrottleAsync(CancellationToken ct)
    {
        var verdict = await rateLimits.ConsumeAsync(RateLimits.AdminWrite, $"uid:{User.RequireUserId()}", ct);
        return verdict.Allowed
            ? null
            : ApiResults.TooManyRequests(verdict.Message ?? "Too many requests", verdict.Limit);
    }
}
