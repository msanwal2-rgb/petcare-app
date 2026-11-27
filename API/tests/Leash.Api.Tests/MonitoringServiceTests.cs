using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Dtos;
using Leash.Core.Services;
using Leash.Core.Services.Interfaces;

namespace Leash.Api.Tests;

/// <summary>
/// The admin monitoring reads (STATUS §3-MON, Phase 1): the request log, the
/// API series behind the success and failure charts, and the per-route table —
/// plus the bounded queue the request log is written through.
///
/// Everything here is <b>admin only</b> (owner, 2026-11-28): not the other
/// staff roles, not customers. Rows are written straight into the tables at
/// fixed dates in 2030, so nothing depends on today.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class MonitoringServiceTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string Maya = "u1";       // customer
    private const string Rosa = "u21";      // ops
    private const string Priya = "u22";     // admin
    private const string Tom = "u23";       // support + finance

    private static readonly DateTimeOffset Now = At("2030-04-10T12:00:00Z");

    private CoreHost _core = null!;
    private IMonitoringService _monitoring = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _core = new CoreHost(db.ConnectionString);
        _monitoring = _core.Get<IMonitoringService>();
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

    private static DateTimeOffset At(string iso) => DateTimeOffset.Parse(iso);

    private async Task<long> RequestAsync(
        string at, int status = 200, string method = "GET", string route = "/api/v1/pets",
        string? path = null, string? user = null, string? ip = null, string source = "web", int ms = 20)
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        return await conn.ExecuteScalarAsync<long>(
            """
            INSERT INTO api_requests ("occurredAt", method, "routeTemplate", path, status, "durationMs", "userId", ip, source)
            VALUES (@at, @method, @route, @path, @status, @ms, @user, CAST(@ip AS inet), @source)
            RETURNING id
            """,
            new { at = At(at), method, route, path = path ?? route, status, ms, user, ip, source });
    }

    private async Task StatsAsync(
        string hour, int statusClass, long count, string route = "/api/v1/pets", string method = "GET",
        string source = "web", int bucket = 2, int maxMs = 40)
    {
        var buckets = new long[10];
        buckets[bucket] = count;
        await using var conn = await db.DataSource.OpenConnectionAsync();
        await conn.ExecuteAsync(
            """
            INSERT INTO api_stats_hourly (hour, "routeTemplate", method, "statusClass", source, count,
                                          "durationMsSum", "durationMsMax", "durationBuckets")
            VALUES (@hour, @route, @method, @statusClass, @source, @count, @sum, @maxMs, @buckets)
            """,
            new { hour = At(hour), route, method, statusClass, source, count, sum = count * 20, maxMs, buckets });
    }

    private static ApiRequestQuery Window(string from, string to) => new() { From = At(from), To = At(to) };

    // ── Who may read ─────────────────────────────────────────────────────

    [Theory]
    [InlineData(Maya)]
    [InlineData(Rosa)]
    [InlineData(Tom)]
    public async Task Only_admins_read_the_monitoring_logs(string caller)
    {
        var (page, refusal) = await _monitoring.ListRequestsAsync(caller, new ApiRequestQuery(), Now);
        var (series, seriesRefusal) = await _monitoring.ApiSeriesAsync(caller, new ApiStatsQuery(), Now);
        var (routes, routesRefusal) = await _monitoring.ApiRoutesAsync(caller, new ApiStatsQuery(), Now);

        Assert.Null(page);
        Assert.Null(series);
        Assert.Null(routes);
        foreach (var r in new[] { refusal, seriesRefusal, routesRefusal })
        {
            Assert.Equal(AdminFailure.NotStaff, r!.Kind);
            Assert.Contains("\"admin\"", r.Message);
        }
    }

    [Fact]
    public async Task An_admin_reads_them()
    {
        Assert.Null((await _monitoring.ListRequestsAsync(Priya, new ApiRequestQuery(), Now)).Refusal);
        Assert.Null((await _monitoring.ApiSeriesAsync(Priya, new ApiStatsQuery(), Now)).Refusal);
        Assert.Null((await _monitoring.ApiRoutesAsync(Priya, new ApiStatsQuery(), Now)).Refusal);
    }

    // ── The request log ──────────────────────────────────────────────────

    [Fact]
    public async Task Requests_list_newest_first_and_page_without_gaps_or_repeats()
    {
        // Three share one millisecond: the id breaks the tie.
        var ids = new List<long>
        {
            await RequestAsync("2030-04-10T08:00:00Z"),
            await RequestAsync("2030-04-10T09:00:00Z"),
            await RequestAsync("2030-04-10T09:30:00Z"),
            await RequestAsync("2030-04-10T09:30:00Z"),
            await RequestAsync("2030-04-10T09:30:00Z"),
            await RequestAsync("2030-04-10T10:00:00Z"),
            await RequestAsync("2030-04-10T11:00:00Z"),
        };
        var expected = new[] { ids[6], ids[5], ids[4], ids[3], ids[2], ids[1], ids[0] };

        var seen = new List<long>();
        string? cursor = null;
        do
        {
            var query = Window("2030-04-10T00:00:00Z", "2030-04-11T00:00:00Z");
            query.Limit = 2;
            query.Cursor = cursor;
            var (page, _) = await _monitoring.ListRequestsAsync(Priya, query, Now);

            Assert.Equal(7, page!.Total);
            Assert.False(page.TotalCapped);
            seen.AddRange(page.Items.Select(i => i.Id));
            cursor = page.NextCursor;
        } while (cursor is not null);

        Assert.Equal(expected, seen);
    }

    [Fact]
    public async Task Requests_filter_by_each_field_and_stay_inside_the_window()
    {
        var plain = await RequestAsync("2030-04-10T09:00:00Z");
        var missing = await RequestAsync("2030-04-10T09:01:00Z", status: 404);
        var broken = await RequestAsync("2030-04-10T09:02:00Z", status: 503, ms: 2_400);
        var posted = await RequestAsync("2030-04-10T09:03:00Z", method: "POST", route: "/api/v1/bookings");
        var mayas = await RequestAsync("2030-04-10T09:04:00Z", user: Maya, ip: "198.51.100.7");
        var phone = await RequestAsync("2030-04-10T09:05:00Z", source: "ios");
        await RequestAsync("2030-04-09T09:00:00Z");      // the day before: outside

        async Task<long[]> Ids(Action<ApiRequestQuery> filter)
        {
            var query = Window("2030-04-10T00:00:00Z", "2030-04-11T00:00:00Z");
            filter(query);
            var (page, _) = await _monitoring.ListRequestsAsync(Priya, query, Now);
            return [.. page!.Items.Select(i => i.Id).Order()];
        }

        Assert.Equal(new[] { plain, missing, broken, posted, mayas, phone }, await Ids(_ => { }));
        Assert.Equal(new[] { missing }, await Ids(q => q.Status = 404));
        Assert.Equal(new[] { broken }, await Ids(q => q.StatusClass = 5));
        Assert.Equal(new[] { missing, broken }, await Ids(q => q.Failed = true));
        Assert.Equal(new[] { posted }, await Ids(q => q.Method = "POST"));
        Assert.Equal(new[] { posted }, await Ids(q => q.Route = "/api/v1/bookings"));
        Assert.Equal(new[] { mayas }, await Ids(q => q.UserId = Maya));
        Assert.Equal(new[] { mayas }, await Ids(q => q.Ip = "198.51.100.7"));
        Assert.Equal(new[] { phone }, await Ids(q => q.Source = "ios"));
        Assert.Equal(new[] { broken }, await Ids(q => q.MinDurationMs = 1_000));
    }

    [Fact]
    public async Task A_request_carries_who_made_it()
    {
        await RequestAsync("2030-04-10T09:00:00Z", user: Maya, ip: "198.51.100.7");
        await RequestAsync("2030-04-10T09:01:00Z");

        var (page, _) = await _monitoring.ListRequestsAsync(
            Priya, Window("2030-04-10T00:00:00Z", "2030-04-11T00:00:00Z"), Now);

        var signedIn = page!.Items.Single(i => i.User is not null);
        Assert.Equal(Maya, signedIn.User!.Id);
        Assert.Equal("maya.chen@example.com", signedIn.User.Email);
        Assert.Equal("198.51.100.7", signedIn.Ip);
        Assert.Null(page.Items.Single(i => i.User is null).Ip);
    }

    [Fact]
    public async Task Without_a_window_the_list_reads_the_last_day()
    {
        var recent = await RequestAsync("2030-04-10T10:00:00Z");     // two hours before Now
        await RequestAsync("2030-04-09T06:00:00Z");                  // thirty hours before

        var (page, _) = await _monitoring.ListRequestsAsync(Priya, new ApiRequestQuery(), Now);

        Assert.Equal(new[] { recent }, page!.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task The_total_stops_counting_at_ten_thousand()
    {
        await using (var conn = await db.DataSource.OpenConnectionAsync())
            await conn.ExecuteAsync(
                """
                INSERT INTO api_requests ("occurredAt", method, "routeTemplate", path, status, "durationMs", source)
                SELECT '2030-04-10T09:00:00Z'::timestamptz + make_interval(secs => g), 'GET', '/api/v1/pets', '/api/v1/pets', 200, 5, 'web'
                FROM generate_series(1, 10005) g
                """);

        var (page, _) = await _monitoring.ListRequestsAsync(
            Priya, Window("2030-04-10T00:00:00Z", "2030-04-11T00:00:00Z"), Now);

        Assert.Equal(10_000, page!.Total);
        Assert.True(page.TotalCapped);
        Assert.Equal(50, page.Items.Length);
        Assert.NotNull(page.NextCursor);
    }

    // ── The API series ───────────────────────────────────────────────────

    [Theory]
    [InlineData("2030-04-10T11:00:00Z", "5m", 12)]
    [InlineData("2030-04-10T06:00:00Z", "5m", 72)]
    [InlineData("2030-04-09T12:00:00Z", "1h", 24)]
    [InlineData("2030-04-03T12:00:00Z", "1h", 168)]
    [InlineData("2030-03-11T12:00:00Z", "1d", 31)]   // whole UTC days: the part-days at both ends included
    public async Task The_span_chooses_the_bucket(string from, string bucket, int points)
    {
        var (series, _) = await _monitoring.ApiSeriesAsync(
            Priya, new ApiStatsQuery { From = At(from), To = Now }, Now);

        Assert.Equal(bucket, series!.Bucket);
        Assert.Equal(points, series.Points.Length);
    }

    [Fact]
    public async Task Hourly_points_split_success_from_failure_and_fill_quiet_hours()
    {
        await StatsAsync("2030-04-10T05:00:00Z", 2, 10);
        await StatsAsync("2030-04-10T05:00:00Z", 3, 2);
        await StatsAsync("2030-04-10T05:00:00Z", 4, 3);
        await StatsAsync("2030-04-10T05:00:00Z", 5, 1, bucket: 7, maxMs: 3_100);
        await StatsAsync("2030-04-10T07:00:00Z", 2, 5);
        await StatsAsync("2030-04-09T12:00:00Z", 2, 4);              // the period before

        var (series, _) = await _monitoring.ApiSeriesAsync(Priya, new ApiStatsQuery
        {
            From = At("2030-04-10T00:00:00Z"),
            To = At("2030-04-11T00:00:00Z"),
        }, Now);

        Assert.Equal(24, series!.Points.Length);
        var five = series.Points[5];
        Assert.Equal(At("2030-04-10T05:00:00Z"), five.At);
        Assert.Equal(12, five.Ok);                 // 2xx and 3xx
        Assert.Equal(3, five.ClientErrors);
        Assert.Equal(1, five.ServerErrors);
        Assert.Equal(16, five.Total);
        Assert.Equal(0, series.Points[6].Total);   // a quiet hour is a zero, not a gap

        Assert.Equal(21, series.Summary.Requests);
        Assert.Equal(17, series.Summary.Ok);
        Assert.Equal(17.0 / 21, series.Summary.SuccessRate!.Value, 6);
        Assert.Equal(4, series.Previous.Requests);
    }

    [Fact]
    public async Task Five_minute_points_read_the_raw_requests()
    {
        await RequestAsync("2030-04-10T10:02:00Z", ms: 20);
        await RequestAsync("2030-04-10T10:02:30Z", ms: 30);
        await RequestAsync("2030-04-10T10:03:00Z", status: 503, ms: 900);
        await RequestAsync("2030-04-10T10:17:00Z", status: 404, ms: 15);
        await RequestAsync("2030-04-10T11:30:00Z");                   // after the window

        var (series, _) = await _monitoring.ApiSeriesAsync(Priya, new ApiStatsQuery
        {
            From = At("2030-04-10T10:00:00Z"),
            To = At("2030-04-10T11:00:00Z"),
        }, Now);

        Assert.Equal("5m", series!.Bucket);
        Assert.Equal(2, series.Points[0].Ok);
        Assert.Equal(1, series.Points[0].ServerErrors);
        Assert.Equal(1000, series.Points[0].P95Ms);       // 900 ms falls in the "up to 1 s" bucket
        Assert.Equal(1, series.Points[3].ClientErrors);
        Assert.Equal(4, series.Summary.Requests);
    }

    [Fact]
    public async Task The_source_filter_applies_to_the_series_and_the_routes()
    {
        await StatsAsync("2030-04-10T05:00:00Z", 2, 10, source: "web");
        await StatsAsync("2030-04-10T05:00:00Z", 2, 3, source: "ios");

        var query = new ApiStatsQuery { From = At("2030-04-10T00:00:00Z"), To = At("2030-04-11T00:00:00Z"), Source = "ios" };
        var (series, _) = await _monitoring.ApiSeriesAsync(Priya, query, Now);
        var (routes, _) = await _monitoring.ApiRoutesAsync(Priya, query, Now);

        Assert.Equal(3, series!.Summary.Requests);
        Assert.Equal(3, routes!.Items.Single().Requests);
    }

    // ── Routes ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Routes_rank_by_traffic_with_their_failures_and_latency()
    {
        await StatsAsync("2030-04-10T05:00:00Z", 2, 50, route: "/api/v1/pets");
        await StatsAsync("2030-04-10T06:00:00Z", 5, 5, route: "/api/v1/pets", bucket: 7, maxMs: 3_000);
        await StatsAsync("2030-04-10T05:00:00Z", 2, 20, route: "/api/v1/bookings", method: "POST");
        await StatsAsync("2030-04-10T05:00:00Z", 4, 10, route: "/api/v1/bookings", method: "POST");
        await StatsAsync("2030-04-10T05:00:00Z", 2, 5, route: "/api/v1/config");

        var (routes, _) = await _monitoring.ApiRoutesAsync(Priya, new ApiStatsQuery
        {
            From = At("2030-04-10T00:00:00Z"),
            To = At("2030-04-11T00:00:00Z"),
        }, Now);

        Assert.Equal(new[] { "/api/v1/pets", "/api/v1/bookings", "/api/v1/config" },
            routes!.Items.Select(r => r.Route));

        var pets = routes.Items[0];
        Assert.Equal(("GET", 55L, 0L, 5L, 3_000), (pets.Method, pets.Requests, pets.ClientErrors, pets.ServerErrors, pets.MaxMs));
        Assert.Equal(2500, pets.P95Ms);        // the 5 slow ones tip 95% into the "up to 2.5 s" bucket
        Assert.Equal(10, routes.Items[1].ClientErrors);
    }

    // ── The latency estimate ─────────────────────────────────────────────

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, 0)]
    [InlineData(11, 1)]
    [InlineData(5_000, 8)]
    [InlineData(5_001, 9)]
    public void Each_duration_has_one_bucket(int ms, int expected)
        => Assert.Equal(expected, LatencyBuckets.Index(ms));

    [Fact]
    public void P95_is_the_bucket_where_95_percent_is_reached()
    {
        Assert.Equal(10, LatencyBuckets.P95([100, 0, 0, 0, 0, 0, 0, 0, 0, 0], maxMs: 9));
        Assert.Equal(25, LatencyBuckets.P95([90, 10, 0, 0, 0, 0, 0, 0, 0, 0], maxMs: 24));
        Assert.Equal(7_300, LatencyBuckets.P95([0, 0, 0, 0, 0, 0, 0, 0, 0, 4], maxMs: 7_300));  // beyond the last bound: the max
        Assert.Null(LatencyBuckets.P95(new long[10], maxMs: 0));
    }

    // ── The queue ────────────────────────────────────────────────────────

    private static ApiRequestRecord Record(string at, int status = 200, int ms = 20) => new(
        At(at), "GET", "/api/v1/pets", "/api/v1/pets", "", status, ms, null, null,
        null, "198.51.100.9", "test-agent", "web", "", "trace");

    [Fact]
    public async Task A_full_queue_drops_and_counts_instead_of_waiting()
    {
        await using var core = new CoreHost(db.ConnectionString, settings: new Dictionary<string, string?>
        {
            ["Telemetry:Requests:QueueCapacity"] = "2",
        });
        var log = core.Get<IApiRequestLog>();

        Assert.True(log.TryEnqueue(Record("2030-04-10T09:00:00Z")));
        Assert.True(log.TryEnqueue(Record("2030-04-10T09:00:01Z")));
        Assert.False(log.TryEnqueue(Record("2030-04-10T09:00:02Z")));
        Assert.Equal(1, log.Dropped);

        Assert.Equal(2, await log.FlushAsync());
        Assert.Equal(0, await log.FlushAsync());
    }

    [Fact]
    public async Task A_flush_adds_to_the_hourly_summary_rather_than_replacing_it()
    {
        var log = _core.Get<IApiRequestLog>();

        log.TryEnqueue(Record("2030-04-10T09:10:00Z", ms: 20));
        log.TryEnqueue(Record("2030-04-10T09:20:00Z", ms: 700));
        log.TryEnqueue(Record("2030-04-10T09:30:00Z", status: 500, ms: 30));
        await log.FlushAsync();
        log.TryEnqueue(Record("2030-04-10T09:40:00Z", ms: 5));
        await log.FlushAsync();

        await using var conn = await db.DataSource.OpenConnectionAsync();
        var ok = await conn.QuerySingleAsync<(long Count, long Sum, int Max, long[] Buckets)>(
            """
            SELECT count, "durationMsSum", "durationMsMax", "durationBuckets" FROM api_stats_hourly
            WHERE hour = '2030-04-10T09:00:00Z' AND "statusClass" = 2
            """);

        Assert.Equal(3, ok.Count);
        Assert.Equal(725, ok.Sum);
        Assert.Equal(700, ok.Max);
        Assert.Equal(new long[] { 1, 1, 0, 0, 0, 0, 1, 0, 0, 0 }, ok.Buckets);
        Assert.Equal(4, await conn.ExecuteScalarAsync<long>("SELECT count(*) FROM api_requests"));
        Assert.Equal(1, await conn.ExecuteScalarAsync<long>(
            "SELECT count FROM api_stats_hourly WHERE \"statusClass\" = 5"));
    }
}
