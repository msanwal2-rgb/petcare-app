namespace Leash.Core.Services.Interfaces;

/// <summary>
/// Keeps the monitoring tables in shape (STATUS §3-MON): partitions ahead of
/// time, retention behind. Idempotent and safe to run on every instance — one
/// at a time does the work under an advisory lock, the others skip.
/// </summary>
public interface ITelemetryMaintenance
{
    Task<TelemetryMaintenanceReport> RunAsync(DateTimeOffset now, CancellationToken ct = default);
}

/// <summary>What one run did. <see cref="Skipped"/> when another instance held the lock.</summary>
public sealed record TelemetryMaintenanceReport(
    bool Skipped,
    IReadOnlyList<string> Created,
    IReadOnlyList<string> Dropped,
    int ErrorEventsDeleted,
    int ErrorGroupsDeleted,
    int HourlyStatsDeleted,
    int StrayRequestsDeleted)
{
    public static TelemetryMaintenanceReport SkippedRun { get; } = new(true, [], [], 0, 0, 0, 0);

    public bool DidAnything =>
        Created.Count + Dropped.Count + ErrorEventsDeleted + ErrorGroupsDeleted
        + HourlyStatsDeleted + StrayRequestsDeleted > 0;
}
