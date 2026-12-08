using System.Globalization;
using FluentValidation;
using FluentValidation.Resources;

namespace Leash.Core.Validation;

/// <summary>
/// The message a built-in rule gives when its validator wrote none
/// (VALIDATION_PLAN.md V1).
///
/// FluentValidation's own defaults name the C# property — "The length of
/// 'Name' must be 80 characters or fewer. You entered 81 characters." — which
/// is a developer's sentence, and an app shows the message as it is. The
/// client puts the message next to the field the <c>path</c> names, so these
/// say what is wrong without saying which field. A rule that wants more
/// specific words still writes <c>.WithMessage(...)</c>.
///
/// Pinned to English: FluentValidation otherwise picks its language from the
/// server's culture, and the API must not answer in German because of where
/// it was deployed. Translation is the client's, from the <c>code</c>.
/// </summary>
public static class DefaultMessages
{
    private static readonly Dictionary<string, string> Messages = new()
    {
        ["NotEmptyValidator"] = "This can't be empty",
        ["NotNullValidator"] = "This is required",
        ["MaximumLengthValidator"] = "Use at most {MaxLength} characters",
        ["MinimumLengthValidator"] = "Use at least {MinLength} characters",
        ["LengthValidator"] = "Use {MinLength} to {MaxLength} characters",
        ["ExactLengthValidator"] = "Use exactly {MaxLength} characters",
        ["InclusiveBetweenValidator"] = "Must be between {From} and {To}",
        ["ExclusiveBetweenValidator"] = "Must be more than {From} and less than {To}",
        ["GreaterThanValidator"] = "Must be more than {ComparisonValue}",
        ["GreaterThanOrEqualValidator"] = "Must be at least {ComparisonValue}",
        ["LessThanValidator"] = "Must be less than {ComparisonValue}",
        ["LessThanOrEqualValidator"] = "Must be at most {ComparisonValue}",
        ["EmailValidator"] = "Enter a valid email address",
        ["RegularExpressionValidator"] = "This isn't in the expected format",
        ["EnumValidator"] = "This isn't one of the allowed values",
        ["StringEnumValidator"] = "This isn't one of the allowed values",
        ["PredicateValidator"] = "This value isn't valid",
        ["AsyncPredicateValidator"] = "This value isn't valid",
        ["EqualValidator"] = "This value isn't valid",
        ["NotEqualValidator"] = "This value isn't valid",
    };

    private static int _applied;

    /// <summary>Once per process; FluentValidation's language manager is global.</summary>
    public static void Apply()
    {
        if (Interlocked.Exchange(ref _applied, 1) == 1) return;

        ValidatorOptions.Global.LanguageManager = new EnglishMessages { Culture = CultureInfo.GetCultureInfo("en") };
    }

    private sealed class EnglishMessages : LanguageManager
    {
        public EnglishMessages()
        {
            foreach (var (key, message) in Messages)
                AddTranslation("en", key, message);
        }
    }
}
