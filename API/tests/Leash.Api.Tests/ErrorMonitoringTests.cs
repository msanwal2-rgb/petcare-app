using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Services;
using Leash.Core.Services.Interfaces;

namespace Leash.Api.Tests;

/// <summary>
/// The Errors tab's reads and its one write (STATUS §3-MON, Phase 2): the
/// problems list, a problem with its occurrences, and resolving, ignoring
/// and reopening — admin only, every status change audited.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class ErrorMonitoringTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string Maya = "u1";
    private const string Daniel = "u2";
    private const string Priya = "u22";     // admin
    private const string Tom = "u23";       // support + finance

    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2030-04-10T12:00:00Z");

    private CoreHost _core = null!;
    private IMonitoringService _monitoring = null!;
    private IErrorLog _errors = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _core = new CoreHost(db.ConnectionString);
        _monitoring = _core.Get<IMonitoringService>();
        _errors = _core.Get<IErrorLog>();
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

    private static ErrorRecord Error(
        string at, string route = "/api/v1/pets/{id}", string type = "System.InvalidOperationException",
        string origin = ErrorOrigins.Server, string message = "boom", string? user = null) => new(
            DateTimeOffset.Parse(at), origin, "error", type, message,
            "   at Leash.Core.Services.PetService.GetAsync(String id) in X.cs:line 1", "GET", route, route, 500,
            user, null, "agent", "web", "", "trace", null);

    private async Task<string> SeedAsync(params ErrorRecord[] records)
    {
        foreach (var r in records) _errors.TryEnqueue(r);
        await _errors.FlushAsync();
        return ErrorFingerprint.Of(records[0]);
    }

    [Theory]
    [InlineData(Maya)]
    [InlineData(Tom)]
    public async Task Only_admins_read_or_change_errors(string caller)
    {
        var fingerprint = await SeedAsync(Error("2030-04-10T09:00:00Z"));

        Assert.Equal(AdminFailure.NotStaff,
            (await _monitoring.ListErrorGroupsAsync(caller, new ErrorGroupQuery(), Now)).Refusal!.Kind);
        Assert.Equal(AdminFailure.NotStaff,
            (await _monitoring.GetErrorGroupAsync(caller, fingerprint, new ErrorEventQuery())).Refusal!.Kind);
        Assert.Equal(AdminFailure.NotStaff,
            (await _monitoring.SetErrorStatusAsync(new StaffActor(caller), fingerprint, ErrorStatuses.Resolved)).Refusal!.Kind);
    }

    [Fact]
    public async Task Problems_list_by_last_seen_and_filter_by_status_origin_text_and_window()
    {
        var pets = await SeedAsync(Error("2030-04-10T09:00:00Z"), Error("2030-04-10T11:00:00Z"));
        var bookings = await SeedAsync(Error("2030-04-10T10:00:00Z", route: "/api/v1/bookings/{id}", message: "Booking clash"));
        var browser = await SeedAsync(Error("2030-04-08T10:00:00Z", origin: ErrorOrigins.Browser, type: "TypeError",
            route: "/booking/{id}", message: "x is undefined"));
        await _monitoring.SetErrorStatusAsync(new StaffActor(Priya), bookings, ErrorStatuses.Resolved);

        async Task<string[]> Fingerprints(Action<ErrorGroupQuery> filter)
        {
            var query = new ErrorGroupQuery();
            filter(query);
            var (page, _) = await _monitoring.ListErrorGroupsAsync(Priya, query, Now);
            return [.. page!.Items.Select(g => g.Fingerprint)];
        }

        Assert.Equal(new[] { pets, bookings, browser }, await Fingerprints(_ => { }));
        Assert.Equal(new[] { pets, browser }, await Fingerprints(q => q.Status = ErrorStatuses.Open));
        Assert.Equal(new[] { bookings }, await Fingerprints(q => q.Status = ErrorStatuses.Resolved));
        Assert.Equal(new[] { browser }, await Fingerprints(q => q.Origin = ErrorOrigins.Browser));
        Assert.Equal(new[] { bookings }, await Fingerprints(q => q.Q = "clash"));
        Assert.Equal(new[] { pets, bookings }, await Fingerprints(q => q.From = DateTimeOffset.Parse("2030-04-10T00:00:00Z")));

        var (all, _) = await _monitoring.ListErrorGroupsAsync(Priya, new ErrorGroupQuery(), Now);
        var first = all!.Items[0];
        Assert.Equal((2L, "/api/v1/pets/{id}", ErrorOrigins.Server), (first.EventCount, first.Route, first.Origin));
        Assert.Equal(3, all.Total);
    }

    [Fact]
    public async Task Problems_page_without_gaps_or_repeats()
    {
        var expected = new List<string>();
        for (var i = 0; i < 5; i++)
            expected.Insert(0, await SeedAsync(Error($"2030-04-10T0{i}:00:00Z", route: $"/api/v1/route{i}")));

        var seen = new List<string>();
        string? cursor = null;
        do
        {
            var (page, _) = await _monitoring.ListErrorGroupsAsync(Priya, new ErrorGroupQuery { Limit = 2, Cursor = cursor }, Now);
            seen.AddRange(page!.Items.Select(g => g.Fingerprint));
            cursor = page.NextCursor;
        } while (cursor is not null);

        Assert.Equal(expected, seen);
    }

    [Fact]
    public async Task A_problem_shows_its_occurrences_newest_first_and_who_it_hit()
    {
        var fingerprint = await SeedAsync(
            Error("2030-04-10T09:00:00Z", user: Maya),
            Error("2030-04-10T09:10:00Z", user: Maya),
            Error("2030-04-10T09:20:00Z", user: Daniel),
            Error("2030-04-10T09:30:00Z"));

        var (detail, refusal) = await _monitoring.GetErrorGroupAsync(Priya, fingerprint, new ErrorEventQuery { Limit = 3 });

        Assert.Null(refusal);
        Assert.Equal(2, detail!.UsersAffected);
        Assert.Equal(4, detail.Group.EventCount);
        Assert.Equal(new[] { "09:30", "09:20", "09:10" }, detail.Events.Select(e => e.OccurredAt.UtcDateTime.ToString("HH:mm")));
        Assert.Equal("daniel.reyes@example.com", detail.Events[1].User!.Email);
        Assert.NotNull(detail.NextCursor);

        var (older, _) = await _monitoring.GetErrorGroupAsync(Priya, fingerprint, new ErrorEventQuery { Limit = 3, Cursor = detail.NextCursor });
        Assert.Equal(new[] { "09:00" }, older!.Events.Select(e => e.OccurredAt.UtcDateTime.ToString("HH:mm")));
        Assert.Null(older.NextCursor);
    }

    [Fact]
    public async Task An_unknown_problem_is_not_found()
    {
        Assert.Equal(AdminFailure.NotFound,
            (await _monitoring.GetErrorGroupAsync(Priya, "nope", new ErrorEventQuery())).Refusal!.Kind);
        Assert.Equal(AdminFailure.NotFound,
            (await _monitoring.SetErrorStatusAsync(new StaffActor(Priya), "nope", ErrorStatuses.Resolved)).Refusal!.Kind);
    }

    [Fact]
    public async Task Resolving_ignoring_and_reopening_are_recorded_and_audited()
    {
        var fingerprint = await SeedAsync(Error("2030-04-10T09:00:00Z"));
        var priya = new StaffActor(Priya, "198.51.100.1");

        var (resolved, _) = await _monitoring.SetErrorStatusAsync(priya, fingerprint, ErrorStatuses.Resolved);
        Assert.Equal(ErrorStatuses.Resolved, resolved!.Status);
        Assert.NotNull(resolved.ResolvedAt);
        Assert.Equal("priya.raman@example.com", resolved.ResolvedBy!.Email);

        var (reopened, _) = await _monitoring.SetErrorStatusAsync(priya, fingerprint, ErrorStatuses.Open);
        Assert.Equal(ErrorStatuses.Open, reopened!.Status);
        Assert.Null(reopened.ResolvedAt);
        Assert.Null(reopened.ResolvedBy);

        var (ignored, _) = await _monitoring.SetErrorStatusAsync(priya, fingerprint, ErrorStatuses.Ignored);
        Assert.Equal(ErrorStatuses.Ignored, ignored!.Status);

        await using var conn = await db.DataSource.OpenConnectionAsync();
        var audit = (await conn.QueryAsync<(string Action, string Actor, string Ip)>(
            """
            SELECT action, "actorUserId", ip FROM admin_audit_log
            WHERE "targetType" = 'error_group' AND "targetId" = @fingerprint ORDER BY seq
            """, new { fingerprint })).ToArray();
        Assert.Equal(new[] { "error.resolve", "error.reopen", "error.ignore" }, audit.Select(a => a.Action));
        Assert.All(audit, a => Assert.Equal((Priya, "198.51.100.1"), (a.Actor, a.Ip)));
    }

    [Fact]
    public async Task Setting_the_status_it_already_has_changes_and_audits_nothing()
    {
        var fingerprint = await SeedAsync(Error("2030-04-10T09:00:00Z"));

        var (same, refusal) = await _monitoring.SetErrorStatusAsync(new StaffActor(Priya), fingerprint, ErrorStatuses.Open);

        Assert.Null(refusal);
        Assert.Equal(ErrorStatuses.Open, same!.Status);
        await using var conn = await db.DataSource.OpenConnectionAsync();
        Assert.Equal(0, await conn.ExecuteScalarAsync<long>(
            "SELECT count(*) FROM admin_audit_log WHERE \"targetType\" = 'error_group'"));
    }
}
