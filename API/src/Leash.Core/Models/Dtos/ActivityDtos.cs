using System.Text.Json;

namespace Leash.Core.Models.Dtos;

// ── The activity log (STATUS §3-MON, Phase 3) ────────────────────────────

/// <summary>
/// <c>GET /admin/monitoring/activity</c>. The window defaults to the last 7
/// days and spans at most 366. <see cref="UserId"/> matches the user as the
/// actor <b>or</b> the subject — what they did and what was done to them.
/// <see cref="TargetId"/> needs <see cref="TargetType"/>.
/// </summary>
public sealed class ActivityQuery
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? UserId { get; set; }
    public string? Role { get; set; }
    public string? Category { get; set; }
    public string? Action { get; set; }
    public string? TargetType { get; set; }
    public string? TargetId { get; set; }
    public string? Source { get; set; }
    public string? Cursor { get; set; }
    public int? Limit { get; set; }
}

/// <summary>
/// One action. <see cref="Summary"/> is the stored template with the two
/// people's current names filled in, so a deleted account reads
/// "Deleted account" everywhere it appears.
/// </summary>
public sealed record ActivityEventDto(
    long Id,
    DateTimeOffset OccurredAt,
    MonitoringUserDto? Actor,
    string ActorRole,
    string Action,
    string Category,
    string Label,
    string TargetType,
    string TargetId,
    MonitoringUserDto? Subject,
    string Summary,
    JsonElement? Metadata,
    string? Ip,
    string Source,
    string RequestId);

/// <summary>Newest first; the total stops counting at 10,000 (<see cref="TotalCapped"/>).</summary>
public sealed record ActivityPage(ActivityEventDto[] Items, string? NextCursor, int Total, bool TotalCapped);

public sealed record ActivityActionDto(string Name, string Category, string Label);

/// <summary><c>GET /admin/monitoring/activity/actions</c> — the catalogue, for the filters.</summary>
public sealed record ActivityCatalogueDto(ActivityActionDto[] Actions, string[] Categories, string[] Roles);
