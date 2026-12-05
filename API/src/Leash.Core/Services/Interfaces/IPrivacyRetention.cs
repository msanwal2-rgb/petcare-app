using Leash.Core.Models.Dtos;

namespace Leash.Core.Services.Interfaces;

/// <summary>
/// The retention job (GDPR_PLAN.md Phase 5) and its admin view. Run by
/// <c>Leash.Api/Jobs/PrivacyRetentionWorker</c> every 6 hours.
/// </summary>
public interface IPrivacyRetention
{
    /// <summary>Every rule, once. Skipped (and says so) while another instance holds the lock.</summary>
    Task<RetentionReport> RunAsync(DateTimeOffset now, CancellationToken ct = default);

    /// <summary>The rules, the latest runs, the register's size and any accounts a restore brought back. Privacy role.</summary>
    Task<(RetentionOverviewDto? Overview, AdminRefusal? Refusal)> OverviewAsync(string callerId, CancellationToken ct = default);
}

/// <summary>
/// <b>The restore gate</b> (GDPR_PLAN.md Phase 5). A restored backup can hold
/// accounts that were erased after it was taken. The gate compares the main
/// database with the deleted-accounts register, which lives outside it: any
/// account on the register that is back — not deleted, and no erasure under
/// way — means the database was restored and not yet reconciled.
///
/// <para>The API checks at every start and <b>refuses to start</b> while any
/// is back; an operator runs <c>dotnet Leash.Api.dll --reconcile-restore</c>,
/// which replays the Phase 3 erasure for each, and then starts the API.</para>
/// </summary>
public interface IRestoreGate
{
    /// <summary>Which accounts on the register are back. Creates the register's table on first use.</summary>
    Task<RestoreCheck> CheckAsync(CancellationToken ct = default);

    /// <summary>Erases every account that is back again, through the Phase 3 job, then checks again.</summary>
    Task<RestoreReconciliation> ReconcileAsync(CancellationToken ct = default);
}
