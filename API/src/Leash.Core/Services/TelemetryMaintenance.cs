using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.Configuration;

namespace Leash.Core.Services;

/// <summary>
/// The monitoring tables' housekeeping (STATUS §3-MON, owner's retention,
/// 2026-11-28): API requests 30 days, errors 90 days, hourly API summaries 13
/// months. Activity is the privacy retention job's (GDPR_PLAN.md Phase 5):
/// security events 12 months, the rest 24, IP addresses 90 days.
///
/// ── Partitions ahead ──
///
/// Request days from yesterday to <c>Telemetry:Partitions:RequestDaysAhead</c>
/// (3) ahead, and activity months from this one to
/// <c>Telemetry:Partitions:ActivityMonthsAhead</c> (2) ahead. Yesterday as
/// well as today, so a run just after midnight UTC still covers the stragglers
/// of the day before. A row that arrives before its partition exists lands in
/// the table's default partition and is moved in when the partition is made —
/// so the job being down never loses or refuses a row, it only leaves the
/// default partition holding more than it should.
///
/// ── Retention behind ──
///
/// A request day is dropped once all of it is older than the cut-off — the
/// whole partition in one statement, which is the point of partitioning by
/// day: no row-by-row DELETE, no vacuum debt. Requests left in the default
/// partition, error rows, error groups not seen within retention, and hourly
/// summaries are trimmed in bounded batches. Activity partitions are made
/// here and dropped by <c>PrivacyRetention</c>.
/// </summary>
public sealed class TelemetryMaintenance(
    ITelemetryMaintenanceRepository repository,
    IConfiguration config) : ITelemetryMaintenance
{
    private const int BatchSize = 5_000;

    public async Task<TelemetryMaintenanceReport> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        await using var held = await repository.TryLockAsync(ct);
        if (held is null) return TelemetryMaintenanceReport.SkippedRun;

        var settings = TelemetrySettings.From(config);
        now = now.ToUniversalTime();
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var created = new List<string>();

        for (var day = today.AddDays(-1); day <= today.AddDays(settings.RequestDaysAhead); day = day.AddDays(1))
        {
            var partition = TelemetryPartitions.RequestDay(day);
            if (await repository.EnsurePartitionAsync(PartitionedLog.ApiRequests, partition, ct))
                created.Add(partition.Name);
        }

        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        for (var ahead = 0; ahead <= settings.ActivityMonthsAhead; ahead++)
        {
            var month = thisMonth.AddMonths(ahead);
            var partition = TelemetryPartitions.ActivityMonth(month.Year, month.Month);
            if (await repository.EnsurePartitionAsync(PartitionedLog.ActivityEvents, partition, ct))
                created.Add(partition.Name);
        }

        var requestCutoff = now.AddDays(-settings.ApiRequestDays);
        var dropped = new List<string>();

        foreach (var name in await repository.ListPartitionsAsync(PartitionedLog.ApiRequests, ct))
        {
            if (TelemetryPartitions.ParseRequestDay(name) is not { } day) continue;
            if (TelemetryPartitions.RequestDay(day).To > requestCutoff) continue;

            await repository.DropPartitionAsync(PartitionedLog.ApiRequests, name, ct);
            dropped.Add(name);
        }

        var errorCutoff = now.AddDays(-settings.ErrorDays);

        return new TelemetryMaintenanceReport(
            Skipped: false,
            Created: created,
            Dropped: dropped,
            ErrorEventsDeleted: await DeleteAllBeforeAsync(RetainedLog.ErrorEvents, errorCutoff, ct),
            ErrorGroupsDeleted: await DeleteAllBeforeAsync(RetainedLog.ErrorGroups, errorCutoff, ct),
            HourlyStatsDeleted: await DeleteAllBeforeAsync(
                RetainedLog.HourlyStats, now.AddMonths(-settings.HourlyStatsMonths), ct),
            StrayRequestsDeleted: await DeleteAllBeforeAsync(RetainedLog.StrayRequests, requestCutoff, ct));
    }

    private async Task<int> DeleteAllBeforeAsync(RetainedLog log, DateTimeOffset cutoff, CancellationToken ct)
    {
        var total = 0;
        int deleted;
        do
        {
            deleted = await repository.DeleteBatchBeforeAsync(log, cutoff, BatchSize, ct);
            total += deleted;
        } while (deleted == BatchSize);

        return total;
    }

    /// <summary>The <c>Telemetry:*</c> settings, each clamped to something that cannot empty a table by mistake.</summary>
    private sealed record TelemetrySettings(
        int ApiRequestDays,
        int ErrorDays,
        int HourlyStatsMonths,
        int RequestDaysAhead,
        int ActivityMonthsAhead)
    {
        public static TelemetrySettings From(IConfiguration config) => new(
            ApiRequestDays: Math.Max(1, config.GetValue("Telemetry:Retention:ApiRequestDays", 30)),
            ErrorDays: Math.Max(1, config.GetValue("Telemetry:Retention:ErrorDays", 90)),
            HourlyStatsMonths: Math.Max(1, config.GetValue("Telemetry:Retention:HourlyStatsMonths", 13)),
            RequestDaysAhead: Math.Clamp(config.GetValue("Telemetry:Partitions:RequestDaysAhead", 3), 1, 30),
            ActivityMonthsAhead: Math.Clamp(config.GetValue("Telemetry:Partitions:ActivityMonthsAhead", 2), 1, 12));
    }
}
