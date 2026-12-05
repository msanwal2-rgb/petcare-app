using Leash.Core.Privacy;

namespace Leash.Core.Models.Dtos;

/// <summary>What one retention run did, rule by rule. No personal data: counts and rule names only.</summary>
public sealed record RetentionReport(
    bool Skipped, IReadOnlyDictionary<string, int> Counts, IReadOnlyList<string> Failures)
{
    public static readonly RetentionReport SkippedRun = new(true, new Dictionary<string, int>(), []);

    public bool DidAnything => Counts.Values.Any(c => c > 0) || Failures.Count > 0;
}

/// <summary>A <c>retention_runs</c> row on the wire.</summary>
public sealed record RetentionRunDto(
    string Id,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    string Status,
    IReadOnlyDictionary<string, int> Counts,
    string? Error);

/// <summary>One rule as the admin view lists it.</summary>
public sealed record RetentionRuleDto(string Name, string What, string Period, string Decision, bool DecisionOpen);

/// <summary>
/// GET /admin/retention: the rules, the latest runs, the deleted-accounts
/// register's size, and whether a restored backup is waiting to be reconciled.
/// </summary>
public sealed record RetentionOverviewDto(
    IReadOnlyList<RetentionRuleDto> Rules,
    IReadOnlyList<RetentionRunDto> Runs,
    DeletionRegisterSummary Register,
    int AccountsBack);

/// <summary>The restore gate's finding: ids on the register whose accounts are back. Ids only.</summary>
public sealed record RestoreCheck(bool RegisterEnabled, IReadOnlyList<string> Returned)
{
    public bool Reconciled => Returned.Count == 0;
}

/// <summary>What reconciling did: how many came back, how many were erased again, which are still back.</summary>
public sealed record RestoreReconciliation(int Found, int Replayed, IReadOnlyList<string> StillReturned);
