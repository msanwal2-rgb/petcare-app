using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;

namespace Leash.Api.Tests;

/// <summary>
/// The telemetry maintenance job (STATUS §3-MON, Phase 0): it creates the day
/// partitions of <c>api_requests</c> and the month partitions of
/// <c>activity_events</c> ahead of time, drops request days once they are
/// wholly past retention, and trims the unpartitioned log tables.
///
/// Every test runs at its own far-off "now". Respawn empties tables between
/// tests but does not drop them, so a partition one test creates survives into
/// the next — distinct years keep each test's partitions out of the others'
/// way, and the assertions check for the partitions a test cares about rather
/// than counting all of them.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class TelemetryMaintenanceTests(DatabaseFixture db) : IAsyncLifetime
{
    private CoreHost _core = null!;
    private ITelemetryMaintenance _maintenance = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _core = new CoreHost(db.ConnectionString);
        _maintenance = _core.Get<ITelemetryMaintenance>();
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

    private static DateTimeOffset At(string iso) => DateTimeOffset.Parse(iso);

    private async Task<string[]> PartitionsOf(string parent)
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        return (await conn.QueryAsync<string>(
            """
            SELECT c.relname FROM pg_inherits i
            JOIN pg_class c ON c.oid = i.inhrelid
            WHERE i.inhparent = ('public.' || @parent)::regclass
            ORDER BY 1
            """, new { parent })).ToArray();
    }

    private async Task<long> InsertActivityAsync(DateTimeOffset at)
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        return await conn.ExecuteScalarAsync<long>(
            """
            INSERT INTO activity_events ("occurredAt", "actorRole", action, category, summary)
            VALUES (@at, 'system', 'test.event', 'test', 'a test row') RETURNING id
            """, new { at });
    }

    private async Task<long> InsertRequestAsync(DateTimeOffset at)
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        return await conn.ExecuteScalarAsync<long>(
            """
            INSERT INTO api_requests ("occurredAt", method, path, status, "durationMs")
            VALUES (@at, 'GET', '/api/v1/test', 200, 4) RETURNING id
            """, new { at });
    }

    private async Task<string> TableHoldingAsync(string table, long id)
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        return await conn.ExecuteScalarAsync<string>(
            $"SELECT tableoid::regclass::text FROM {table} WHERE id = @id", new { id }) ?? "";
    }

    private async Task CreatePartitionAsync(TelemetryPartition partition, string parent)
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        await conn.ExecuteAsync(
            "SELECT leash_ensure_partition(@parent, @name, @from, @to)",
            new { parent, name = partition.Name, from = partition.From, to = partition.To });
    }

    [Fact]
    public async Task Creates_request_days_and_activity_months_ahead_and_only_once()
    {
        // 2032 is a leap year: "three days ahead" of the 27th runs through the 29th.
        var now = At("2032-02-27T15:00:00Z");

        var first = await _maintenance.RunAsync(now, CancellationToken.None);

        Assert.False(first.Skipped);
        var days = await PartitionsOf("api_requests");
        foreach (var day in new[] { "20320226", "20320227", "20320228", "20320229", "20320301" })
            Assert.Contains($"api_requests_p{day}", days);
        Assert.DoesNotContain("api_requests_p20320302", days);

        var months = await PartitionsOf("activity_events");
        foreach (var month in new[] { "203202", "203203", "203204" })
            Assert.Contains($"activity_events_p{month}", months);
        Assert.DoesNotContain("activity_events_p203205", months);

        var second = await _maintenance.RunAsync(now, CancellationToken.None);
        Assert.Empty(second.Created);
    }

    [Fact]
    public async Task Partitions_cover_whole_utc_days_and_months()
    {
        await _maintenance.RunAsync(At("2033-06-10T08:00:00Z"), CancellationToken.None);

        // The first and last millisecond of the day, and the month, in UTC.
        Assert.Equal("api_requests_p20330610",
            await TableHoldingAsync("api_requests", await InsertRequestAsync(At("2033-06-10T00:00:00Z"))));
        Assert.Equal("api_requests_p20330610",
            await TableHoldingAsync("api_requests", await InsertRequestAsync(At("2033-06-10T23:59:59.999Z"))));
        Assert.Equal("api_requests_p20330611",
            await TableHoldingAsync("api_requests", await InsertRequestAsync(At("2033-06-11T00:00:00Z"))));

        Assert.Equal("activity_events_p203306",
            await TableHoldingAsync("activity_events", await InsertActivityAsync(At("2033-06-30T23:59:59.999Z"))));
        Assert.Equal("activity_events_p203307",
            await TableHoldingAsync("activity_events", await InsertActivityAsync(At("2033-07-01T00:00:00Z"))));
    }

    [Fact]
    public async Task Rows_waiting_in_the_default_partition_move_into_the_new_one()
    {
        // Written before any partition for their dates exists — the job was
        // down — so they land in the default partitions rather than failing.
        var activity = await InsertActivityAsync(At("2034-09-15T10:00:00Z"));
        var request = await InsertRequestAsync(At("2034-09-02T10:00:00Z"));
        Assert.Equal("activity_events_default", await TableHoldingAsync("activity_events", activity));
        Assert.Equal("api_requests_default", await TableHoldingAsync("api_requests", request));

        var report = await _maintenance.RunAsync(At("2034-09-01T12:00:00Z"), CancellationToken.None);

        Assert.Contains("activity_events_p203409", report.Created);
        Assert.Contains("api_requests_p20340902", report.Created);

        // Same rows, same ids, now in their partitions.
        Assert.Equal("activity_events_p203409", await TableHoldingAsync("activity_events", activity));
        Assert.Equal("api_requests_p20340902", await TableHoldingAsync("api_requests", request));

        // And the identity carries on past the moved rows.
        Assert.True(await InsertActivityAsync(At("2034-09-16T10:00:00Z")) > activity);
    }

    [Fact]
    public async Task Request_days_wholly_past_retention_are_dropped_and_nothing_else_is()
    {
        var now = At("2035-05-31T12:00:00Z");        // retention cut-off: 2035-05-01T12:00Z

        await CreatePartitionAsync(TelemetryPartitions.RequestDay(new DateOnly(2035, 4, 30)), "api_requests");
        await CreatePartitionAsync(TelemetryPartitions.RequestDay(new DateOnly(2035, 5, 1)), "api_requests");
        await CreatePartitionAsync(TelemetryPartitions.ActivityMonth(2034, 1), "activity_events");

        // A partition the job did not name is never its to drop.
        await using (var conn = await db.DataSource.OpenConnectionAsync())
            await conn.ExecuteAsync(
                """
                CREATE TABLE IF NOT EXISTS api_requests_archive PARTITION OF api_requests
                FOR VALUES FROM ('2001-01-01T00:00:00Z') TO ('2001-02-01T00:00:00Z')
                """);

        try
        {
            var report = await _maintenance.RunAsync(now, CancellationToken.None);

            Assert.Contains("api_requests_p20350430", report.Dropped);   // ended at the cut-off's midnight
            Assert.DoesNotContain("api_requests_p20350501", report.Dropped);   // straddles it — kept

            var days = await PartitionsOf("api_requests");
            Assert.DoesNotContain("api_requests_p20350430", days);
            Assert.Contains("api_requests_p20350501", days);
            Assert.Contains("api_requests_archive", days);
            Assert.Contains("api_requests_default", days);

            // Activity is kept indefinitely.
            var months = await PartitionsOf("activity_events");
            Assert.Contains("activity_events_p203401", months);
            Assert.Contains("activity_events_default", months);
        }
        finally
        {
            await using var conn = await db.DataSource.OpenConnectionAsync();
            await conn.ExecuteAsync("DROP TABLE IF EXISTS api_requests_archive");
        }
    }

    [Fact]
    public async Task Retention_trims_errors_hourly_stats_and_stray_requests_but_never_activity()
    {
        var now = At("2036-07-01T00:00:00Z");

        await using (var conn = await db.DataSource.OpenConnectionAsync())
        {
            await conn.ExecuteAsync(
                """
                INSERT INTO error_events (fingerprint, "occurredAt", origin, message) VALUES
                  ('fp-old', @old, 'server', 'old'), ('fp-new', @recent, 'server', 'recent');

                INSERT INTO error_groups (fingerprint, origin, title, "firstSeenAt", "lastSeenAt") VALUES
                  ('fp-old', 'server', 'old', @old, @old), ('fp-new', 'server', 'recent', @recent, @recent);

                INSERT INTO api_stats_hourly (hour, "routeTemplate", method, "statusClass", source, count) VALUES
                  (@statsOld, '/api/v1/pets', 'GET', 2, 'web', 5),
                  (@statsKept, '/api/v1/pets', 'GET', 2, 'web', 7);
                """,
                new
                {
                    old = now.AddDays(-91),
                    recent = now.AddDays(-89),
                    statsOld = now.AddMonths(-13).AddDays(-1),
                    statsKept = now.AddMonths(-12),
                });
        }

        // No partition exists for these days, so both sit in the default one.
        var strayOld = await InsertRequestAsync(now.AddDays(-40));
        var strayRecent = await InsertRequestAsync(now.AddDays(-5));
        var ancientActivity = await InsertActivityAsync(now.AddYears(-5));

        var report = await _maintenance.RunAsync(now, CancellationToken.None);

        Assert.Equal(1, report.ErrorEventsDeleted);
        Assert.Equal(1, report.ErrorGroupsDeleted);
        Assert.Equal(1, report.HourlyStatsDeleted);
        Assert.Equal(1, report.StrayRequestsDeleted);

        await using var check = await db.DataSource.OpenConnectionAsync();
        Assert.Equal(["fp-new"], await check.QueryAsync<string>("SELECT fingerprint FROM error_events"));
        Assert.Equal(["fp-new"], await check.QueryAsync<string>("SELECT fingerprint FROM error_groups"));
        Assert.Equal([7L], await check.QueryAsync<long>("SELECT count FROM api_stats_hourly"));
        Assert.Equal([strayRecent], await check.QueryAsync<long>("SELECT id FROM api_requests"));
        Assert.NotEqual(strayOld, strayRecent);
        Assert.Equal([ancientActivity], await check.QueryAsync<long>("SELECT id FROM activity_events"));
    }

    [Fact]
    public async Task Retention_follows_configuration()
    {
        await using var core = new CoreHost(db.ConnectionString, settings: new Dictionary<string, string?>
        {
            ["Telemetry:Retention:ApiRequestDays"] = "7",
        });
        var maintenance = core.Get<ITelemetryMaintenance>();
        var now = At("2038-03-20T12:00:00Z");

        await CreatePartitionAsync(TelemetryPartitions.RequestDay(new DateOnly(2038, 3, 12)), "api_requests");
        await CreatePartitionAsync(TelemetryPartitions.RequestDay(new DateOnly(2038, 3, 14)), "api_requests");

        var report = await maintenance.RunAsync(now, CancellationToken.None);

        Assert.Contains("api_requests_p20380312", report.Dropped);
        Assert.DoesNotContain("api_requests_p20380314", report.Dropped);
    }

    [Fact]
    public async Task Two_runs_at_once_create_each_partition_once_and_neither_fails()
    {
        var now = At("2037-03-03T09:00:00Z");

        var reports = await Task.WhenAll(
            _maintenance.RunAsync(now, CancellationToken.None),
            _maintenance.RunAsync(now, CancellationToken.None));

        var created = reports.SelectMany(r => r.Created).ToList();
        Assert.Equal(created.Count, created.Distinct().Count());
        Assert.Contains("api_requests_p20370303", await PartitionsOf("api_requests"));
        Assert.Contains("activity_events_p203703", await PartitionsOf("activity_events"));
    }

    [Fact]
    public async Task Duration_histograms_add_element_by_element()
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();

        var padded = await conn.ExecuteScalarAsync<long[]>("SELECT leash_add_counts('{1,2}', '{3,4,5}')");
        var empty = await conn.ExecuteScalarAsync<long[]>("SELECT leash_add_counts('{0,0}', '{}')");

        Assert.Equal(new long[] { 4, 6, 5 }, padded);
        Assert.Equal(new long[] { 0, 0 }, empty);
    }
}
