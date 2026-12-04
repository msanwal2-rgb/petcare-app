namespace Leash.Core.Models.Dtos;

/// <summary>
/// Something that stops an account being erased yet (D2): work in progress that
/// another person is relying on, or money still moving.
/// </summary>
/// <param name="Kind">A fixed code the page can explain: <c>booking</c>, <c>appointment</c>, <c>order</c>, <c>membership</c>, <c>adoption</c>, <c>refund</c>.</param>
/// <param name="Count">How many of them.</param>
/// <param name="Message">What to do about it, in words.</param>
public sealed record ErasureBlockerDto(string Kind, int Count, string Message);

public sealed record ErasureStepDto(
    string Step, string Status, int RowsDone, int Attempts, string? LastError, DateTimeOffset? DoneAt);

public sealed record ErasureJobDto(
    string Id, string UserId, string Source, string Status,
    DateTimeOffset RequestedAt, DateTimeOffset DueAt,
    DateTimeOffset? CompletedAt, DateTimeOffset? CancelledAt, string? LastError,
    IReadOnlyList<ErasureStepDto> Steps);

/// <summary>What "Your data" shows before the person asks: whether anything is in the way, and how they will be asked to confirm.</summary>
/// <param name="Confirm"><c>password</c>, or <c>recent_sign_in</c> for an account with no password (Google only).</param>
/// <param name="RecentSignIn">For a Google-only account: whether the last sign-in is recent enough to go ahead.</param>
public sealed record ErasureOverviewDto(
    IReadOnlyList<ErasureBlockerDto> Blockers, string Confirm, bool RecentSignIn);

/// <summary>The person's request (D1).</summary>
/// <param name="Password">Required when the account has one; re-authentication, not trust in the session.</param>
/// <param name="When"><c>now</c> or <c>in_7_days</c>.</param>
public sealed record ErasureRequest(string? Password, string When);

/// <summary>An admin's deletion. <paramref name="Reason"/> is required to go ahead despite blockers, and is audited.</summary>
public sealed record AdminErasureRequest(string? Reason);

/// <summary>The answer to a request: the job as it stands, which for "now" is usually finished.</summary>
public sealed record ErasureAcceptedDto(ErasureJobDto Job, string? DevLink = null);

public sealed record CancelErasureRequest(string Token);
