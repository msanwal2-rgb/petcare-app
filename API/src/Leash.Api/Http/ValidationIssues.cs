using FluentValidation.Results;
using Leash.Core.Validation;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Leash.Api.Http;

/// <summary>
/// Turns what went wrong with a request into the issues of a 400
/// (VALIDATION_PLAN.md V1): the JSON path a form maps back to its field, the
/// person's message, a code from <see cref="IssueCodes"/>, and the numbers
/// behind the rule.
///
/// Two sources: a FluentValidation failure (<see cref="From"/>), and a JSON
/// value that could not even be bound because it has the wrong type
/// (<see cref="FromBinding"/>) — a decimal into a whole number, text into a
/// number. Before this, the second answered a bare "Invalid JSON body", and a
/// form could not say which field was wrong.
/// </summary>
public static class ValidationIssues
{
    public static ApiResults.Issue From(ValidationFailure failure)
    {
        IReadOnlyDictionary<string, object> placeholders = failure.FormattedMessagePlaceholderValues
                           ?? new Dictionary<string, object>();

        var (code, parameters) = Classify(failure.ErrorCode, placeholders);

        // A Must(...) rule has no placeholders for its numbers; it carries
        // them as custom state instead (.WithState(_ => new { max = 20 })).
        if (failure.CustomState is { } state)
        {
            parameters ??= new Dictionary<string, object?>();
            foreach (var property in state.GetType().GetProperties())
                parameters[Camel(property.Name)] = property.GetValue(state);
        }

        return new ApiResults.Issue(Path(failure.PropertyName), failure.ErrorMessage, code, parameters);
    }

    /// <summary>
    /// A binding error on a JSON path (<c>$.pet.weightLbs</c>) whose value had
    /// the wrong type, as an issue on that field; null for anything else —
    /// a body that is not JSON at all stays "Invalid JSON body".
    ///
    /// The message says what the field wanted, read from
    /// <paramref name="bodyType"/> along the path: System.Text.Json names the
    /// record it was building, not the field, when the record binds through
    /// its constructor (every request type here does).
    /// </summary>
    public static ApiResults.Issue? FromBinding(string key, ModelError error, Type? bodyType)
    {
        if (!key.StartsWith("$.", StringComparison.Ordinal)) return null;

        var text = error.Exception?.Message ?? error.ErrorMessage;
        if (!text.Contains("could not be converted", StringComparison.Ordinal)) return null;

        var path = key[2..];
        return new ApiResults.Issue(path, TypeMessage(FieldType(bodyType, path)), IssueCodes.InvalidType);
    }

    /// <summary>The CLR type at a JSON path (<c>vetContact.name</c>, <c>items[0].quantity</c>), or null.</summary>
    private static Type? FieldType(Type? type, string path)
    {
        foreach (var segment in path.Split('.'))
        {
            if (type is null) return null;

            var bracket = segment.IndexOf('[');
            var name = bracket < 0 ? segment : segment[..bracket];

            type = type.GetProperty(name,
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.IgnoreCase)
                ?.PropertyType;

            // items[0] is one element of the list, not the list.
            for (var i = bracket; type is not null && i >= 0; i = segment.IndexOf('[', i + 1))
                type = ElementType(type);
        }

        return type;
    }

    private static Type? ElementType(Type type)
        => type.IsArray
            ? type.GetElementType()
            : type.GetInterfaces().Append(type)
                .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                ?.GetGenericArguments()[0];

