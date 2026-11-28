using System.Net;
using System.Text.Json;
using Leash.Core.Models.Entities;
using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;

namespace Leash.Core.Services;

/// <summary>See <see cref="IActivityLog"/>.</summary>
public sealed class ActivityLog(IActivityRepository repository, IRequestContext request) : IActivityLog
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task RecordAsync(ActivityEntry entry, ITransactionScope scope, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var actor = entry.Actor;

        // A subject is "the other party". Naming the actor again would make
        // their own timeline list the row twice over (as actor and subject).
        var subject = entry.SubjectUserId is { Length: > 0 } s && s != actor.UserId ? s : null;

        // The caller's address belongs to the caller. A system action taken
        // during somebody's request (an expired checkout swept up while
        // another customer checks out) is not that person's doing.
        var ip = actor.IsSystem || request.Ip is not { } raw || !IPAddress.TryParse(raw, out _) ? null : request.Ip;

        return repository.InsertAsync(new ActivityRow(
            Ids.Now(),
            actor.UserId,
            actor.Role,
            entry.Action.Name,
            entry.Action.Category,
            entry.TargetType,
            entry.TargetId,
            subject,
            entry.Summary,
            entry.Metadata is null ? null : JsonSerializer.Serialize(entry.Metadata, Json),
            ip,
            request.Source,
            request.RequestId), scope, ct);
    }

    public Task<int> ForgetAddressesAsync(string userId, ITransactionScope scope, CancellationToken ct = default)
        => repository.ClearIpForUserAsync(userId, scope, ct);
}
