using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Services.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// A controller that exists only in these tests, to make the API fail the way
/// a bug would. Added to the app as an application part by
/// <see cref="ErrorEndpointTests"/>; the real app never sees it.
/// </summary>
[ApiController]
[Route("api/v1/test-only")]
public sealed class ThrowingController : ControllerBase
{
    [HttpGet("throw/{id}")]
    public IActionResult Throw(string id, [FromQuery] string? message)
        => throw new InvalidOperationException(message ?? $"Exploded on {id}");
}

/// <summary>
/// The error log over HTTP (STATUS §3-MON, Phase 2): an unhandled exception
/// answered in the envelope and recorded once; errors the jobs log; browser
/// crashes reported by the SPA; and the Errors tab's admin routes.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class ErrorEndpointTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string DemoPassword = "leashdemo123";
    private const string Maya = "maya.chen@example.com";
    private const string Priya = "priya.raman@example.com";     // admin
    private const string Tom = "tom.okafor@example.com";        // support + finance

    private LeashApp _base = null!;
    private WebApplicationFactory<Program> _app = null!;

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
        _base = new LeashApp(db.ConnectionString);
        _app = _base.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.AddControllers().AddApplicationPart(typeof(ThrowingController).Assembly)));
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        await _base.DisposeAsync();
    }

    private HttpClient Client() => _app.CreateClient(new WebApplicationFactoryClientOptions
    {
        HandleCookies = true,
        AllowAutoRedirect = false,
    });

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = Client();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = DemoPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private Task<int> FlushErrorsAsync() => _app.Services.GetRequiredService<IErrorLog>().FlushAsync();

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private sealed record EventRow(
        string Origin, string ExceptionType, string Message, string RouteTemplate, string Path, int? Status,
        string? UserId, string RequestId, string Fingerprint, string Source);

    private async Task<EventRow[]> EventsAsync()
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return [.. await conn.QueryAsync<EventRow>(
            """
            SELECT origin AS "Origin", "exceptionType" AS "ExceptionType", message AS "Message",
                   "routeTemplate" AS "RouteTemplate", path AS "Path", status::int AS "Status",
                   "userId" AS "UserId", "requestId" AS "RequestId", fingerprint AS "Fingerprint", source AS "Source"
            FROM error_events ORDER BY id
            """)];
    }

    // ── A server crash ───────────────────────────────────────────────────

    [Fact]
    public async Task An_unhandled_exception_is_a_500_in_the_envelope_and_recorded_once()
    {
        var maya = await SignedInAsync(Maya);

        var response = await maya.GetAsync("/api/v1/test-only/throw/p7");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await JsonOf(response);
        Assert.Contains("went wrong", body.GetProperty("error").GetString());
        var requestId = body.GetProperty("requestId").GetString();
        Assert.False(string.IsNullOrEmpty(requestId));
        Assert.False(body.TryGetProperty("stackTrace", out _));          // nothing internal to the caller

        await FlushErrorsAsync();
        var row = Assert.Single(await EventsAsync());                     // once — not again from the handler's own log line
        Assert.Equal(("server", "System.InvalidOperationException", 500), (row.Origin, row.ExceptionType, row.Status));
        Assert.Equal("/api/v1/test-only/throw/{id}", row.RouteTemplate);
        Assert.Equal(("u1", requestId), (row.UserId, row.RequestId));

        // The request log has the same call, as the 500 the client got.
        await _app.Services.GetRequiredService<IApiRequestLog>().FlushAsync();
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        Assert.Equal(500, await conn.ExecuteScalarAsync<int>(
            "SELECT status::int FROM api_requests WHERE \"requestId\" = @requestId", new { requestId }));
    }

    [Fact]
    public async Task What_an_exception_says_is_scrubbed_before_it_is_kept()
    {
        await Client().GetAsync("/api/v1/test-only/throw/p1?message=" +
            Uri.EscapeDataString("for maya.chen@example.com with password=hunter2"));

        await FlushErrorsAsync();

        var row = Assert.Single(await EventsAsync());
        Assert.DoesNotContain("maya.chen", row.Message);
        Assert.DoesNotContain("hunter2", row.Message);
    }

    [Fact]
    public async Task Each_crash_of_one_bug_is_one_problem()
    {
        await Client().GetAsync("/api/v1/test-only/throw/p1");
        await Client().GetAsync("/api/v1/test-only/throw/p2");

        await FlushErrorsAsync();

        var rows = await EventsAsync();
        Assert.Equal(2, rows.Length);
        Assert.Single(rows.Select(r => r.Fingerprint).Distinct());
    }

    // ── What the jobs log ────────────────────────────────────────────────

    [Fact]
    public async Task An_error_a_background_job_logs_is_recorded()
    {
        var logger = _app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Leash.Api.Jobs.FulfilmentWorker");
        logger.LogError(new TimeoutException("The provider did not answer"), "Fulfilment run failed; will retry next interval");
        logger.LogWarning("A warning is not an error");

        await FlushErrorsAsync();

        var row = Assert.Single(await EventsAsync());
        Assert.Equal(("job", "System.TimeoutException"), (row.Origin, row.ExceptionType));
        Assert.Contains("Fulfilment run failed", row.Message);
        Assert.Equal("Leash.Api.Jobs.FulfilmentWorker", row.RouteTemplate);
    }

    // ── Browser crashes ──────────────────────────────────────────────────

    private static object Report(string page = "/booking/b12?token=abc", string message = "Cannot read properties of undefined") => new
    {
        message,
        name = "TypeError",
        stack = "TypeError: x\n    at PetCard (http://localhost:5173/assets/index-AbC12345.js:1:2000)",
        page,
        componentStack = "\n    at PetCard\n    at BookingPage",
    };

    [Fact]
    public async Task A_browser_crash_is_accepted_and_recorded_against_its_page()
    {
        var response = await Client().PostAsJsonAsync("/api/v1/client-errors", Report());

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await FlushErrorsAsync();
        var row = Assert.Single(await EventsAsync());
        Assert.Equal(("browser", "TypeError", (string?)null), (row.Origin, row.ExceptionType, row.UserId));
        Assert.Equal("/booking/{id}", row.RouteTemplate);                  // ids folded, so one page is one problem
        Assert.Equal("/booking/b12?token=[redacted]", row.Path);
    }

    [Fact]
    public async Task A_signed_in_browser_crash_carries_its_user()
    {
        var maya = await SignedInAsync(Maya);
        await maya.PostAsJsonAsync("/api/v1/client-errors", Report());

        await FlushErrorsAsync();

        Assert.Equal("u1", Assert.Single(await EventsAsync()).UserId);
    }

    [Theory]
    [InlineData("", "/booking", "message")]
    [InlineData("boom", "https://evil.example/x", "page")]
    [InlineData("boom", "", "page")]
    public async Task A_malformed_report_is_a_400(string message, string page, string path)
    {
        var response = await Client().PostAsJsonAsync("/api/v1/client-errors", new { message, page });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(path, (await JsonOf(response)).GetProperty("issues").EnumerateArray()
            .Select(i => i.GetProperty("path").GetString()));
    }

    [Fact]
    public async Task Browser_reports_are_rate_limited_per_client()
    {
        var client = Client();
        for (var i = 0; i < 30; i++)
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/client-errors", Report())).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/v1/client-errors", Report())).StatusCode);
    }

    // ── The Errors tab ───────────────────────────────────────────────────

    public static TheoryData<string> Reads => new()
    {
        "/api/v1/admin/monitoring/errors",
        "/api/v1/admin/monitoring/errors/some-fingerprint",
    };

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task The_errors_routes_are_admin_only(string route)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().GetAsync(route)).StatusCode);
        foreach (var email in new[] { Maya, Tom })
            Assert.Equal(HttpStatusCode.Forbidden, (await (await SignedInAsync(email)).GetAsync(route)).StatusCode);

        var patch = await (await SignedInAsync(Tom)).PatchAsJsonAsync(
            "/api/v1/admin/monitoring/errors/some-fingerprint", new { status = "resolved" });
        Assert.Equal(HttpStatusCode.Forbidden, patch.StatusCode);
    }

    [Fact]
    public async Task An_admin_lists_opens_and_resolves_a_problem()
    {
        await Client().GetAsync("/api/v1/test-only/throw/p1");
        await FlushErrorsAsync();
        var priya = await SignedInAsync(Priya);

        var list = await JsonOf(await priya.GetAsync("/api/v1/admin/monitoring/errors?status=open"));
        var group = list.GetProperty("items")[0];
        var fingerprint = group.GetProperty("fingerprint").GetString()!;
        Assert.Equal("open", group.GetProperty("status").GetString());
        Assert.Equal("server", group.GetProperty("origin").GetString());
        Assert.StartsWith("InvalidOperationException:", group.GetProperty("title").GetString());
        foreach (var field in new[] { "route", "eventCount", "firstSeenAt", "lastSeenAt", "resolvedAt", "resolvedBy" })
            Assert.True(group.TryGetProperty(field, out _), field);
        Assert.False(list.GetProperty("totalCapped").GetBoolean());

        var detail = await JsonOf(await priya.GetAsync($"/api/v1/admin/monitoring/errors/{fingerprint}"));
        Assert.Equal(fingerprint, detail.GetProperty("group").GetProperty("fingerprint").GetString());
        var occurrence = detail.GetProperty("events")[0];
        Assert.Contains("ThrowingController", occurrence.GetProperty("stackTrace").GetString());
        foreach (var field in new[] { "id", "occurredAt", "message", "stackTrace", "path", "status", "user", "requestId", "source" })
            Assert.True(occurrence.TryGetProperty(field, out _), field);
        Assert.True(detail.TryGetProperty("usersAffected", out _));

        var resolved = await priya.PatchAsJsonAsync($"/api/v1/admin/monitoring/errors/{fingerprint}", new { status = "resolved" });
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        Assert.Equal("resolved", (await JsonOf(resolved)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task An_unknown_problem_is_404_and_a_bad_status_is_400()
    {
        var priya = await SignedInAsync(Priya);

        Assert.Equal(HttpStatusCode.NotFound, (await priya.GetAsync("/api/v1/admin/monitoring/errors/nope")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await priya.PatchAsJsonAsync(
            "/api/v1/admin/monitoring/errors/nope", new { status = "resolved" })).StatusCode);

        var bad = await priya.PatchAsJsonAsync("/api/v1/admin/monitoring/errors/nope", new { status = "fixed" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("status", (await JsonOf(bad)).GetProperty("issues")[0].GetProperty("path").GetString());

        var badFilter = await priya.GetAsync("/api/v1/admin/monitoring/errors?origin=mars");
        Assert.Equal(HttpStatusCode.BadRequest, badFilter.StatusCode);
    }
}
