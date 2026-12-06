using System.Net;
using System.Net.Http.Json;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// The authorization walk for every endpoint the GDPR work added
/// (GDPR_PLAN.md Phase 7, Security): each of the nine kinds of caller —
/// signed out, owner, caretaker, vet, shelter, ops, support + finance, privacy
/// and admin — calls each endpoint over HTTP. A caller without the role gets
/// 403 (401 signed out) and nothing else; a caller with it never does. Writes
/// name records that do not exist, so an allowed call answers 404 or 400 and
/// changes nothing. Bodies are valid, because a malformed body is refused
/// with 400 by the validators before any role is looked at (which tells the
/// caller nothing). The second half checks that one person's privacy request
/// is invisible to another through the self-service routes.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class GdprAuthorizationWalkTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string DemoPassword = "leashdemo123";

    /// <summary>Who calls. <c>Roles</c> are the staff roles the caller holds.</summary>
    public sealed record Caller(string Name, string? Email, string[] Roles);

    private static readonly Caller[] Callers =
    [
        new("signed out", null, []),
        new("owner", "maya.chen@example.com", []),                     // u1
        new("caretaker", "ava.bennett@example.com", []),               // u8
        new("vet", "naomi.ruiz@example.com", []),                      // u17
        new("shelter", "hello@austinpetsalive.example.com", []),       // u24
        new("ops", "rosa.delgado@example.com", ["ops"]),               // u21
        new("support + finance", "tom.okafor@example.com", ["support", "finance"]), // u23
        new("privacy", "daniel.reyes@example.com", ["privacy"]),       // u2, granted below
        new("admin", "priya.raman@example.com", ["admin"]),            // u22
    ];

    public static TheoryData<string> CallerNames()
    {
        var data = new TheoryData<string>();
        foreach (var c in Callers) data.Add(c.Name);
        return data;
    }

    /// <summary>
    /// One staff endpoint and the role it needs. Admin satisfies every role.
    /// </summary>
    private sealed record StaffEndpoint(string Method, string Path, string Role, object? Body = null, int? SignedIn = null);

    private static readonly StaffEndpoint[] StaffEndpoints =
    [
        // Erasure by staff (Phase 3)
        new("DELETE", "/api/v1/admin/users/u-none", "admin", new { reason = "walk" }),
        new("GET", "/api/v1/admin/users/u1/erasure", "support"),
        new("POST", "/api/v1/admin/users/u-none/erasure/cancel", "admin"),
        // The privacy request register (Phase 4)
        new("GET", "/api/v1/admin/privacy-requests", "privacy"),
        new("POST", "/api/v1/admin/privacy-requests", "privacy",
            new { type = "access", channel = "email", userId = "u-none", details = "walk" }),
        new("GET", "/api/v1/admin/privacy-requests/prq-none", "privacy"),
        new("PATCH", "/api/v1/admin/privacy-requests/prq-none", "privacy", new { action = "assign" }),
        new("GET", "/api/v1/admin/privacy-requests/prq-none/export", "privacy"),
        // Retention (Phase 5)
        new("GET", "/api/v1/admin/retention", "privacy"),
        // Notices, acceptances and consents (Phase 2)
        new("GET", "/api/v1/admin/legal", "privacy"),
        new("GET", "/api/v1/admin/legal/templates/terms", "privacy"),
        new("GET", "/api/v1/admin/legal/outstanding", "privacy"),
        new("GET", "/api/v1/admin/legal/ld-none", "privacy"),
        new("GET", "/api/v1/admin/users/u1/legal", "privacy"),
        new("POST", "/api/v1/admin/legal", "admin", new { kind = "terms", title = "Walk", body = "Walk draft." }),
        new("PATCH", "/api/v1/admin/legal/ld-none", "admin", new { title = "walk" }),
        new("DELETE", "/api/v1/admin/legal/ld-none", "admin"),
        new("POST", "/api/v1/admin/legal/ld-none/publish", "admin", new { legalReview = "pending", materialChange = true, changeSummary = "walk" }),
        // Staff access records (Phase 6)
        new("GET", "/api/v1/admin/access-log", "admin"),
    ];

    /// <summary>
    /// Self-service endpoints: any signed-in person, nobody signed out.
    /// <c>SignedIn</c> is the answer expected when it is not simply "allowed":
    /// deleting the account and changing the email take the password, and a
    /// wrong one is 403 for everybody — the route is open, the password is not.
    /// </summary>
    private static readonly StaffEndpoint[] SelfEndpoints =
    [
        new("GET", "/api/v1/me/erasure", ""),
        new("GET", "/api/v1/me/privacy", ""),
        new("GET", "/api/v1/me/legal", ""),
        new("GET", "/api/v1/me/consents", ""),
        new("POST", "/api/v1/me/privacy-requests", "", new { type = "bogus" }),
        new("POST", "/api/v1/me/privacy-requests/prq-none/withdraw", ""),
        new("GET", "/api/v1/me/privacy-requests/prq-none/download", ""),
        new("POST", "/api/v1/me/legal", "", new { ageConfirmed = false }),
        new("PUT", "/api/v1/me/consents/bogus", "", new { granted = false }),
        new("DELETE", "/api/v1/me/email/pending", ""),
        new("POST", "/api/v1/me/erasure", "", new { password = "not-the-password", when = "now" }, SignedIn: 403),
        new("POST", "/api/v1/me/email", "", new { newEmail = "walk-new@example.com", password = "not-the-password" }, SignedIn: 403),
    ];

    /// <summary>Open to everyone: published documents and the two emailed links.</summary>
    private static readonly (string Method, string Path, object? Body, HttpStatusCode Expected)[] PublicEndpoints =
    [
        ("GET", "/api/v1/legal/current", null, HttpStatusCode.OK),
        ("GET", "/api/v1/legal/terms", null, HttpStatusCode.OK),
        ("GET", "/api/v1/legal/terms/versions", null, HttpStatusCode.OK),
        ("POST", "/api/v1/auth/erasure/cancel", new { token = "not-a-token" }, HttpStatusCode.BadRequest),
        ("POST", "/api/v1/auth/email/confirm", new { token = "not-a-token" }, HttpStatusCode.BadRequest),
    ];

    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        await Exec("""
            UPDATE users SET "passwordHash" = (SELECT "passwordHash" FROM users WHERE id = 'u1')
            WHERE id IN ('u2', 'u8', 'u17', 'u21', 'u22', 'u23', 'u24');
            UPDATE users SET "staffRoles" = '{privacy}' WHERE id = 'u2';
            """);
        _app = new LeashApp(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task Exec(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        await conn.ExecuteAsync(sql, args);
    }

    private async Task<HttpClient> ClientFor(Caller caller)
    {
        var client = _app.CreateSessionClient();
        if (caller.Email is null) return client;
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = caller.Email, password = DemoPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static Task<HttpResponseMessage> Send(HttpClient client, string method, string path, object? body)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null) request.Content = JsonContent.Create(body);
        return client.SendAsync(request);
    }

    private static bool Holds(Caller caller, string role)
        => caller.Roles.Contains("admin") || caller.Roles.Contains(role);

    [Theory]
    [MemberData(nameof(CallerNames))]
    public async Task Every_gdpr_endpoint_answers_each_caller_by_role(string name)
    {
        var caller = Callers.Single(c => c.Name == name);
        var client = await ClientFor(caller);
        var wrong = new List<string>();

        foreach (var e in StaffEndpoints)
        {
            var status = (await Send(client, e.Method, e.Path, e.Body)).StatusCode;
            var expectedRefusal = caller.Email is null ? HttpStatusCode.Unauthorized
                : Holds(caller, e.Role) ? (HttpStatusCode?)null : HttpStatusCode.Forbidden;
            if (expectedRefusal is { } refusal ? status != refusal
                : status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden || (int)status >= 500)
                wrong.Add($"{e.Method} {e.Path} (needs {e.Role}) → {(int)status}, expected {(expectedRefusal is { } r ? (int)r : "allowed")}");
        }

        foreach (var e in SelfEndpoints)
        {
            var status = (await Send(client, e.Method, e.Path, e.Body)).StatusCode;
            var ok = caller.Email is null
                ? status == HttpStatusCode.Unauthorized
                : e.SignedIn is { } expected
                ? (int)status == expected
                : status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) && (int)status < 500
                  && (e.Method != "GET" || e.Path.Contains("prq-none") || status == HttpStatusCode.OK);
            if (!ok) wrong.Add($"{e.Method} {e.Path} (signed in) → {(int)status}");
        }

        foreach (var (method, path, body, expected) in PublicEndpoints)
        {
            var status = (await Send(client, method, path, body)).StatusCode;
            if (status != expected) wrong.Add($"{method} {path} (public) → {(int)status}, expected {(int)expected}");
        }

        Assert.True(wrong.Count == 0, $"{name}:\n  " + string.Join("\n  ", wrong));
    }

    [Fact]
    public async Task The_walk_covers_every_gdpr_route()
    {
        // A GDPR route added later joins the walk: the controllers' routes,
        // read from the running app, must each appear in one of the lists.
        var walked = StaffEndpoints.Select(e => (e.Method, Shape(e.Path)))
            .Concat(SelfEndpoints.Select(e => (e.Method, Shape(e.Path))))
            .Concat(PublicEndpoints.Select(e => (e.Method, Shape(e.Path))))
            .ToHashSet();

        var routes = _app.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>() is
                { ControllerName: "Erasure" or "Privacy" or "Legal" or "AdminLegal" })
            .SelectMany(r => (r.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? [])
                .Select(m => (m, Shape("/" + r.RoutePattern.RawText))))
            .ToList();

        Assert.NotEmpty(routes);
        var missing = routes.Where(r => !walked.Contains(r)).Select(r => $"{r.Item1} {r.Item2}").Distinct().ToList();
        Assert.True(missing.Count == 0, "Not in the walk:\n  " + string.Join("\n  ", missing));
    }

    /// <summary>
    /// A path with its ids replaced by <c>{}</c>, so a route template and a
    /// walked path compare: <c>/api/v1/admin/legal/{id}</c> and
    /// <c>/api/v1/admin/legal/ld-none</c> are both <c>/api/v1/admin/legal/{}</c>.
    /// </summary>
    private static string Shape(string path)
    {
        var parts = path.Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (p.StartsWith('{') || p is "u1" or "u-none" or "prq-none" or "ld-none" or "bogus" or "terms")
                parts[i] = "{}";
        }
        return string.Join('/', parts);
    }

    // ── One person's request, through another person's routes ─────────────

    [Fact]
    public async Task Another_persons_privacy_request_is_not_found_through_the_self_service_routes()
    {
        await Exec("""
            INSERT INTO privacy_requests (id, "userId", type, channel, details, "receivedAt", "dueAt", status,
                                          "identityStatus", "createdBy", "createdAt")
            VALUES ('prq-maya', 'u1', 'access', 'email', 'Send me my data', now(), now() + interval '1 month', 'open',
                    'verified', 'u1', now())
            """);

        foreach (var caller in Callers.Where(c => c.Email is not null && c.Name != "owner"))
        {
            var client = await ClientFor(caller);
            var download = await client.GetAsync("/api/v1/me/privacy-requests/prq-maya/download");
            var withdraw = await client.PostAsync("/api/v1/me/privacy-requests/prq-maya/withdraw", null);
            Assert.True(download.StatusCode == HttpStatusCode.NotFound, $"{caller.Name} download → {(int)download.StatusCode}");
            Assert.True(withdraw.StatusCode == HttpStatusCode.NotFound, $"{caller.Name} withdraw → {(int)withdraw.StatusCode}");
        }

        await using var conn = new NpgsqlConnection(db.ConnectionString);
        Assert.Equal("open", await conn.QuerySingleAsync<string>("SELECT status FROM privacy_requests WHERE id = 'prq-maya'"));
    }
}
