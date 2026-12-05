using System.Diagnostics;
using System.Net;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Enums;
using Leash.Core.Services.Interfaces;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// <b>The restore drill</b> (GDPR_PLAN.md Phase 5), end to end with the real
/// tools: back the database up with <c>pg_dump</c>, erase an account, restore
/// the backup into a scratch database with <c>pg_restore</c>, and boot the
/// API on it. It must refuse to start; the operator's reconcile erases the
/// account again; then it starts.
///
/// <para>Needs <c>pg_dump</c> and <c>pg_restore</c>: <c>LEASH_PG_BIN</c>, the
/// <c>PATH</c>, or the newest <c>C:\Program Files\PostgreSQL\*\bin</c>. The
/// staging drill (the runbook in deploy/README.md) is the same steps on the
/// real backup system, once there is one (U1).</para>
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class RestoreDrillTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string Drilled = "ud";

    public Task InitializeAsync() => db.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task A_restored_backup_cannot_bring_an_erased_account_back()
    {
        var tools = PgTools.Find();
        var main = new NpgsqlConnectionStringBuilder(db.ConnectionString);
        var scratchName = $"{main.Database}_drill_{Guid.NewGuid():N}"[..48];
        var scratch = new NpgsqlConnectionStringBuilder(db.ConnectionString) { Database = scratchName }.ConnectionString;
        var backup = Path.Combine(Path.GetTempPath(), $"leash-drill-{Guid.NewGuid():N}.dump");

        try
        {
            // A plain account with nothing under way.
            await using (var conn = new NpgsqlConnection(db.ConnectionString))
                await conn.ExecuteAsync(
                    """
                    INSERT INTO users
                    SELECT (jsonb_populate_record(NULL::users, to_jsonb(u) || jsonb_build_object(
                      'id', @id, 'email', 'drill@example.com', 'name', 'Dana Drill', 'googleId', NULL, 'stripeCustomerId', NULL))).*
                    FROM users u WHERE id = 'u1'
                    """, new { id = Drilled });

            // 1. The nightly backup.
            await tools.RunAsync("pg_dump", main, "--format=custom", "--no-owner", "--file", backup, main.Database!);

            // 2. The person is erased after it was taken.
            await using (var core = new CoreHost(db.ConnectionString))
            {
                var erased = await core.Get<IErasureService>().EraseBySystemAsync(Drilled, ErasureSources.Retention);
                var job = await core.Get<IErasureRunner>().RunNowAsync(erased.JobId!);
                Assert.Equal(ErasureJobStatuses.Completed, job!.Status);
            }

            // 3. The backup is restored, somewhere else.
            await using (var admin = new NpgsqlConnection(db.ConnectionString))
                await admin.ExecuteAsync($"CREATE DATABASE \"{scratchName}\"");
            await tools.RunAsync("pg_restore", main, "--no-owner", "--exit-on-error", "--dbname", scratchName, backup);

            await using (var conn = new NpgsqlConnection(scratch))
                Assert.Equal("active", await conn.QuerySingleAsync<string>("SELECT status FROM users WHERE id = @id", new { id = Drilled }));

            // 4. The API refuses to start on it, and says what to run.
            await using (var app = new LeashApp(scratch, registerConnectionString: db.RegisterConnectionString))
            {
                var refused = Record.Exception(() => app.CreateClient());
                Assert.NotNull(refused);
                Assert.Contains("--reconcile-restore", refused.ToString());
            }

            // 5. The operator reconciles: the erasure is replayed.
            await using (var core = new CoreHost(scratch, settings: new Dictionary<string, string?>
            {
                ["ConnectionStrings:Register"] = db.RegisterConnectionString,
            }))
            {
                var result = await core.Get<IRestoreGate>().ReconcileAsync();
                Assert.Equal((1, 1, 0), (result.Found, result.Replayed, result.StillReturned.Count));
            }

            await using (var conn = new NpgsqlConnection(scratch))
            {
                var row = await conn.QuerySingleAsync<(string Status, string Email, string Name)>(
                    "SELECT status, email, name FROM users WHERE id = @id", new { id = Drilled });
                Assert.Equal("deleted", row.Status);
                Assert.NotEqual("drill@example.com", row.Email);
                Assert.NotEqual("Dana Drill", row.Name);
            }

            // 6. Now it starts.
            await using (var app = new LeashApp(scratch, registerConnectionString: db.RegisterConnectionString))
            {
                var health = await app.CreateClient().GetAsync("/health");
                Assert.Equal(HttpStatusCode.OK, health.StatusCode);
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using (var admin = new NpgsqlConnection(db.ConnectionString))
                await admin.ExecuteAsync($"DROP DATABASE IF EXISTS \"{scratchName}\" WITH (FORCE)");
            if (File.Exists(backup)) File.Delete(backup);

            // LeashApp's settings are process-wide: point them back at the test database.
            Environment.SetEnvironmentVariable("ConnectionStrings__Default", db.ConnectionString);
            Environment.SetEnvironmentVariable("ConnectionStrings__Register", db.RegisterConnectionString);
        }
    }
}

/// <summary>Where <c>pg_dump</c> and <c>pg_restore</c> are, and running them against a connection string's server.</summary>
internal sealed class PgTools(string bin)
{
    public static PgTools Find()
    {
        var exe = OperatingSystem.IsWindows() ? ".exe" : "";
        IEnumerable<string> Candidates()
        {
            if (Environment.GetEnvironmentVariable("LEASH_PG_BIN") is { Length: > 0 } configured) yield return configured;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)) yield return dir;
            var programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL");
            if (Directory.Exists(programs))
                foreach (var dir in Directory.GetDirectories(programs).OrderByDescending(d => int.TryParse(Path.GetFileName(d), out var v) ? v : 0))
                    yield return Path.Combine(dir, "bin");
        }

        var found = Candidates().FirstOrDefault(d => d.Length > 0 && File.Exists(Path.Combine(d, "pg_dump" + exe)) && File.Exists(Path.Combine(d, "pg_restore" + exe)));
        return found is null
            ? throw new InvalidOperationException(
                "The restore drill needs pg_dump and pg_restore. Put PostgreSQL's bin folder on PATH or set LEASH_PG_BIN.")
            : new PgTools(found);
    }

    public async Task RunAsync(string tool, NpgsqlConnectionStringBuilder server, params string[] args)
    {
        var start = new ProcessStartInfo(Path.Combine(bin, tool))
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("--host");
        start.ArgumentList.Add(server.Host!);
        start.ArgumentList.Add("--port");
        start.ArgumentList.Add(server.Port.ToString());
        start.ArgumentList.Add("--username");
        start.ArgumentList.Add(server.Username!);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        start.Environment["PGPASSWORD"] = server.Password;

        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidOperationException($"{tool} failed ({process.ExitCode}): {await stderr}");
    }
}
