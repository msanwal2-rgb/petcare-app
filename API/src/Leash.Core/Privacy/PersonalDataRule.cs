namespace Leash.Core.Privacy;

/// <summary>
/// Where a piece of personal data lives: <c>("postgres", "pets.behaviorNotes")</c>
/// for a column, <c>("stripe", "customer and payments")</c> for anything outside
/// the database.
/// </summary>
public sealed record DataLocation(string System, string Name)
{
    public const string Postgres = "postgres";

    public bool IsColumn => System == Postgres;

    /// <summary>The table, for a column location.</summary>
    public string Table => IsColumn ? Name[..Name.IndexOf('.')] : "";

    /// <summary>The column, for a column location.</summary>
    public string Column => IsColumn ? Name[(Name.IndexOf('.') + 1)..] : "";

    public override string ToString() => IsColumn ? Name : $"{System}: {Name}";
}

/// <summary>
/// What applies to one location (GDPR_PLAN.md C4): what it holds, why, for whom,
/// what an access or portability request returns, what erasure does and how
/// long it is kept. Export, erasure, retention and the records-of-processing
/// document all read these rules — never a table-specific list elsewhere
/// (GDPR_PLAN.md Part E).
/// </summary>
public sealed record PersonalDataRule
{
    public required DataLocation Location { get; init; }
    public required DataClass Class { get; init; }
    public required Shape Shape { get; init; }
    public required RecordKind Kind { get; init; }
    public required IReadOnlyList<Purpose> Purposes { get; init; }
    public required IReadOnlyList<Subject> Subjects { get; init; }
    public required ExportRule Export { get; init; }
    public required ErasureRule Erasure { get; init; }

    /// <summary>How long it is kept today, and what the plan proposes where that differs.</summary>
    public required string Retention { get; init; }

    /// <summary>The module or team responsible for it.</summary>
    public required string Owner { get; init; }

    /// <summary>The processor or recipient outside Leash that also holds it, if any.</summary>
    public string? Processor { get; init; }

    /// <summary>Decisions and open questions this rule waits on. Any open one makes the rule provisional.</summary>
    public IReadOnlyList<Decision> DependsOn { get; init; } = [];

    /// <summary>What free text or a document here might hold beyond what was asked for.</summary>
    public MayContain MayContain { get; init; }

    /// <summary>
    /// For a column whose name sounds like prose (<c>reason</c>, <c>notes</c>…)
    /// but whose values are not — why. The free-text check accepts nothing less.
    /// </summary>
    public string? StructuredBecause { get; init; }

    /// <summary>
    /// For an external location: the things in the code that reach it — a
    /// configuration key (<c>config:Email:ResendApiKey</c>), a host
    /// (<c>host:api.resend.com</c>), an HTTP client (<c>http-client:ResendMailer</c>),
    /// a cookie (<c>cookie:leash.session</c>), browser storage
    /// (<c>storage:leash-cart</c>) or a web package (<c>package:@stripe/stripe-js</c>).
    /// The coverage test finds each of these in the source and requires a rule
    /// that names it.
    /// </summary>
    public IReadOnlyList<string> Triggers { get; init; } = [];

    /// <summary>Anything a reader (or the lawyer) needs to know that the fields do not say.</summary>
    public string? Note { get; init; }

    /// <summary>Prose or a document: may name other people or reveal health, so it is never treated as anonymous.</summary>
    public bool FreeText => Shape is Shape.FreeText or Shape.Json;

    /// <summary>True until every purpose's basis is approved and every decision it depends on is made.</summary>
    public bool Provisional => Purposes.Any(p => !p.Approved) || DependsOn.Any(d => d.Open);
}

/// <summary>
/// Declares one table's rules: the defaults that hold for the table, then every
/// column by name. There are no wildcards on purpose — a column added to the
/// schema without a line here fails <c>PersonalDataCoverageTests</c>.
/// </summary>
public sealed class TableRules
{
    private readonly string _table;
    private readonly PersonalDataRule _defaults;
    private readonly List<PersonalDataRule> _rules = [];

    public TableRules(
        string table, RecordKind kind, string owner, Purpose[] purposes, Subject[] subjects,
        ExportRule export, ErasureRule erasure, string retention,
        DataClass @class = DataClass.Personal, Decision[]? dependsOn = null, string? processor = null)
    {
        _table = table;
        _defaults = new PersonalDataRule
        {
            Location = new DataLocation(DataLocation.Postgres, table),
            Class = @class,
            Shape = Shape.Value,
            Kind = kind,
            Purposes = purposes,
            Subjects = subjects,
            Export = export,
            Erasure = erasure,
            Retention = retention,
            Owner = owner,
            Processor = processor,
            DependsOn = dependsOn ?? [],
        };
    }

    public string Table => _table;
    public IReadOnlyList<PersonalDataRule> Rules => _rules;

    /// <summary>
    /// One column. Unset arguments take the table's defaults, except that an
    /// <see cref="Shape.Id"/> or <see cref="Shape.Secret"/> column is not
    /// exported by default (an export resolves ids to names; it never hands out
    /// a hash), and free text is assumed to hold other people and health
    /// unless <paramref name="may"/> says otherwise.
    /// </summary>
    public TableRules C(
        string column, Shape shape,
        DataClass? @class = null, ExportRule? export = null, ErasureRule? erasure = null,
        string? retention = null, Purpose[]? purposes = null, Subject[]? subjects = null,
        MayContain? may = null, Decision[]? dependsOn = null, string? processor = null,
        string? structuredBecause = null, string? note = null)
    {
        var freeText = shape is Shape.FreeText or Shape.Json;
        _rules.Add(_defaults with
        {
            Location = new DataLocation(DataLocation.Postgres, $"{_table}.{column}"),
            Shape = shape,
            Class = @class ?? _defaults.Class,
            Export = export ?? (shape is Shape.Id or Shape.Secret ? ExportRule.None : _defaults.Export),
            Erasure = erasure ?? _defaults.Erasure,
            Retention = retention ?? _defaults.Retention,
            Purposes = purposes ?? _defaults.Purposes,
            Subjects = subjects ?? _defaults.Subjects,
            MayContain = may ?? (freeText ? MayContain.OtherPeople | MayContain.HealthOfAPerson : MayContain.Nothing),
            DependsOn = dependsOn is null ? _defaults.DependsOn : [.. _defaults.DependsOn, .. dependsOn],
            Processor = processor ?? _defaults.Processor,
            StructuredBecause = structuredBecause,
            Note = note,
        });
        return this;
    }
}
