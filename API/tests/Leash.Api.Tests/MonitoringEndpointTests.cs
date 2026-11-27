using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// The request log over HTTP (STATUS §3-MON, Phase 1): what the middleware
/// records and what it never keeps, and the three admin monitoring routes —
/// admin only, validated into the envelope, in the shape the SPA reads.
///
/// <c>LeashApp</c> turns the background writer off, so each test flushes the
/// queue itself (<see cref="FlushAsync"/>) and nothing written by one test's
/// requests lands during the next.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class MonitoringEndpointTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string DemoPassword = "leashdemo123";
    private const string Maya = "maya.chen@example.com";        // u1, customer
    private const string Priya = "priya.raman@example.com";     // u22, admin
    private const string Tom = "tom.okafor@example.com";        // u23, support + finance

    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        await using (var conn = new NpgsqlConnection(db.ConnectionString))
        {
            await conn.ExecuteAsync(
                """
                UPDATE users SET "passwordHash" = (SELECT "passwordHash" FROM users WHERE id = 'u1')
                WHERE id IN ('u21', 'u22', 'u23')
                """);
        }
        _app = new LeashApp(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private Task<int> FlushAsync() => _app.Services.GetRequiredService<IApiRequestLog>().FlushAsync();

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = _app.CreateSessionClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = DemoPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private sealed record Row(
        string Method, string RouteTemplate, string Path, string Query, int Status, int DurationMs,
        string? UserId, string? Ip, string Source, string AppVersion, string RequestId);

    private async Task<Row[]> RowsAsync(string path)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return [.. await conn.QueryAsync<Row>(
            """
            SELECT method AS "Method", "routeTemplate" AS "RouteTemplate", path AS "Path", query AS "Query",
                   status::int AS "Status", "durationMs" AS "DurationMs", "userId" AS "UserId",
                   host(ip) AS "Ip", source AS "Source", "appVersion" AS "AppVersion", "requestId" AS "RequestId"
            FROM api_requests WHERE path = @path ORDER BY id
            """, new { path })];
    }

    // ── What is recorded ─────────────────────────────────────────────────

    [Fact]
    public async Task A_call_is_recorded_with_its_route_status_caller_address_and_source()
    {
        var maya = await SignedInAsync(Maya);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Add("Origin", "http://localhost:5173");
        request.Headers.Add("X-Forwarded-For", "198.51.100.40");
        Assert.Equal(HttpStatusCode.OK, (await maya.SendAsync(request)).StatusCode);

        await FlushAsync();

        var row = Assert.Single(await RowsAsync("/api/v1/me"));
        Assert.Equal(("GET", "/api/v1/me", 200, "u1"), (row.Method, row.RouteTemplate, row.Status, row.UserId));
        Assert.Equal("198.51.100.40", row.Ip);
        Assert.Equal("web", row.Source);
        Assert.True(row.DurationMs >= 0);
        Assert.NotEqual("", row.RequestId);
    }

    [Fact]
    public async Task Failures_are_recorded_with_their_status_against_the_route_template()
    {
        await _app.CreateClient().GetAsync("/api/v1/pets/p-anon");             // 401
        var maya = await SignedInAsync(Maya);
        await maya.GetAsync("/api/v1/pets/p-nobody-owns");                      // 404

        await FlushAsync();

        var anonymous = Assert.Single(await RowsAsync("/api/v1/pets/p-anon"));
        Assert.Equal((401, "/api/v1/pets/{id}", (string?)null), (anonymous.Status, anonymous.RouteTemplate, anonymous.UserId));
        var missing = Assert.Single(await RowsAsync("/api/v1/pets/p-nobody-owns"));
        Assert.Equal((404, "u1"), (missing.Status, missing.UserId));
    }

    [Fact]
    public async Task A_native_app_reports_its_platform_and_version()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/config");
        request.Headers.Add("X-Leash-Platform", "ios");
        request.Headers.Add("X-Leash-App-Version", "1.2.3");
        await _app.CreateClient().SendAsync(request);

        await FlushAsync();

        var row = Assert.Single(await RowsAsync("/api/v1/config"));
        Assert.Equal(("ios", "1.2.3"), (row.Source, row.AppVersion));
    }

    // ── The middleware on its own ────────────────────────────────────────

    private sealed class CapturingLog : IApiRequestLog
    {
        public List<Leash.Core.Models.Dtos.ApiRequestRecord> Records { get; } = [];
        public bool TryEnqueue(Leash.Core.Models.Dtos.ApiRequestRecord record) { Records.Add(record); return true; }
        public Task<int> FlushAsync(CancellationToken ct = default) => Task.FromResult(0);
        public ValueTask<bool> WaitForWorkAsync(CancellationToken ct = default) => ValueTask.FromResult(false);
        public long Dropped => 0;
    }

    private static async Task<Leash.Core.Models.Dtos.ApiRequestRecord> RecordOfAsync(
        Microsoft.AspNetCore.Http.RequestDelegate next, bool aborted)
    {
        var log = new CapturingLog();
        var middleware = new Leash.Api.Http.RequestLogMiddleware(
            next, log, new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.Method = "GET";
        http.Request.Path = "/api/v1/notifications";
        if (aborted) http.RequestAborted = new CancellationToken(canceled: true);

        try { await middleware.InvokeAsync(http); } catch { /* rethrown, as it must be */ }
        return Assert.Single(log.Records);
    }

    [Fact]
    public async Task A_caller_that_hung_up_is_a_499_not_a_server_error()
    {
        // Found on the Phase 1 walk: navigating away mid-request cancels it,
        // the cancellation surfaces as an exception, and it read as a 500.
        var record = await RecordOfAsync(_ => throw new OperationCanceledException(), aborted: true);
        Assert.Equal(499, record.Status);
    }

    [Fact]
    public async Task An_exception_that_escapes_is_recorded_as_a_500_and_still_thrown()
    {
        var log = new CapturingLog();
        var middleware = new Leash.Api.Http.RequestLogMiddleware(
            _ => throw new InvalidOperationException("boom"), log,
            new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.Path = "/api/v1/pets";

        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(http));
        Assert.Equal(500, Assert.Single(log.Records).Status);
    }

    // ── What is never kept ───────────────────────────────────────────────

    [Fact]
    public async Task Secrets_in_the_query_string_are_redacted()
    {
        await _app.CreateClient().GetAsync("/api/v1/caretakers/search?city=Austin&token=abc123&email=a%40b.c&apiKey=k");

        await FlushAsync();

        var row = Assert.Single(await RowsAsync("/api/v1/caretakers/search"));
        Assert.Equal("city=Austin&token=[redacted]&email=[redacted]&apiKey=[redacted]", row.Query);
    }

    [Fact]
    public async Task No_body_or_credential_is_ever_stored()
    {
        var client = _app.CreateSessionClient();
        await client.PostAsJsonAsync("/api/v1/auth/login", new { email = Maya, password = "hunter2-secret" });

        var bearer = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        bearer.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "tok-must-not-appear");
        await client.SendAsync(bearer);

        await FlushAsync();

        Assert.Equal(401, Assert.Single(await RowsAsync("/api/v1/auth/login")).Status);
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        var leaked = await conn.ExecuteScalarAsync<long>(
            """
            SELECT count(*) FROM api_requests r
            WHERE row_to_json(r)::text ILIKE '%hunter2%' OR row_to_json(r)::text ILIKE '%tok-must-not-appear%'
               OR row_to_json(r)::text ILIKE '%maya.chen%'
            """);
        Assert.Equal(0, leaked);
    }

    [Fact]
    public async Task Health_preflights_and_pages_are_not_api_calls()
    {
        var client = _app.CreateClient();
        await client.GetAsync("/health");
        await client.GetAsync("/dashboard");
        var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/me");
        preflight.Headers.Add("Origin", "http://localhost:5173");
        preflight.Headers.Add("Access-Control-Request-Method", "GET");
        await client.SendAsync(preflight);

        await FlushAsync();

        await using var conn = new NpgsqlConnection(db.ConnectionString);
        Assert.Equal(0, await conn.ExecuteScalarAsync<long>("SELECT count(*) FROM api_requests"));
    }

    [Fact]
    public async Task Each_flush_adds_to_the_hourly_summary()
    {
        var client = _app.CreateClient();
        await client.GetAsync("/api/v1/config");
        await client.GetAsync("/api/v1/config");
        await client.GetAsync("/api/v1/me");            // 401
        await FlushAsync();
        await client.GetAsync("/api/v1/config");
        await FlushAsync();

        await using var conn = new NpgsqlConnection(db.ConnectionString);
        var rows = (await conn.QueryAsync<(string Route, int Class, long Count, long BucketTotal)>(
            """
            SELECT "routeTemplate", "statusClass"::int, sum(count)::bigint,
                   sum((SELECT sum(b) FROM unnest("durationBuckets") b))::bigint
            FROM api_stats_hourly GROUP BY 1, 2 ORDER BY 1, 2
            """)).ToArray();

        Assert.Equal([("/api/v1/config", 2, 3L, 3L), ("/api/v1/me", 4, 1L, 1L)], rows);
    }

    // ── The admin routes ─────────────────────────────────────────────────

    public static TheoryData<string> Routes => new()
    {
        "/api/v1/admin/monitoring/requests",
        "/api/v1/admin/monitoring/api-series",
        "/api/v1/admin/monitoring/api-routes",
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Anonymous_callers_get_401(string route)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await _app.CreateClient().GetAsync(route)).StatusCode);

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Customers_and_other_staff_get_403_saying_it_needs_admin(string route)
    {
        foreach (var email in new[] { Maya, Tom })
        {
            var response = await (await SignedInAsync(email)).GetAsync(route);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Contains("\"admin\"", (await JsonOf(response)).GetProperty("error").GetString());
        }
    }

    [Fact]
    public async Task An_admin_reads_the_request_log_in_the_shape_the_screen_reads()
    {
        var priya = await SignedInAsync(Priya);
        var call = new HttpRequestMessage(HttpMethod.Get, "/api/v1/config");
        call.Headers.Add("Origin", "http://localhost:5173");
        await priya.SendAsync(call);
        await FlushAsync();

        var page = await JsonOf(await priya.GetAsync(
            "/api/v1/admin/monitoring/requests?route=" + Uri.EscapeDataString("/api/v1/config")));

        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.False(page.GetProperty("totalCapped").GetBoolean());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("nextCursor").ValueKind);

        var item = page.GetProperty("items")[0];
        Assert.Equal("GET", item.GetProperty("method").GetString());
        Assert.Equal("/api/v1/config", item.GetProperty("route").GetString());
        Assert.Equal(200, item.GetProperty("status").GetInt32());
        Assert.Equal("web", item.GetProperty("source").GetString());
        Assert.Equal("u22", item.GetProperty("user").GetProperty("id").GetString());
        Assert.Equal(Priya, item.GetProperty("user").GetProperty("email").GetString());
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", item.GetProperty("occurredAt").GetString());
        foreach (var field in new[] { "id", "path", "query", "durationMs", "ip", "userAgent", "appVersion", "requestId", "requestBytes", "responseBytes" })
            Assert.True(item.TryGetProperty(field, out _), field);
    }

    [Fact]
    public async Task An_admin_reads_the_series_and_routes()
    {
        var priya = await SignedInAsync(Priya);
        await priya.GetAsync("/api/v1/config");
        await FlushAsync();

        var series = await JsonOf(await priya.GetAsync("/api/v1/admin/monitoring/api-series"));
        Assert.Equal("1h", series.GetProperty("bucket").GetString());
        Assert.True(series.GetProperty("points").GetArrayLength() >= 24);
        foreach (var field in new[] { "at", "ok", "clientErrors", "serverErrors", "total", "avgMs", "p95Ms" })
            Assert.True(series.GetProperty("points")[0].TryGetProperty(field, out _), field);
        Assert.True(series.GetProperty("summary").GetProperty("requests").GetInt64() >= 1);
        Assert.True(series.GetProperty("previous").TryGetProperty("successRate", out _));
        Assert.True(series.TryGetProperty("droppedByThisServer", out _));

        var routes = await JsonOf(await priya.GetAsync("/api/v1/admin/monitoring/api-routes"));
        var config = routes.GetProperty("items").EnumerateArray()
            .Single(r => r.GetProperty("route").GetString() == "/api/v1/config");
        Assert.Equal("GET", config.GetProperty("method").GetString());
        Assert.True(config.GetProperty("requests").GetInt64() >= 1);
    }

    [Theory]
    [InlineData("/api/v1/admin/monitoring/requests?limit=0", "limit")]
    [InlineData("/api/v1/admin/monitoring/requests?limit=101", "limit")]
    [InlineData("/api/v1/admin/monitoring/requests?from=2030-04-10T10:00:00Z&to=2030-04-10T09:00:00Z", "to")]
    [InlineData("/api/v1/admin/monitoring/requests?from=2030-01-01T00:00:00Z&to=2030-03-01T00:00:00Z", "to")]
    [InlineData("/api/v1/admin/monitoring/requests?statusClass=7", "statusClass")]
    [InlineData("/api/v1/admin/monitoring/requests?status=42", "status")]
    [InlineData("/api/v1/admin/monitoring/requests?ip=not-an-address", "ip")]
    [InlineData("/api/v1/admin/monitoring/requests?source=fax", "source")]
    [InlineData("/api/v1/admin/monitoring/requests?method=BREW", "method")]
    [InlineData("/api/v1/admin/monitoring/requests?minDurationMs=-1", "minDurationMs")]
    [InlineData("/api/v1/admin/monitoring/api-series?from=2028-01-01T00:00:00Z&to=2030-01-01T00:00:00Z", "to")]
    [InlineData("/api/v1/admin/monitoring/api-routes?source=fax", "source")]
    public async Task A_bad_filter_is_a_400_naming_the_field(string url, string path)
    {
        var response = await (await SignedInAsync(Priya)).GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var issues = (await JsonOf(response)).GetProperty("issues").EnumerateArray()
            .Select(i => i.GetProperty("path").GetString());
        Assert.Contains(path, issues);
    }
}
