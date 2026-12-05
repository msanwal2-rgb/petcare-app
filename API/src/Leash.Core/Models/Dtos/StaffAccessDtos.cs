using System.Text.Json;

namespace Leash.Core.Models.Dtos;

/// <summary>
/// One staff access record (GDPR_PLAN.md Phase 6): who opened which screen,
/// when, and the accounts it showed. <see cref="Filters"/> are enum values and
/// ids; a search box reads <c>"q": true</c>, never what was typed.
/// </summary>
public sealed record StaffAccessEntryDto(
    string Id,
    string ActorUserId,
    string ActorName,
    string What,
    string Label,
    string[] SubjectUserIds,
    string TargetId,
    JsonElement? Filters,
    int RowCount,
    DateTimeOffset CreatedAt);

public sealed record StaffAccessPage(StaffAccessEntryDto[] Items, string? NextCursor, int Total);

/// <summary>GET /admin/access-log. Give a subject ("who opened this person's data?") or an actor ("what did this member of staff open?"), or neither.</summary>
public sealed class StaffAccessQuery
{
    public string? SubjectUserId { get; set; }
    public string? ActorUserId { get; set; }
    public string? What { get; set; }
    public int? Limit { get; set; }
    public string? Cursor { get; set; }
}
