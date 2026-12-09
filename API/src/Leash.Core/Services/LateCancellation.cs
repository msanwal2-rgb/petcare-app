namespace Leash.Core.Services;

/// <summary>
/// The late-cancellation warning (REQUIREMENTS.md C14, decided 2026-10-10).
///
/// A warning, not a rule: cancelling stays free and always allowed. Inside
/// the last <see cref="WarningHours"/> hours, whoever cancels is told what it
/// costs the other side and asked to confirm.
///
/// It lived only in the browser (<c>web/src/lib/cancellation.ts</c>), so a
/// mobile app would have had to copy it. The number lives here, is published
/// in <c>GET /config</c> (<c>rules.lateCancellationHours</c>), and each
/// booking and appointment says when it applies, as the warning on
/// <c>actions.cancel</c> (VALIDATION_PLAN.md V3).
/// </summary>
public static class LateCancellation
{
    public const int WarningHours = 12;

    /// <summary>True when the engagement starts within the window — or has already started.</summary>
    public static bool IsLate(DateTimeOffset start, DateTimeOffset now)
        => start - now < TimeSpan.FromHours(WarningHours);
}
