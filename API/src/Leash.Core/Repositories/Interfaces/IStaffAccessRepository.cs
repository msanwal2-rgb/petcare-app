using Leash.Core.Models.Dtos;

namespace Leash.Core.Repositories.Interfaces;

/// <summary><c>staff_access_log</c>: insert and read. Nothing updates or deletes here — the table refuses it (014_staff_access.sql); only the retention job removes rows past their period.</summary>
public interface IStaffAccessRepository
{
    Task InsertAsync(
        string actorUserId, string what, string[] subjectUserIds, string targetId, string? filtersJson, int rowCount,
        DateTimeOffset at, CancellationToken ct = default);

    Task<(IReadOnlyList<StaffAccessRow> Rows, string? NextCursor, int Total)> ListAsync(
        StaffAccessQuery query, int limit, CancellationToken ct = default);
}

public sealed class StaffAccessRow
{
    public string Id { get; set; } = "";
    public string ActorUserId { get; set; } = "";
    public string ActorName { get; set; } = "";
    public string What { get; set; } = "";
    public string[] SubjectUserIds { get; set; } = [];
    public string TargetId { get; set; } = "";
    public string? Filters { get; set; }
    public int RowCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long Seq { get; set; }
}
