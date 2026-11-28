using System.Reflection;
using System.Text.Json;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;

namespace Leash.Core.Services.Interfaces;

/// <summary>
/// The activity log's write side (STATUS §3-MON, Phase 3): every successful
/// business action, recorded <b>inside the action's own transaction</b> —
/// the action and its row commit together or not at all, so a row can never
/// be lost or invented. Never queued (contrast <see cref="IApiRequestLog"/>).
///
/// Failed attempts are not recorded: a refused login or a 409 is in the
/// request log already, and recording failures in a table kept forever would
/// let a brute-force attack fill it.
/// </summary>
public interface IActivityLog
{
    /// <summary>
    /// Record one action in <paramref name="scope"/>. Stamps the time
    /// (<see cref="Ids.Now"/>) and, from <see cref="IRequestContext"/>, the
    /// source and request id — and the address, unless the actor is
    /// <c>system</c> (a job working during somebody's request must not carry
    /// that somebody's address onto another user's timeline).
    /// </summary>
    Task RecordAsync(ActivityEntry entry, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>
    /// Clear the address on every row this user is in, as actor <b>or</b>
    /// subject (account deletion, owner 2026-11-28). The rows stay — activity
    /// is kept forever — and so does everything else on them.
    /// </summary>
    Task<int> ForgetAddressesAsync(string userId, ITransactionScope scope, CancellationToken ct = default);
}

/// <summary>
/// Who did it. <see cref="Role"/> null means "the account's own role" —
/// worked out in the INSERT from the user row (staff, vet, caretaker,
/// shelter, else owner), for account-level actions that have no capacity of
/// their own: signing in, editing one's details, adding a pet.
/// </summary>
public readonly record struct ActivityActor(string? UserId, string? Role)
{
    public static readonly ActivityActor System = new(null, ActorRoles.System);

    public static ActivityActor Account(string userId) => new(userId, null);
    public static ActivityActor Owner(string userId) => new(userId, ActorRoles.Owner);
    public static ActivityActor Caretaker(string userId) => new(userId, ActorRoles.Caretaker);
    public static ActivityActor Vet(string userId) => new(userId, ActorRoles.Vet);
    public static ActivityActor Shelter(string userId) => new(userId, ActorRoles.Shelter);
    public static ActivityActor Staff(string userId) => new(userId, ActorRoles.Staff);
    public static ActivityActor Guest(string userId) => new(userId, ActorRoles.Guest);

    public bool IsSystem => UserId is null;
}

/// <summary>
/// One action. <see cref="Summary"/> is a template: <c>{actor}</c> and
/// <c>{subject}</c> are replaced by the two people's <i>current</i> names when
/// the log is read, so deleting an account (which scrubs the name) takes the
/// name out of every row it appears in. Anything else in it is literal —
/// build literals with <see cref="ActivityText.Literal"/>.
///
/// <b>Never</b> put an email, a phone number, message or review text,
/// health-record content or payment details in the summary or the metadata.
/// </summary>
/// <param name="SubjectUserId">The other party — the owner a vet declined — so a user's filter finds what was done <i>to</i> them. Null when there is none, or when it would be the actor.</param>
/// <param name="Metadata">Small and structured: <c>{ from, to, priceCents }</c>. Serialised camelCase.</param>
public sealed record ActivityEntry(
    ActivityAction Action,
    ActivityActor Actor,
    string TargetType,
    string TargetId,
    string Summary,
    string? SubjectUserId = null,
    object? Metadata = null);

/// <summary>Helpers for building summaries and metadata.</summary>
public static class ActivityText
{
    public const string ActorToken = "{actor}";
    public const string SubjectToken = "{subject}";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// A user-supplied word (a pet's name, a listing headline) made safe for a
    /// template: braces removed, so it can never become a placeholder, and cut
    /// to 80 characters.
    /// </summary>
    public static string Literal(string? value)
    {
        var text = (value ?? "").Replace("{", "").Replace("}", "").Trim();
        return text.Length > 80 ? text[..80] + "…" : text;
    }

    /// <summary>The template with the names filled in. A missing person reads "someone"; the system reads "Leash".</summary>
    public static string Render(string template, string? actorName, string? subjectName, bool actorIsSystem)
        => template
            .Replace(ActorToken, actorIsSystem ? "Leash" : Name(actorName))
            .Replace(SubjectToken, Name(subjectName));

    private static string Name(string? name) => string.IsNullOrWhiteSpace(name) ? "someone" : name;

    /// <summary>
    /// The camelCase names of the fields a patch actually carried (non-null
    /// properties). Names only, never values: a changed address or phone
    /// number is the user's business, the fact of the change is the log's.
    /// </summary>
    public static string[] FieldsSent(object patch, params string[] except)
        => [.. patch.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0 && p.GetValue(patch) is not null)
            .Select(p => Json.PropertyNamingPolicy!.ConvertName(p.Name))
            .Where(n => !except.Contains(n))
            .Order(StringComparer.Ordinal)];

    /// <summary>A service type or status as words: <c>in_progress</c> → "in progress".</summary>
    public static string Words(string value) => value.Replace('_', ' ');
}
