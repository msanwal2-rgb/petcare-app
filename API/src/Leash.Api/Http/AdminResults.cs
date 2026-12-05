using Leash.Core.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Leash.Api.Http;

/// <summary>An admin service's refusal as the one error envelope: 403 for a missing role (D2, never 404), 404, 409, 502.</summary>
public static class AdminResults
{
    public static ObjectResult Refused(AdminRefusal refusal) => refusal.Kind switch
    {
        AdminFailure.NotStaff or AdminFailure.SelfEdit => ApiResults.Forbidden(refusal.Message),
        AdminFailure.NotFound => ApiResults.NotFound(refusal.Message),
        AdminFailure.LastAdmin or AdminFailure.Conflict => ApiResults.Conflict(refusal.Message,
            refusal.Blockers is null ? null : new { code = "blocked", blockers = refusal.Blockers }),
        AdminFailure.ProviderFailed => ApiResults.BadGateway(refusal.Message),
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal.Kind, null),
    };
}
