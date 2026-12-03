using System.Text.RegularExpressions;

namespace Leash.Core.Privacy;

/// <summary>A column as <c>information_schema.columns</c> reports it.</summary>
public sealed record DbColumn(string Table, string Column, string DataType, string UdtName)
{
    public string Name => $"{Table}.{Column}";
}

/// <summary>
/// The guarantees the map must keep (GDPR_PLAN.md Phase 0, step 8). Each check
/// is a pure function of the rules and what was found — the database's columns,
/// the triggers in the source — and returns the problems it found, empty when
/// all is well. Pure so that <c>PersonalDataCoverageTests</c> can prove each one
/// fails on a deliberately broken map, not only that it passes on this one.
/// </summary>
public static partial class PersonalDataChecks
{
    /// <summary>Columns in the database with no rule.</summary>
    public static IReadOnlyList<string> UnmappedColumns(IEnumerable<PersonalDataRule> rules, IEnumerable<DbColumn> columns)
    {
        var mapped = ColumnRules(rules).Select(r => r.Location.Name).ToHashSet(StringComparer.Ordinal);
        return [.. columns.Select(c => c.Name).Where(n => !mapped.Contains(n)).Order(StringComparer.Ordinal)];
    }

    /// <summary>Rules naming a column the database does not have.</summary>
    public static IReadOnlyList<string> StaleRules(IEnumerable<PersonalDataRule> rules, IEnumerable<DbColumn> columns)
    {
        var present = columns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        return [.. ColumnRules(rules).Select(r => r.Location.Name).Where(n => !present.Contains(n)).Order(StringComparer.Ordinal)];
    }

