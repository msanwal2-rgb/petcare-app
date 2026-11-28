namespace Leash.Core.Models.Entities;

// ── The Overview's business figures (STATUS §3-MON, Phase 4) ─────────────

/// <summary>One bar of a leaderboard: a count, or cents.</summary>
public class LeaderRow
{
    public string UserId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? ProfileId { get; set; }
    public long Value { get; set; }
}

/// <summary>One owner's spend, through Leash and settled offline.</summary>
public class SpenderRow
{
    public string UserId { get; set; } = "";
    public string Name { get; set; } = "";
    public long ThroughLeashCents { get; set; }
    public long SettledOfflineCents { get; set; }
    public long TotalCents { get; set; }
}

/// <summary>The headline figures for one span.</summary>
public class TilesRow
{
    public int Bookings { get; set; }
    public int Visits { get; set; }
    public long CompletedCareCents { get; set; }
    public long LeashTakingsCents { get; set; }
}

public sealed record BusinessRows(
    TilesRow Tiles, TilesRow Previous,
    IReadOnlyList<LeaderRow> OwnersBooking, IReadOnlyList<LeaderRow> VetsBooked, IReadOnlyList<LeaderRow> CaretakersBooked,
    IReadOnlyList<LeaderRow> VetsEarning, IReadOnlyList<LeaderRow> CaretakersEarning, IReadOnlyList<SpenderRow> OwnersSpending);
