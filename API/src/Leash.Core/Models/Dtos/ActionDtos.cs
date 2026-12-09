using System.Text.Json.Serialization;
using Leash.Core.Services;
using Leash.Core.Validation;

namespace Leash.Core.Models.Dtos;

/// <summary>
/// Whether the caller may do one thing to a record right now
/// (VALIDATION_PLAN.md V3), so an app shows the right buttons without
/// re-deriving the lifecycle from <c>status</c>.
///
/// <code>
/// { "allowed": true,  "warning": { "code": "late_cancellation", "hours": 12 } }
/// { "allowed": false, "reason":  { "code": "invalid_transition" } }
/// </code>
///
/// Worked out by the same rules that refuse the write, so the two cannot
/// disagree about the record's own state. The write stays the authority: a
/// race, or a rule about <i>another</i> record (a rival approval, a pet with
/// live bookings), can still refuse an action shown as allowed, with the
/// conflict code the write always gives.
///
/// <see cref="Reason"/>'s code is the <c>code</c> the write would answer with
/// (a <see cref="ConflictCode"/>), or <see cref="ActionCodes.NotPermitted"/>
/// when the write would be a 403 because it is the other party's to do.
/// </summary>
public sealed record ActionState(bool Allowed)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ActionReason? Reason { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ActionWarning? Warning { get; init; }

    public static ActionState Yes { get; } = new(true);

    /// <summary>Refused for the record's state: the write would be a 409 with this code.</summary>
    public static ActionState No(ConflictCode code) => new(false) { Reason = new ActionReason(code.Value) };

    /// <summary>Refused for the person: the write would be a 403.</summary>
    public static ActionState NotPermitted { get; } =
        new(false) { Reason = new ActionReason(ActionCodes.NotPermitted) };

    /// <summary>
    /// A cancellation, with the late-cancellation warning (REQUIREMENTS.md
    /// C14) when the engagement starts inside <see cref="LateCancellation.WarningHours"/>
    /// or has started. Cancelling stays free; the warning only asks the app to
    /// confirm first.
    /// </summary>
    public static ActionState Cancel(ActionState state, DateTimeOffset start, DateTimeOffset now)
        => state.Allowed && LateCancellation.IsLate(start, now)
            ? state with { Warning = new ActionWarning(ActionCodes.LateCancellation, LateCancellation.WarningHours) }
            : state;
}

/// <summary>Why an action is not allowed.</summary>
public sealed record ActionReason(string Code);

/// <summary>Something to tell the person before they go ahead. Not a refusal.</summary>
public sealed record ActionWarning(string Code, int Hours);

/// <summary>What the caller may do to one booking.</summary>
public sealed record BookingActionsDto(
    ActionState Accept,
    ActionState Decline,
    ActionState Start,
    ActionState Complete,
    ActionState Cancel,
    ActionState Review);

/// <summary>
/// What the caller may do to one vet appointment. <see cref="Complete"/> covers
/// both the plain status move and the visit summary, which share the rule.
/// </summary>
public sealed record AppointmentActionsDto(
    ActionState Confirm,
    ActionState Decline,
    ActionState Start,
    ActionState Complete,
    ActionState Cancel,
    ActionState Reschedule,
    ActionState Review);

/// <summary>What the customer may do to their order. <see cref="Pay"/> is the retry of an unfinished payment.</summary>
public sealed record OrderActionsDto(ActionState Cancel, ActionState Pay);

/// <summary>
/// What the caller may do to one adoption application. The shelter's moves are
/// <see cref="Review"/> (to <c>under_review</c>), <see cref="Approve"/>,
/// <see cref="Reject"/> and <see cref="Complete"/>; the applicant's are
/// <see cref="Withdraw"/> and <see cref="Pay"/>.
/// </summary>
public sealed record ApplicationActionsDto(
    ActionState Review,
    ActionState Approve,
    ActionState Reject,
    ActionState Withdraw,
    ActionState Pay,
    ActionState Complete);

/// <summary>What the owner may do to their pet.</summary>
public sealed record PetActionsDto(ActionState Delete);
