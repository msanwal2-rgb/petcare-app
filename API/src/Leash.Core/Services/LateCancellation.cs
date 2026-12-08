namespace Leash.Core.Services;

/// <summary>
/// The late-cancellation warning (REQUIREMENTS.md C14, decided 2026-10-10).
///
/// A warning, not a rule: cancelling stays free and always allowed. Inside
/// the last <see cref="WarningHours"/> hours, whoever cancels is told what it
/// costs the other side and asked to confirm.
///
/// It lived only in the browser (<c>web/src/lib/cancellation.ts</c>), so a
/// mobile app would have had to copy it. The number lives here now and is
/// published in <c>GET /config</c> (<c>rules.lateCancellationHours</c>,
/// VALIDATION_PLAN.md V5); VALIDATION_PLAN.md V3 has the server say on each
/// booking and appointment when the warning applies.
/// </summary>
public static class LateCancellation
{
    public const int WarningHours = 12;
}
