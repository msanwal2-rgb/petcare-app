using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Enums;
using Leash.Core.Payments;
using Leash.Core.Persistence;
using Leash.Core.Privacy;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// Staff access records (GDPR_PLAN.md Phase 6, G13): each admin read that
/// shows personal data writes exactly one record — who, whose, which screen,
/// when — and a refused read writes none. Only admins read the records; nobody
/// changes them, and the database refuses to lose one before its 6 years.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class StaffAccessTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string DemoPassword = "leashdemo123";
    private const string Maya = "maya.chen@example.com";        // u1, customer
    private const string Rosa = "rosa.delgado@example.com";     // u21, ops
    private const string Priya = "priya.raman@example.com";     // u22, admin
    private const string Tom = "tom.okafor@example.com";        // u23, support + finance

    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        await Exec("""
            UPDATE users SET "passwordHash" = (SELECT "passwordHash" FROM users WHERE id = 'u1')
            WHERE id IN ('u21', 'u22', 'u23')
            """);
        _app = new LeashApp(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task Exec(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        await conn.ExecuteAsync(sql, args);
    }

    private async Task<T> One<T>(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return await conn.QuerySingleAsync<T>(sql, args);
    }

    private async Task<List<Row>> Records()
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return [.. await conn.QueryAsync<Row>(
            """
            SELECT "actorUserId" AS ActorUserId, what AS What, "subjectUserIds" AS SubjectUserIds,
                   "targetId" AS TargetId, filters::text AS Filters, "rowCount" AS RowCount
            FROM staff_access_log ORDER BY seq
            """)];
    }

    private sealed class Row
    {
        public string ActorUserId { get; set; } = "";
        public string What { get; set; } = "";
        public string[] SubjectUserIds { get; set; } = [];
        public string TargetId { get; set; } = "";
        public string? Filters { get; set; }
        public int RowCount { get; set; }
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = _app.CreateSessionClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = DemoPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    /// <summary>An access request from Maya, her identity checked — so it has a download.</summary>
    private Task VerifiedAccessRequest(string id = "prq-acc")
        => Exec(
            """
            INSERT INTO privacy_requests (id, "userId", type, channel, details, "receivedAt", "dueAt", status,
                                          "identityStatus", "createdBy", "createdAt")
            VALUES (@id, 'u1', 'access', 'email', 'Send me my data', now(), now() + interval '1 month', 'open',
                    'verified', 'u22', now())
            """, new { id });

    // ── Each read writes one record ──────────────────────────────────────

    [Theory]
    [InlineData("/api/v1/admin/users/u1", StaffAccessKinds.User, "u1")]
    [InlineData("/api/v1/admin/users/u1/legal", StaffAccessKinds.UserLegal, "u1")]
    [InlineData("/api/v1/admin/users?role=owner", StaffAccessKinds.Users, "u1")]
    [InlineData("/api/v1/admin/professionals", StaffAccessKinds.Professionals, null)]
    [InlineData("/api/v1/admin/payments", StaffAccessKinds.Payments, null)]
    [InlineData("/api/v1/admin/subscriptions", StaffAccessKinds.Subscriptions, null)]
    [InlineData("/api/v1/admin/privacy-requests", StaffAccessKinds.PrivacyRequests, "u1")]
    [InlineData("/api/v1/admin/legal/outstanding?kind=terms", StaffAccessKinds.LegalOutstanding, null)]
    [InlineData("/api/v1/admin/monitoring/activity?userId=u1", StaffAccessKinds.Activity, null)]
    [InlineData("/api/v1/admin/monitoring/requests", StaffAccessKinds.Requests, null)]
    [InlineData("/api/v1/admin/monitoring/business", StaffAccessKinds.Business, null)]
    public async Task An_admin_read_writes_exactly_one_record(string url, string what, string? subject)
    {
        await VerifiedAccessRequest();
        var priya = await SignedInAsync(Priya);

        var response = await priya.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var record = Assert.Single(await Records());
        Assert.Equal("u22", record.ActorUserId);
        Assert.Equal(what, record.What);
        if (subject is not null) Assert.Contains(subject, record.SubjectUserIds);
        Assert.Equal(record.SubjectUserIds.Distinct().Count(), record.SubjectUserIds.Length);
    }

    [Fact]
    public async Task A_list_records_every_account_it_showed_and_how_many_rows()
    {
        var tom = await SignedInAsync(Tom);

        var page = await JsonOf(await tom.GetAsync("/api/v1/admin/payments?limit=100"));
        var shown = page.GetProperty("items").EnumerateArray().Select(p => p.GetProperty("userId").GetString()!).ToHashSet();

        var record = Assert.Single(await Records());
        Assert.Equal(StaffAccessKinds.Payments, record.What);
        Assert.Equal(shown.Order(), record.SubjectUserIds.Order());
        Assert.Equal(page.GetProperty("items").GetArrayLength(), record.RowCount);
    }

    [Fact]
    public async Task Opening_and_downloading_a_privacy_request_are_recorded_against_the_person()
    {
        await VerifiedAccessRequest();
        var priya = await SignedInAsync(Priya);

        Assert.Equal(HttpStatusCode.OK, (await priya.GetAsync("/api/v1/admin/privacy-requests/prq-acc")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await priya.GetAsync("/api/v1/admin/privacy-requests/prq-acc/export?format=json")).StatusCode);

        var records = await Records();
        Assert.Equal([StaffAccessKinds.PrivacyRequest, StaffAccessKinds.PrivacyExport], records.Select(r => r.What));
        Assert.All(records, r => Assert.Equal(["u1"], r.SubjectUserIds));
        Assert.All(records, r => Assert.Equal("prq-acc", r.TargetId));
        Assert.Contains("\"format\": \"json\"", records[1].Filters);
    }

    [Fact]
    public async Task An_erasure_status_view_is_recorded()
    {
        await Exec(
            """
            INSERT INTO erasure_jobs (id, "userId", source, status, "requestedAt", "dueAt", "requestedBy", "priorStatus", "nextAttemptAt")
            VALUES ('era-1', 'u1', 'self_service', 'scheduled', now(), now() + interval '7 days', 'u1', 'active', now() + interval '7 days')
            """);
        var tom = await SignedInAsync(Tom);

        Assert.Equal(HttpStatusCode.OK, (await tom.GetAsync("/api/v1/admin/users/u1/erasure")).StatusCode);

        var record = Assert.Single(await Records());
        Assert.Equal((StaffAccessKinds.UserErasure, "u23", "era-1"), (record.What, record.ActorUserId, record.TargetId));
        Assert.Equal(["u1"], record.SubjectUserIds);
    }

    [Fact]
    public async Task Store_operations_opening_someone_elses_order_is_recorded_and_the_owner_opening_theirs_is_not()
    {
        var maya = await SignedInAsync(Maya);
        Assert.Equal(HttpStatusCode.OK, (await maya.GetAsync("/api/v1/orders/o1")).StatusCode);
        Assert.Empty(await Records());

        var rosa = await SignedInAsync(Rosa);
        Assert.Equal(HttpStatusCode.OK, (await rosa.GetAsync("/api/v1/orders/o1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rosa.GetAsync("/api/v1/ops/orders")).StatusCode);

        var records = await Records();
        Assert.Equal([StaffAccessKinds.Order, StaffAccessKinds.Fulfilment], records.Select(r => r.What));
        Assert.Equal(("u21", "o1"), (records[0].ActorUserId, records[0].TargetId));
        Assert.Equal(["u1"], records[0].SubjectUserIds);
    }

    [Fact]
    public async Task What_was_typed_in_a_search_box_is_not_kept()
    {
        var tom = await SignedInAsync(Tom);

        var page = await JsonOf(await tom.GetAsync("/api/v1/admin/users?q=maya.chen%40example.com&status=active"));
        Assert.Contains(page.GetProperty("items").EnumerateArray(), u => u.GetProperty("id").GetString() == "u1");

        var record = Assert.Single(await Records());
        Assert.Equal(["u1"], record.SubjectUserIds);
        using var filters = JsonDocument.Parse(record.Filters!);
        Assert.True(filters.RootElement.GetProperty("q").GetBoolean());
        Assert.Equal("active", filters.RootElement.GetProperty("status").GetString());
        Assert.DoesNotContain("maya", record.Filters!, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(Rosa, "/api/v1/admin/users/u1")]
    [InlineData(Rosa, "/api/v1/admin/payments")]
    [InlineData(Tom, "/api/v1/admin/privacy-requests")]
    [InlineData(Tom, "/api/v1/admin/monitoring/activity")]
    [InlineData(Maya, "/api/v1/admin/users/u1")]
    public async Task A_refused_read_saw_nothing_and_records_nothing(string email, string url)
    {
        var client = await SignedInAsync(email);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(url)).StatusCode);
        Assert.Empty(await Records());
    }

    [Fact]
    public async Task A_missing_account_records_nothing()
    {
        var tom = await SignedInAsync(Tom);

        Assert.Equal(HttpStatusCode.NotFound, (await tom.GetAsync("/api/v1/admin/users/u-nobody")).StatusCode);
        Assert.Empty(await Records());
    }

    // ── Reading the records: admin only ──────────────────────────────────

    [Fact]
    public async Task An_admin_sees_who_opened_a_persons_data_and_what_a_member_of_staff_opened()
    {
        var tom = await SignedInAsync(Tom);
        await tom.GetAsync("/api/v1/admin/users/u1");
        await tom.GetAsync("/api/v1/admin/users/u2");
        var priya = await SignedInAsync(Priya);

        var aboutMaya = await JsonOf(await priya.GetAsync("/api/v1/admin/access-log?subjectUserId=u1"));
        var entry = Assert.Single(aboutMaya.GetProperty("items").EnumerateArray());
        Assert.Equal("u23", entry.GetProperty("actorUserId").GetString());
        Assert.Equal("Tom Okafor", entry.GetProperty("actorName").GetString());
        Assert.Equal(StaffAccessKinds.User, entry.GetProperty("what").GetString());
        Assert.Equal("Account page", entry.GetProperty("label").GetString());
        Assert.Equal(1, aboutMaya.GetProperty("total").GetInt32());

        var byTom = await JsonOf(await priya.GetAsync("/api/v1/admin/access-log?actorUserId=u23"));
        Assert.Equal(2, byTom.GetProperty("total").GetInt32());
        Assert.Equal("u2", byTom.GetProperty("items")[0].GetProperty("subjectUserIds")[0].GetString());

        // Reading the records is not itself recorded.
        Assert.Equal(2, (await Records()).Count);
    }

    [Fact]
    public async Task The_records_page_with_a_cursor()
    {
        var tom = await SignedInAsync(Tom);
        for (var i = 0; i < 3; i++) await tom.GetAsync("/api/v1/admin/users/u1");
        var priya = await SignedInAsync(Priya);

        var first = await JsonOf(await priya.GetAsync("/api/v1/admin/access-log?subjectUserId=u1&limit=2"));
        Assert.Equal(2, first.GetProperty("items").GetArrayLength());
        var cursor = first.GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);

        var second = await JsonOf(await priya.GetAsync($"/api/v1/admin/access-log?subjectUserId=u1&limit=2&cursor={Uri.EscapeDataString(cursor!)}"));
        Assert.Single(second.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);
    }

    [Theory]
    [InlineData(Tom)]
    [InlineData(Rosa)]
    [InlineData(Maya)]
    public async Task Only_an_admin_reads_the_records(string email)
    {
        var client = await SignedInAsync(email);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/access-log")).StatusCode);
    }

    [Fact]
    public async Task Signed_out_gets_401()
    {
        var anonymous = _app.CreateSessionClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/admin/access-log")).StatusCode);
    }

    // ── Append-only ──────────────────────────────────────────────────────

    [Fact]
    public async Task The_database_refuses_to_change_a_record_or_delete_one_inside_its_period()
    {
        var tom = await SignedInAsync(Tom);
        await tom.GetAsync("/api/v1/admin/users/u1");

        var update = await Assert.ThrowsAsync<PostgresException>(() =>
            Exec("""UPDATE staff_access_log SET "subjectUserIds" = '{}'"""));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, update.SqlState);

        var delete = await Assert.ThrowsAsync<PostgresException>(() => Exec("DELETE FROM staff_access_log"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, delete.SqlState);

        Assert.Single(await Records());
    }

    [Fact]
    public async Task The_retention_job_deletes_records_past_6_years_and_keeps_the_rest()
    {
        var now = Ids.Now();
        await Exec(
            """
            INSERT INTO staff_access_log (id, "actorUserId", what, "subjectUserIds", "createdAt") VALUES
              ('acc-old', 'u22', 'user', '{u1}', @old),
              ('acc-kept', 'u22', 'user', '{u1}', @kept)
            """, new { old = now.AddYears(-6).AddDays(-1), kept = now.AddYears(-6).AddDays(1) });

        await using var core = new CoreHost(db.ConnectionString);
        var report = await core.Get<IPrivacyRetention>().RunAsync(now);

        Assert.Empty(report.Failures);
        Assert.Equal(1, report.Counts[RetentionRules.StaffAccess.Name]);
        Assert.Equal("acc-kept", await One<string>("SELECT id FROM staff_access_log"));
    }

    [Fact]
    public async Task Records_survive_the_erasure_of_the_person_they_are_about()
    {
        var tom = await SignedInAsync(Tom);
        await tom.GetAsync("/api/v1/admin/users/u1");

        await using var core = new CoreHost(db.ConnectionString,
            services => services.AddSingleton<ISubscriptionProvider>(new FakeSubscriptions()));
        var (deleted, refusal) = await core.Get<IAdminUserService>().DeleteAsync(new("u22"), "u1", "Test of the access records");
        Assert.Null(refusal);
        Assert.Equal(AccountStatus.Deleted, deleted!.Status);

        Assert.Equal(["u1"], Assert.Single(await Records()).SubjectUserIds);
    }
}
