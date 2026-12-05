using Leash.Api.Auth;
using Leash.Core.Services.Interfaces;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Leash.Api.Http;

/// <summary>
/// Holds an endpoint that <b>starts something new</b> — a booking, an
/// appointment, an order, a membership, an adoption application — until the
/// signed-in person has accepted the terms version now required (GDPR_PLAN.md
/// Phase 2). 409 <c>terms_required</c>; the web app shows the update prompt.
///
/// <para>Deliberately on those endpoints only. Reading, cancelling, messaging
/// about what already exists, and every privacy right (a copy of one's data,
/// deletion, consents) never wait on new terms: what was agreed under the old
/// terms carries on under them, and nobody can be made to accept terms to use
/// their GDPR rights. Anonymous callers pass through to the endpoint's own
/// authorization. With no terms published, nothing is held.</para>
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresCurrentTermsAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var userId = context.HttpContext.User.UserId();
        if (userId is not null)
        {
            var legal = context.HttpContext.RequestServices.GetRequiredService<ILegalService>();
            if (!await legal.HasAcceptedCurrentTermsAsync(userId, context.HttpContext.RequestAborted))
            {
                context.Result = LegalResults.TermsRequired();
                return;
            }
        }

        await next();
    }
}
