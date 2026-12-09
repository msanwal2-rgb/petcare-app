using FluentValidation;
using Leash.Api.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Leash.Api.Filters;

/// <summary>
/// Validates every action argument that has a registered
/// <see cref="IValidator{T}"/>, before the action body runs.
///
/// This is the C# half of the reference project's
/// <c>parseBody(request, schema)</c>. Two properties of that helper are
/// reproduced exactly, because the frontend depends on both:
///
///  - the envelope is
///    <c>{ error: "Validation failed", issues: [{ path, message, code, params? }] }</c>,
///    and <c>path</c> is the JSON field path the form maps back to an input
///    (<c>items[0].quantity</c>, not <c>Items[0].Quantity</c>). <c>code</c>
///    and <c>params</c> (VALIDATION_PLAN.md V1) let a client — the mobile
///    app above all — react or translate without matching English text; see
///    <see cref="ValidationIssues"/>;
///  - validation happens before anything else, so an action can assume its
///    arguments are well-formed and does not re-check.
///
/// Registered globally rather than per action. The alternative — an attribute
/// each controller remembers to add — fails silently the first time somebody
/// forgets, and a missing validation is not the kind of bug that announces
/// itself. Actions whose arguments have no validator are unaffected.
/// </summary>
public sealed class ValidationActionFilter(IServiceProvider services) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(
        ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.ModelState.IsValid)
        {
            // A value of the wrong type on a JSON path — 12.5 where a whole
            // number goes, text where a number goes. The body is JSON; one
            // field is wrong, so the answer names it like any other validation
            // failure (VALIDATION_PLAN.md F7).
            var bodyType = context.ActionDescriptor.Parameters
                .FirstOrDefault(p => p.BindingInfo?.BindingSource == BindingSource.Body)
                ?.ParameterType;

            var typeIssues = context.ModelState
                .Where(entry => entry.Key.StartsWith("$.", StringComparison.Ordinal))
                .SelectMany(entry => entry.Value!.Errors
                    .Select(error => ValidationIssues.FromBinding(entry.Key, error, bodyType)))
                .OfType<ApiResults.Issue>()
                .ToList();

            if (typeIssues.Count > 0)
            {
                context.Result = ApiResults.ValidationFailed(typeIssues);
                return;
            }

            // Model binding failed outright — malformed JSON, or a body that is
            // not an object at all. Same status as a validation failure,
            // different message, because "Validation failed" with no issues
            // reads like a bug in the form rather than a bad request.
            if (context.ModelState.Any(entry =>
                    entry.Key.StartsWith('$') && entry.Value!.Errors.Count > 0) ||
                context.ModelState.Values.Any(v => v.Errors.Any(e => e.Exception is not null)))
            {
                context.Result = ApiResults.BadRequest("Invalid JSON body");
                return;
            }
        }

        var issues = new List<ApiResults.Issue>();

        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null) continue;

            // Resolved by closed generic type, so only bodies with a validator
            // registered in Leash.Core are checked.
            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (services.GetService(validatorType) is not IValidator validator) continue;

            var contextType = typeof(ValidationContext<>).MakeGenericType(argument.GetType());
            var validationContext = (IValidationContext)Activator.CreateInstance(
                contextType, argument)!;

            var result = await validator.ValidateAsync(
                validationContext, context.HttpContext.RequestAborted);

            if (!result.IsValid)
                issues.AddRange(result.Errors.Select(ValidationIssues.From));
        }

        if (issues.Count > 0)
        {
            context.Result = ApiResults.ValidationFailed(issues);
            return;
        }

        // Check without saving (VALIDATION_PLAN.md V4): the shape passed, and
        // that is all this write checks without running. An action that also
        // checks its database rules runs, and saves nothing itself.
        if (ValidateOnly.IsRequested(context.HttpContext.Request)
            && !context.ActionDescriptor.EndpointMetadata.OfType<RunsRulesWhenValidatingAttribute>().Any())
        {
            context.Result = new NoContentResult();
            return;
        }

        await next();
    }
}
