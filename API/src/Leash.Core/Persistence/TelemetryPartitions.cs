using System.Globalization;
using System.Text.RegularExpressions;

namespace Leash.Core.Persistence;

/// <summary>One range partition of a monitoring table: its name and the instants it covers, [From, To).</summary>
public sealed record TelemetryPartition(string Name, DateTimeOffset From, DateTimeOffset To);

/// <summary>
/// How the monitoring tables' partitions are named and bounded (db/changes/006).
///
/// <c>api_requests</c> is split by UTC day — <c>api_requests_p20261128</c> — so
/// its 30-day retention drops whole days. <c>activity_events</c> is split by
/// UTC month — <c>activity_events_p202611</c> — so the privacy retention job
/// (GDPR_PLAN.md Phase 5) drops a whole month once all of it is 24 months old.
///
/// The name is the contract: the maintenance job only ever drops a partition
/// whose name it can parse back into a day, so a partition somebody attached by
/// hand (an archive, a restore) is never its to remove.
/// </summary>
public static partial class TelemetryPartitions
{
    public const string ApiRequests = "api_requests";
    public const string ActivityEvents = "activity_events";

    public static TelemetryPartition RequestDay(DateOnly day)
    {
        var from = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return new(
            $"{ApiRequests}_p{day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}",
            from, from.AddDays(1));
    }

    public static TelemetryPartition ActivityMonth(int year, int month)
    {
        var from = new DateTimeOffset(year, month, 1, 0, 0, 0, TimeSpan.Zero);
        return new(
            $"{ActivityEvents}_p{year.ToString("D4", CultureInfo.InvariantCulture)}{month.ToString("D2", CultureInfo.InvariantCulture)}",
            from, from.AddMonths(1));
    }

    /// <summary>The day a request partition covers, or null for any name this class did not make.</summary>
    public static DateOnly? ParseRequestDay(string name)
    {
        var match = RequestDayName().Match(name);
        return match.Success && DateOnly.TryParseExact(
            match.Groups[1].Value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;
    }

    /// <summary>The first day of the month an activity partition covers, or null for any name this class did not make.</summary>
    public static DateOnly? ParseActivityMonth(string name)
    {
        var match = ActivityMonthName().Match(name);
        return match.Success && DateOnly.TryParseExact(
            match.Groups[1].Value + "01", "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;
    }

    /// <summary>A partition name this class could have made, for either table. The only names a repository will put into DDL.</summary>
    public static bool IsManagedName(string name) => ManagedName().IsMatch(name);

    [GeneratedRegex(@"^api_requests_p(\d{8})$", RegexOptions.CultureInvariant)]
    private static partial Regex RequestDayName();

    [GeneratedRegex(@"^activity_events_p(\d{6})$", RegexOptions.CultureInvariant)]
    private static partial Regex ActivityMonthName();

    [GeneratedRegex(@"^(api_requests_p\d{8}|activity_events_p\d{6})$", RegexOptions.CultureInvariant)]
    private static partial Regex ManagedName();
}
