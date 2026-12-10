using System.Text.RegularExpressions;
using FluentValidation;

namespace Leash.Core.Validation;

/// <summary>
/// The one email rule (VALIDATION_PLAN.md V6). FluentValidation's
/// <c>EmailAddress()</c> only asks for an <c>@</c> with something either side,
/// so <c>sam@nowhere</c> passed; the web used to catch that itself, and since
/// phase 3 the server is the only judge. Something, <c>@</c>, a domain with a
/// dot, no spaces — judged on the trimmed value, because that is what is stored.
/// </summary>
public static partial class EmailRule
{
    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$")]
    private static partial Regex Shape();

    public static bool IsValid(string? email) => email is not null && Shape().IsMatch(email.Trim());

    /// <summary>A valid email address, as <c>invalid_format</c> / "Enter a valid email." when not.</summary>
    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(IsValid).WithErrorCode(IssueCodes.InvalidFormat).WithMessage("Enter a valid email.");
}
