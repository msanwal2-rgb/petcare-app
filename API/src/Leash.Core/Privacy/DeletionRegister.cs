using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Leash.Core.Privacy;

/// <summary>
/// One erased account in the register: the id, when its erasure started, the
/// job, and — only while the payment provider has still to forget the
/// customer — the provider's reference. <b>No email, name or anything else
/// about the person.</b>
/// </summary>
/// <param name="FinanceHold">
/// The account has finance records Leash keeps (D3). Its entry outlives the
/// backup window, reduced to the id, until those records go.
/// </param>
public sealed record ErasedAccount(
    string UserId, DateTimeOffset ErasedAt, string? JobId, string? ProviderRef, bool FinanceHold);

/// <summary>What the admin view shows of the register: sizes only.</summary>
public sealed record DeletionRegisterSummary(bool Enabled, int Entries, int FinanceHolds, int ProviderPending);

/// <summary>
/// <b>The deleted-accounts register</b> (GDPR_PLAN.md Phase 5): every account
/// whose erasure has started, kept <b>outside the main database</b> — so that
/// restoring the main database to an older point cannot also roll back the
/// list of who must not come back. The restore gate reads it at every start.
///
/// <para>Written by the erasure job only (its first step), read by the restore
/// gate and the admin view, expired by the retention job.</para>
/// </summary>
public interface IDeletionRegister
{
    /// <summary>False where no register is configured (Development, or <c>Privacy:Register:Provider=none</c>).</summary>
    bool Enabled { get; }

    /// <summary>Creates the register's one table if it is not there. Idempotent.</summary>
    Task EnsureSchemaAsync(CancellationToken ct = default);

    /// <summary>
    /// Adds the account, or — when its erasure is replayed after a restore —
    /// keeps the entry it already has (the first <c>erasedAt</c> stands).
    /// </summary>
    Task RecordAsync(ErasedAccount entry, CancellationToken ct = default);

    /// <summary>The provider has forgotten the customer: its reference is dropped.</summary>
    Task ClearProviderRefAsync(string userId, CancellationToken ct = default);

    /// <summary>The ids, in pages ordered by id, for the restore gate.</summary>
    Task<IReadOnlyList<string>> ListUserIdsAsync(string? after, int limit, CancellationToken ct = default);

    /// <summary>
    /// Entries erased before <paramref name="cutoff"/> are deleted, except
    /// those on a finance hold, which keep only the id and the date.
    /// Returns how many were deleted and how many reduced.
    /// </summary>
    Task<int> ExpireAsync(DateTimeOffset cutoff, CancellationToken ct = default);

    Task<DeletionRegisterSummary> SummaryAsync(CancellationToken ct = default);
}

/// <summary>The register in its own PostgreSQL database (<c>ConnectionStrings:Register</c>).</summary>
public sealed class PostgresDeletionRegister(string connectionString) : IDeletionRegister, IAsyncDisposable
{
    /// <summary>
    /// The register's whole schema. Created by the API at start (the gate runs
    /// first), so a deployment needs only an empty database and a login that
    /// owns it. Written out in <c>db/register.sql</c> as well.
    /// </summary>
    public const string Schema =
        """
        CREATE TABLE IF NOT EXISTS erased_accounts (
          "userId" text PRIMARY KEY,
          "erasedAt" timestamp with time zone NOT NULL,
          "jobId" text,
          "providerRef" text,
          "financeHold" boolean DEFAULT false NOT NULL
        );
        CREATE INDEX IF NOT EXISTS "erased_accounts_erasedAt_idx" ON erased_accounts ("erasedAt");
        """;

    private readonly NpgsqlDataSource _db = NpgsqlDataSource.Create(connectionString);

    public bool Enabled => true;

