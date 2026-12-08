using Leash.Core.Services.Interfaces;
using Leash.Core.Validation;
using Microsoft.AspNetCore.Mvc;

namespace Leash.Api.Http;

/// <summary>An admin service's refusal as the one error envelope: 403 for a missing role (D2, never 404), 404, 409, 502.</summary>
public static class AdminResults
{
    public static ObjectResult Refused(AdminRefusal refusal) => refusal.Kind switch
    {
        AdminFailure.NotStaff or AdminFailure.SelfEdit => ApiResults.Forbidden(refusal.Message),
        AdminFailure.NotFound => ApiResults.NotFound(refusal.Message),
        AdminFailure.LastAdmin or AdminFailure.Conflict => refusal.Blockers is not null
            ? ApiResults.Conflict(ConflictCode.Blocked, refusal.Message, new { blockers = refusal.Blockers })
            : ApiResults.Conflict(
                refusal.Kind == AdminFailure.LastAdmin ? ConflictCode.LastAdmin : ConflictCode.InvalidState,
                refusal.Message),
        AdminFailure.ProviderFailed => ApiResults.BadGateway(refusal.Message),
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal.Kind, null),
    };
}
