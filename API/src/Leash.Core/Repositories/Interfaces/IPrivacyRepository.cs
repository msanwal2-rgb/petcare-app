using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Persistence;
using Leash.Core.Privacy;

namespace Leash.Core.Repositories.Interfaces;

/// <summary>The privacy request register, the account's privacy fields, and reading a person's data for an export (GDPR_PLAN.md Phase 4).</summary>
public interface IPrivacyRepository
{
    // ── The account ──
    Task<PrivacySubjectEntity?> GetSubjectAsync(string userId, ITransactionScope? scope = null, bool forUpdate = false, CancellationToken ct = default);
    Task<bool> EmailTakenAsync(string email, string exceptUserId, ITransactionScope scope, CancellationToken ct = default);
    Task SetPendingEmailAsync(string userId, string? email, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>The pending address becomes the address, and counts as verified: the link proved it.</summary>
    Task ApplyPendingEmailAsync(string userId, ITransactionScope scope, CancellationToken ct = default);

    Task SetRestrictedAsync(string userId, DateTimeOffset? at, ITransactionScope scope, CancellationToken ct = default);
    Task AddObjectionAsync(string userId, string purpose, ITransactionScope scope, CancellationToken ct = default);

    // ── Requests ──
    Task InsertAsync(PrivacyRequestEntity request, ITransactionScope scope, CancellationToken ct = default);
    Task UpdateAsync(PrivacyRequestEntity request, ITransactionScope scope, CancellationToken ct = default);
    Task<PrivacyRequestEntity?> GetAsync(string id, ITransactionScope? scope = null, bool forUpdate = false, CancellationToken ct = default);
    Task<IReadOnlyList<PrivacyRequestEntity>> ListForUserAsync(string userId, CancellationToken ct = default);

    /// <summary>A new download replaces the old: any of this type still available closes now. One live link per person and kind.</summary>
    Task CloseDownloadsAsync(string userId, string type, DateTimeOffset now, ITransactionScope scope, CancellationToken ct = default);

    Task MarkDownloadedAsync(string id, DateTimeOffset at, ITransactionScope scope, CancellationToken ct = default);

    /// <summary>The register: open requests first, soonest due (most overdue) at the top; then the rest, newest first.</summary>
    Task<AdminPrivacyPage> SearchAsync(AdminPrivacyQuery query, DateTimeOffset now, CancellationToken ct = default);

    // ── Exports ──
    /// <summary>Every section of <see cref="ExportPlan"/> that has rows for this person, with the columns the map allows.</summary>
    Task<IReadOnlyList<ExportedSection>> ReadExportAsync(string userId, ExportKind kind, CancellationToken ct = default);
}
