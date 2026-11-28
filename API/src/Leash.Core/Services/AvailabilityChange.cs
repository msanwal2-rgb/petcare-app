using Leash.Core.Persistence;

namespace Leash.Core.Services;

/// <summary>
/// What saving a calendar changed, for the activity log
/// (<c>availability.vet_saved</c>, <c>availability.caretaker_saved</c>). A save
/// replaces the whole calendar (STATUS §3-AV), so the change is the difference
/// between the days open from today on before and after: how many opened, how
/// many closed, how many are open now, and the range the save covered.
/// </summary>
public static class AvailabilityChange
{
    public sealed record Summary(int Opened, int Closed, int OpenDays, string? From, string? To);

    public static Summary Of(
        IEnumerable<(DateOnly Date, int Sets)> before, IEnumerable<(DateOnly Date, int Sets)> after)
    {
        var today = DateOnly.FromDateTime(Ids.Now().UtcDateTime);
        var saved = after.ToList();

        var wasOpen = before.Where(d => d.Date >= today && d.Sets > 0).Select(d => d.Date).ToHashSet();
        var isOpen = saved.Where(d => d.Date >= today && d.Sets > 0).Select(d => d.Date).ToHashSet();

        return new Summary(
            Opened: isOpen.Count(d => !wasOpen.Contains(d)),
            Closed: wasOpen.Count(d => !isOpen.Contains(d)),
            OpenDays: isOpen.Count,
            From: saved.Count == 0 ? null : saved.Min(d => d.Date).ToString("yyyy-MM-dd"),
            To: saved.Count == 0 ? null : saved.Max(d => d.Date).ToString("yyyy-MM-dd"));
    }

    /// <summary>The activity line: "opened 5 days, closed 2".</summary>
    public static string Words(Summary s)
        => $"opened {s.Opened} day{(s.Opened == 1 ? "" : "s")} and closed {s.Closed}, {s.OpenDays} open";
}
