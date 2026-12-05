using System.Text.Json;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;

namespace Leash.Core.Services;

/// <summary>See <see cref="IStaffAccessLog"/>.</summary>
public sealed class StaffAccessLog(IStaffAccessRepository records, StaffGate gate) : IStaffAccessLog
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// A search box, as the record keeps it: <c>true</c> when something was
    /// typed, nothing otherwise. What was typed — often a name or an email —
    /// is not kept: the accounts the search returned are.
    /// </summary>
    public static object? Typed(string? text) => string.IsNullOrWhiteSpace(text) ? null : true;

    public async Task RecordAsync(
        string actorUserId, string what, IEnumerable<string?> subjectUserIds, string targetId = "",
        IReadOnlyDictionary<string, object?>? filters = null, int? rowCount = null, CancellationToken ct = default)
    {
        if (!StaffAccessKinds.Labels.ContainsKey(what))
            throw new ArgumentException($"\"{what}\" is not a StaffAccessKinds value", nameof(what));

        string[] subjects = [.. subjectUserIds.Where(s => !string.IsNullOrEmpty(s)).Select(s => s!).Distinct(StringComparer.Ordinal)];

        var kept = filters?
            .Where(f => f.Value is not null && !(f.Value is string s && s.Length == 0))
            .ToDictionary(f => f.Key, f => f.Value);
        var filtersJson = kept is { Count: > 0 } ? JsonSerializer.Serialize(kept, Json) : null;

        await records.InsertAsync(actorUserId, what, subjects, targetId, filtersJson,
            rowCount ?? subjects.Length, Ids.Now(), ct);
    }

    public async Task<(StaffAccessPage? Page, AdminRefusal? Refusal)> ListAsync(
        string callerId, StaffAccessQuery query, CancellationToken ct = default)
    {
        if (await gate.RequireAsync(callerId, StaffRoles.Admin, ct) is { } refusal) return (null, refusal);

        var (rows, next, total) = await records.ListAsync(query, Math.Clamp(query.Limit ?? 50, 1, 200), ct);

        return (new StaffAccessPage([.. rows.Select(r => new StaffAccessEntryDto(
            r.Id, r.ActorUserId, r.ActorName, r.What, StaffAccessKinds.Labels.GetValueOrDefault(r.What, r.What),
            r.SubjectUserIds, r.TargetId,
            r.Filters is null ? null : JsonDocument.Parse(r.Filters).RootElement.Clone(),
            r.RowCount, r.CreatedAt))], next, total), null);
    }
}
