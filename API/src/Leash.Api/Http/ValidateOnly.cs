namespace Leash.Api.Http;

/// <summary>
/// Check without saving (VALIDATION_PLAN.md V4).
///
/// A write sent with <c>X-Leash-Validate-Only: true</c> is answered as the
/// write would be, up to the point of saving, and saves nothing:
///
///  - <b>every write</b>: the body's shape. <c>204</c> if it would pass, else
///    the same <c>400</c> with the same issues. Answered by
///    <c>ValidationActionFilter</c> before the action runs, so nothing in the
///    action happens — no rate limit is spent, no row is touched. A
///    <c>204</c> here says nothing about the rules that need the database.
///  - <b>actions marked <see cref="RunsRulesWhenValidatingAttribute"/></b>:
///    the database rules too — lead time, the provider's hours, the service
///    offered. The action itself reads <see cref="IsRequested"/> and asks its
///    service for a check instead of a write; <c>204</c>, or the very 409 the
///    write would give.
///
/// For a multi-step form — guest booking, vet appointment, a phone's add-pet
/// wizard — that wants to check step one before step three exists. Reads
/// ignore the header.
/// </summary>
public static class ValidateOnly
{
    public const string Header = "X-Leash-Validate-Only";

    public static bool IsRequested(HttpRequest request)
        => !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)
           && !HttpMethods.IsOptions(request.Method)
           && request.Headers.TryGetValue(Header, out var value)
           && string.Equals(value.ToString(), "true", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// This write answers <see cref="ValidateOnly.Header"/> with its database rules
/// as well as its shape: the validation filter lets it run, and the action
/// must check <see cref="ValidateOnly.IsRequested"/> and save nothing.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RunsRulesWhenValidatingAttribute : Attribute;