    private static (string Code, Dictionary<string, object?>? Params) Classify(
        string errorCode, IReadOnlyDictionary<string, object> p)
    {
        // A rule that named its own code with WithErrorCode.
        if (IssueCodes.All.Contains(errorCode)) return (errorCode, null);

        static Dictionary<string, object?> One(string name, object? value) => new() { [name] = value };

        // A comparison against another field ("end after start") has no fixed
        // number to publish; the message says which field.
        var againstField = p.TryGetValue("ComparisonProperty", out var other)
                           && other is string s && s.Length > 0;
        p.TryGetValue("ComparisonValue", out var bound);

        return errorCode switch
        {
            "NotEmptyValidator" or "NotNullValidator" => (IssueCodes.Required, null),

            "MaximumLengthValidator" => (IssueCodes.TooLong, One("max", p.GetValueOrDefault("MaxLength"))),
            "MinimumLengthValidator" => (IssueCodes.TooShort, One("min", p.GetValueOrDefault("MinLength"))),
            "LengthValidator" or "ExactLengthValidator" => Length(p),

            "InclusiveBetweenValidator" => (IssueCodes.OutOfRange,
                new() { ["min"] = p.GetValueOrDefault("From"), ["max"] = p.GetValueOrDefault("To") }),
            "ExclusiveBetweenValidator" => (IssueCodes.OutOfRange,
                new() { ["exclusiveMin"] = p.GetValueOrDefault("From"), ["exclusiveMax"] = p.GetValueOrDefault("To") }),

            "GreaterThanOrEqualValidator" => (IssueCodes.OutOfRange, againstField ? null : One("min", bound)),
            "GreaterThanValidator" => (IssueCodes.OutOfRange, againstField ? null : One("exclusiveMin", bound)),
            "LessThanOrEqualValidator" => (IssueCodes.OutOfRange, againstField ? null : One("max", bound)),
            "LessThanValidator" => (IssueCodes.OutOfRange, againstField ? null : One("exclusiveMax", bound)),

            "EmailValidator" or "AspNetCoreCompatibleEmailValidator" or "RegularExpressionValidator"
                => (IssueCodes.InvalidFormat, null),

            "EnumValidator" or "StringEnumValidator" => (IssueCodes.InvalidChoice, null),

            _ => (IssueCodes.Invalid, null),
        };
    }

    /// <summary>Length(min, max): too long or too short, whichever it was; -1 is "no bound".</summary>
    private static (string, Dictionary<string, object?>?) Length(IReadOnlyDictionary<string, object> p)
    {
        var min = p.GetValueOrDefault("MinLength") as int? ?? -1;
        var max = p.GetValueOrDefault("MaxLength") as int? ?? -1;
        var total = p.GetValueOrDefault("TotalLength") as int? ?? 0;

        var parameters = new Dictionary<string, object?>();
        if (min >= 0) parameters["min"] = min;
        if (max >= 0) parameters["max"] = max;

        return (max >= 0 && total > max ? IssueCodes.TooLong : IssueCodes.TooShort, parameters);
    }

    private static string TypeMessage(Type? type)
    {
        // int? wants what int wants.
        type = type is null ? null : Nullable.GetUnderlyingType(type) ?? type;

        if (type == typeof(short) || type == typeof(int) || type == typeof(long)) return "Enter a whole number";
        if (type == typeof(float) || type == typeof(double) || type == typeof(decimal)) return "Enter a number";
        if (type == typeof(bool)) return "Expected true or false";
        if (type == typeof(DateOnly)) return "Enter a date like 2024-01-31";
        if (type == typeof(DateTime) || type == typeof(DateTimeOffset)) return "Enter a date and time";
        if (type == typeof(string)) return "Expected text";
        if (type is not null && ElementType(type) is not null) return "Expected a list";
        return "This value has the wrong type";
    }

    /// <summary>
    /// FluentValidation reports C# property paths (<c>Items[0].Quantity</c>);
    /// the client speaks the JSON contract (<c>items[0].quantity</c>).
    /// </summary>
    private static string Path(string path)
    {
        if (string.IsNullOrEmpty(path)) return path;

        var segments = path.Split('.', StringSplitOptions.RemoveEmptyEntries);

        return string.Join('.', segments.Select(segment =>
        {
            // An indexer stays attached to the property it indexes, so
            // "Roles[0]" becomes "roles[0]" rather than "roles.0".
            var bracket = segment.IndexOf('[');
            if (bracket <= 0)
                return char.IsLetter(segment[0]) ? Camel(segment) : segment;

            return Camel(segment[..bracket]) + segment[bracket..];
        }));
    }

    private static string Camel(string s)
        => string.IsNullOrEmpty(s) ? s : char.ToLowerInvariant(s[0]) + s[1..];
}
