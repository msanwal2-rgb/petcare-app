using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Persistence;

namespace Leash.Core.Repositories.Interfaces;

/// <summary><c>activity_events</c> (006): one row per action, in the action's transaction; read by the admin Activity tab.</summary>
public interface IActivityRepository
{
    /// <summary>
    /// One INSERT on the caller's connection. A null <see cref="ActivityRow.ActorRole"/>
    /// is worked out from the actor's user row in the same statement.
    /// </summary>
    Task InsertAsync(ActivityRow row, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>Null the address on every row the user is actor or subject of. Returns how many rows changed.</summary>
    Task<int> ClearIpForUserAsync(string userId, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>
    /// Newest first, keyset on (occurredAt, id), always inside the window. A
    /// user filter is two index scans (as actor; as subject but not actor)
    /// merged, so a row is never returned twice. The total counts no further
    /// than <paramref name="countCap"/> + 1.
    /// </summary>
    Task<(IReadOnlyList<ActivityEventEntity> Rows, string? NextCursor, int Total)> ListAsync(
        ActivityQuery query, DateTimeOffset from, DateTimeOffset to, int limit, int countCap, CancellationToken ct = default);
}
