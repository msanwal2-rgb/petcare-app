using Leash.Core.Models.Dtos;

namespace Leash.Core.Services.Interfaces;

/// <summary>
/// <b>Staff access records</b> (GDPR_PLAN.md Phase 6, G13): who opened whose
/// personal data in the admin console, which screen, when.
///
/// <para>Every admin read that shows identifiable people calls
/// <see cref="RecordAsync"/> once, after its role check passed and before it
/// answers. A refused request saw nothing and records nothing. If the record
/// cannot be written the read fails: the data is not shown unrecorded.</para>
///
/// <para>Records are append-only — no endpoint changes them and the table
/// refuses it — and kept 6 years like the audit log (B6). Only <c>admin</c>
/// reads them.</para>
/// </summary>
public interface IStaffAccessLog
{
    /// <param name="what">A <see cref="Models.Enums.StaffAccessKinds"/> value.</param>
    /// <param name="subjectUserIds">Every account the screen showed; nulls and repeats are dropped.</param>
    /// <param name="filters">Enum values and ids only. Pass a search box through <see cref="StaffAccessLog.Typed"/>.</param>
    /// <param name="rowCount">How many rows a list returned; the number of subjects when omitted.</param>
    Task RecordAsync(
        string actorUserId, string what, IEnumerable<string?> subjectUserIds, string targetId = "",
        IReadOnlyDictionary<string, object?>? filters = null, int? rowCount = null, CancellationToken ct = default);

    /// <summary>The records, newest first. <c>admin</c> only.</summary>
    Task<(StaffAccessPage? Page, AdminRefusal? Refusal)> ListAsync(
        string callerId, StaffAccessQuery query, CancellationToken ct = default);
}