    public async Task EnsureSchemaAsync(CancellationToken ct = default)
    {
        await using var conn = await _db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(Schema, cancellationToken: ct));
    }

    public async Task RecordAsync(ErasedAccount entry, CancellationToken ct = default)
    {
        await using var conn = await _db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO erased_accounts ("userId", "erasedAt", "jobId", "providerRef", "financeHold")
            VALUES (@UserId, @ErasedAt, @JobId, @ProviderRef, @FinanceHold)
            ON CONFLICT ("userId") DO UPDATE SET
              "jobId" = COALESCE(erased_accounts."jobId", EXCLUDED."jobId"),
              "providerRef" = COALESCE(erased_accounts."providerRef", EXCLUDED."providerRef"),
              "financeHold" = erased_accounts."financeHold" OR EXCLUDED."financeHold"
            """, entry, cancellationToken: ct));
    }

    public async Task ClearProviderRefAsync(string userId, CancellationToken ct = default)
    {
        await using var conn = await _db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """UPDATE erased_accounts SET "providerRef" = NULL WHERE "userId" = @userId AND "providerRef" IS NOT NULL""",
            new { userId }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<string>> ListUserIdsAsync(string? after, int limit, CancellationToken ct = default)
    {
        await using var conn = await _db.OpenConnectionAsync(ct);
        var ids = await conn.QueryAsync<string>(new CommandDefinition(
            """
            SELECT "userId" FROM erased_accounts
            WHERE @after::text IS NULL OR "userId" > @after
            ORDER BY "userId" LIMIT @limit
            """, new { after, limit }, cancellationToken: ct));
        return ids.AsList();
    }

    public async Task<int> ExpireAsync(DateTimeOffset cutoff, CancellationToken ct = default)
    {
        await using var conn = await _db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var deleted = await conn.ExecuteAsync(new CommandDefinition(
            """DELETE FROM erased_accounts WHERE "erasedAt" < @cutoff AND NOT "financeHold" AND "providerRef" IS NULL""",
            new { cutoff }, tx, cancellationToken: ct));
        var reduced = await conn.ExecuteAsync(new CommandDefinition(
            """
            UPDATE erased_accounts SET "jobId" = NULL
            WHERE "erasedAt" < @cutoff AND "financeHold" AND "providerRef" IS NULL AND "jobId" IS NOT NULL
            """, new { cutoff }, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
        return deleted + reduced;
    }

    public async Task<DeletionRegisterSummary> SummaryAsync(CancellationToken ct = default)
    {
        await using var conn = await _db.OpenConnectionAsync(ct);
        var row = await conn.QuerySingleAsync<(long Entries, long Holds, long Pending)>(new CommandDefinition(
            """
            SELECT count(*), count(*) FILTER (WHERE "financeHold"), count(*) FILTER (WHERE "providerRef" IS NOT NULL)
            FROM erased_accounts
            """, cancellationToken: ct));
        return new DeletionRegisterSummary(true, (int)row.Entries, (int)row.Holds, (int)row.Pending);
    }

    public ValueTask DisposeAsync() => _db.DisposeAsync();
}

/// <summary>No register: every write is dropped and the restore gate has nothing to compare.</summary>
public sealed class NoDeletionRegister : IDeletionRegister
{
    public bool Enabled => false;
    public Task EnsureSchemaAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task RecordAsync(ErasedAccount entry, CancellationToken ct = default) => Task.CompletedTask;
    public Task ClearProviderRefAsync(string userId, CancellationToken ct = default) => Task.CompletedTask;
    public Task<IReadOnlyList<string>> ListUserIdsAsync(string? after, int limit, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<string>>([]);
    public Task<int> ExpireAsync(DateTimeOffset cutoff, CancellationToken ct = default) => Task.FromResult(0);
    public Task<DeletionRegisterSummary> SummaryAsync(CancellationToken ct = default)
        => Task.FromResult(new DeletionRegisterSummary(false, 0, 0, 0));
}

/// <summary>
/// Which register runs, decided like the mailer (<c>EmailSetup</c>):
///
/// <list type="bullet">
/// <item><c>ConnectionStrings:Register</c> set — the register in that database.
/// It must not be the main database: a restore of one would roll back both.</item>
/// <item>Unset, in Development — none, and the gate says so at start.</item>
/// <item>Unset anywhere else — <b>the API refuses to start</b>, unless
/// <c>Privacy:Register:Provider=none</c> says to run without one (a review
/// server with no real people's data).</item>
/// </list>
/// </summary>
public static class RegisterSetup
{
    public const string Postgres = "postgres";
    public const string None = "none";

    public static IServiceCollection AddDeletionRegister(
        this IServiceCollection services, IConfiguration config, string environmentName)
    {
        if (Choose(config, environmentName) == Postgres)
        {
            var connectionString = config.GetConnectionString("Register")!;
            services.AddSingleton<IDeletionRegister>(_ => new PostgresDeletionRegister(connectionString));
        }
        else
        {
            services.AddSingleton<IDeletionRegister, NoDeletionRegister>();
        }

        return services;
    }

    public static string Choose(IConfiguration config, string environmentName)
    {
        var provider = (config["Privacy:Register:Provider"] ?? "").Trim().ToLowerInvariant();
        var connection = config.GetConnectionString("Register");
        var configured = !string.IsNullOrWhiteSpace(connection);

        if (provider == None) return None;
        if (provider is not ("" or Postgres))
            throw new InvalidOperationException(
                $"Unknown Privacy:Register:Provider \"{provider}\". Use \"{Postgres}\" or \"{None}\".");

        if (configured)
        {
            if (SameDatabase(connection!, config.GetConnectionString("Default")))
                throw new InvalidOperationException(
                    "ConnectionStrings:Register points at the main database. The deleted-accounts register " +
                    "must live in a database of its own, so restoring the main one cannot roll it back.");
            return Postgres;
        }

        if (provider == "" && environmentName == Environments.Development) return None;

        throw new InvalidOperationException(
            "ConnectionStrings:Register is not set. Outside Development the API will not start without the " +
            "deleted-accounts register (GDPR_PLAN.md Phase 5): without it, restoring a backup could bring " +
            "erased accounts back. Point it at a small database of its own, or set " +
            "Privacy:Register:Provider=none on a server that holds no real people's data.");
    }

    private static bool SameDatabase(string register, string? main)
    {
        if (string.IsNullOrWhiteSpace(main)) return false;
        var a = new NpgsqlConnectionStringBuilder(register);
        var b = new NpgsqlConnectionStringBuilder(main);
        return string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase)
            && a.Port == b.Port
            && string.Equals(a.Database, b.Database, StringComparison.Ordinal);
    }
}
