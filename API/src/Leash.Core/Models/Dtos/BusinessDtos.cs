namespace Leash.Core.Models.Dtos;

// ── The business charts (STATUS §3-MON, Phase 4) ─────────────────────────

/// <summary>
/// <c>GET /admin/monitoring/business</c>. The window defaults to the last 24
/// hours (as the API charts beside it) and spans at most 400 days.
/// <see cref="IncludeCancelled"/>: count declined and cancelled bookings and
/// visits as booked (off by default).
/// </summary>
public sealed class BusinessQuery
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public bool? IncludeCancelled { get; set; }
}

/// <summary>
/// The headline figures for one span. Integer cents.
/// <see cref="CompletedCareCents"/>: completed bookings and visits at their
/// recorded price (settled offline — completed counts as paid).
/// <see cref="LeashTakingsCents"/>: payments taken through Leash (store, Leash
/// Plus, adoption fees) less what was refunded.
/// </summary>
public sealed record BusinessTilesDto(int Bookings, int Visits, long CompletedCareCents, long LeashTakingsCents);

/// <summary>One bar: a person and their figure (a count, or cents). <see cref="ProfileId"/> is the vet or caretaker profile, when there is one.</summary>
public sealed record LeaderDto(string UserId, string Name, string? ProfileId, long Value);

/// <summary>One owner's spend, in two parts that stack.</summary>
public sealed record SpenderDto(string UserId, string Name, long ThroughLeashCents, long SettledOfflineCents, long TotalCents);

/// <summary>
/// Everything the Overview's business section draws. Everything is counted
/// by <b>when it was booked</b> (<c>createdAt</c>) inside the window; each
/// board is the top 10, ties broken by name.
/// </summary>
public sealed record BusinessOverviewDto(
    DateTimeOffset From,
    DateTimeOffset To,
    bool IncludeCancelled,
    BusinessTilesDto Tiles,
    BusinessTilesDto Previous,
    LeaderDto[] OwnersBooking,
    LeaderDto[] VetsBooked,
    LeaderDto[] CaretakersBooked,
    LeaderDto[] VetsEarning,
    LeaderDto[] CaretakersEarning,
    SpenderDto[] OwnersSpending);