    /// <summary>Locations with more than one rule — two rules would be two answers.</summary>
    public static IReadOnlyList<string> DuplicateRules(IEnumerable<PersonalDataRule> rules) =>
        [.. rules.GroupBy(r => r.Location).Where(g => g.Count() > 1).Select(g => g.Key.ToString()).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Columns whose declared shape cannot be what the database stores — a
    /// <c>jsonb</c> declared a plain value, a <c>text</c> declared a number.
    /// This is what keeps <see cref="PersonalDataRule.FreeText"/> honest: a
    /// text column cannot dodge the flag by claiming to be a timestamp.
    /// </summary>
    public static IReadOnlyList<string> ShapeMismatches(IEnumerable<PersonalDataRule> rules, IEnumerable<DbColumn> columns)
    {
        var byName = columns.ToDictionary(c => c.Name, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var rule in ColumnRules(rules))
        {
            if (!byName.TryGetValue(rule.Location.Name, out var column)) continue;
            var allowed = ShapesFor(column);
            if (!allowed.Contains(rule.Shape))
                problems.Add($"{column.Name} is {column.DataType} ({column.UdtName}) but declared {rule.Shape}; expected one of {string.Join(", ", allowed)}");
        }
        return problems;
    }

    /// <summary>
    /// Columns whose name says prose (notes, message, body, comment, bio,
    /// story, reason, details, instructions…) that are not marked free text,
    /// unless the rule says why the values are structured.
    /// </summary>
    /// <remarks>
    /// Only shapes a text column may take are suspect: a number, a flag or a
    /// time cannot hold prose, and <see cref="ShapeMismatches"/> already holds
    /// those to the column's real type. A reference named <c>…Id</c>
    /// (<c>errorEventId</c>) is a key, whatever words precede it.
    /// </remarks>
    public static IReadOnlyList<string> UnflaggedFreeText(IEnumerable<PersonalDataRule> rules) =>
        [.. ColumnRules(rules)
            .Where(r => !r.FreeText && CanHoldText(r) && SoundsLikeProse(r.Location.Column)
                        && string.IsNullOrWhiteSpace(r.StructuredBecause))
            .Select(r => $"{r.Location.Name} sounds like free text but is declared {r.Shape}")];

    private static bool CanHoldText(PersonalDataRule r) => r.Shape switch
    {
        Shape.Number or Shape.Flag or Shape.Time => false,
        Shape.Id => !(r.Location.Column.EndsWith("Id", StringComparison.Ordinal) || r.Location.Column.EndsWith("Ids", StringComparison.Ordinal)),
        _ => true,
    };

    /// <summary>Free-text locations declared to hold nothing beyond what was asked, without saying why.</summary>
    public static IReadOnlyList<string> FreeTextWithoutReason(IEnumerable<PersonalDataRule> rules) =>
        [.. rules.Where(r => r.FreeText && r.MayContain == MayContain.Nothing && string.IsNullOrWhiteSpace(r.Note))
            .Select(r => $"{r.Location} is free text declared to hold nothing extra, with no note saying why")];

    /// <summary>Credentials (and any hash or token) that an export would hand out.</summary>
    public static IReadOnlyList<string> ExportableCredentials(IEnumerable<PersonalDataRule> rules) =>
        [.. rules.Where(r => (r.Class == DataClass.Credential || r.Shape == Shape.Secret) && r.Export != ExportRule.None)
            .Select(r => $"{r.Location} is a credential or secret but exported as {r.Export}")];

    /// <summary>
    /// Personal data with no erasure answer, or non-personal data that claims
    /// one — either means the classification and the rule disagree.
    /// </summary>
    public static IReadOnlyList<string> InconsistentRules(IEnumerable<PersonalDataRule> rules)
    {
        var problems = new List<string>();
        foreach (var r in rules)
        {
            if (r.Class != DataClass.NotPersonal && r.Class != DataClass.ConfidentialBusiness && r.Erasure == ErasureRule.NotApplicable && r.IsColumn())
                problems.Add($"{r.Location} is {r.Class} but its erasure rule is NotApplicable");
            if (r.Class == DataClass.NotPersonal && r.Export != ExportRule.None)
                problems.Add($"{r.Location} is not personal but exported as {r.Export}");
            if (r.Purposes.Count == 0)
                problems.Add($"{r.Location} has no purpose");
            if (r.Class != DataClass.NotPersonal && r.Class != DataClass.ConfidentialBusiness && r.Subjects.Count == 0)
                problems.Add($"{r.Location} is {r.Class} but names no data subject");
            if (r.Export == ExportRule.AccessAndPortability && r.Purposes.All(p => !p.Basis.Contains("6(1)(b)") && !p.Basis.Contains("6(1)(a)")))
                problems.Add($"{r.Location} offers portability but no purpose rests on contract or consent (Art. 20, B4)");
        }
        return problems;
    }

    /// <summary>Purposes or decisions referenced by a rule that are not in the plan's lists.</summary>
    public static IReadOnlyList<string> UnknownReferences(IEnumerable<PersonalDataRule> rules)
    {
        var purposes = Purposes.All.ToHashSet();
        var decisions = Decisions.All.ToHashSet();
        return
        [
            .. rules.SelectMany(r => r.Purposes.Where(p => !purposes.Contains(p)).Select(p => $"{r.Location} names unknown purpose {p.Id}")),
            .. rules.SelectMany(r => r.DependsOn.Where(d => !decisions.Contains(d)).Select(d => $"{r.Location} depends on unknown decision {d.Id}")),
        ];
    }

    /// <summary>
    /// Integrations found in the source (configuration keys, HTTP clients,
    /// hosts, cookies, browser storage, web packages) that no external
    /// location names.
    /// </summary>
    public static IReadOnlyList<string> UnmappedTriggers(
        IEnumerable<PersonalDataRule> rules, IEnumerable<string> found, IEnumerable<string>? packagesThatSendNothing = null)
    {
        var mapped = rules.SelectMany(r => r.Triggers).ToHashSet(StringComparer.Ordinal);
        var quiet = (packagesThatSendNothing ?? []).Select(p => $"package:{p}").ToHashSet(StringComparer.Ordinal);
        return [.. found.Distinct().Where(t => !mapped.Contains(t) && !quiet.Contains(t)).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Triggers a rule names that the source no longer contains — a rule kept
    /// for an integration that is gone. Only the kinds the scan can find are
    /// checked.
    /// </summary>
    public static IReadOnlyList<string> StaleTriggers(IEnumerable<PersonalDataRule> rules, IEnumerable<string> found)
    {
        var present = found.ToHashSet(StringComparer.Ordinal);
        return [.. rules.SelectMany(r => r.Triggers).Where(t => !present.Contains(t)).Order(StringComparer.Ordinal)];
    }

    /// <summary>The shapes a value stored as this column's type can have.</summary>
    public static IReadOnlyList<Shape> ShapesFor(DbColumn column) => (column.DataType, column.UdtName) switch
    {
        ("text", _) or ("character varying", _) =>
            [Shape.Id, Shape.Enum, Shape.Value, Shape.Url, Shape.Secret, Shape.FreeText],
        ("ARRAY", "_text") or ("ARRAY", "_varchar") => [Shape.Id, Shape.Enum, Shape.Value, Shape.FreeText],
        ("ARRAY", _) => [Shape.Number],
        ("jsonb", _) or ("json", _) => [Shape.Json],
        ("inet", _) => [Shape.Value],
        ("timestamp with time zone", _) or ("timestamp without time zone", _) or ("date", _) => [Shape.Time],
        ("integer", _) or ("bigint", _) or ("smallint", _) => [Shape.Number, Shape.Id],
        ("double precision", _) or ("real", _) or ("numeric", _) => [Shape.Number],
        ("boolean", _) => [Shape.Flag],
        _ => [],
    };

    /// <summary>A column name that says prose. Matched on camelCase words, so <c>reasonCode</c> would match and <c>treason</c> would not.</summary>
    public static bool SoundsLikeProse(string column) =>
        Words(column).Any(w => ProseWords.Contains(w));

    private static readonly HashSet<string> ProseWords =
    [
        "note", "notes", "message", "body", "comment", "comments", "bio", "story", "reason", "description",
        "details", "instructions", "experience", "error", "summary", "headline", "policy", "title", "symptoms",
        "allergies", "medications", "text", "content",
    ];

    private static IEnumerable<string> Words(string column) =>
        CamelWords().Split(column).Select(w => w.ToLowerInvariant()).Where(w => w.Length > 0);

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])|_")]
    private static partial Regex CamelWords();

    private static IEnumerable<PersonalDataRule> ColumnRules(IEnumerable<PersonalDataRule> rules) =>
        rules.Where(r => r.Location.IsColumn);

    private static bool IsColumn(this PersonalDataRule rule) => rule.Location.IsColumn;
}
