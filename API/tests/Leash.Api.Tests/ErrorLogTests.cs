using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Services;
using Leash.Core.Services.Interfaces;

namespace Leash.Api.Tests;

/// <summary>
/// The error log's write side (STATUS §3-MON, Phase 2): what makes two
/// occurrences the same problem (the fingerprint), what is scrubbed before
/// anything is stored, how a batch lands as occurrences plus one group per
/// problem, when a resolved problem reopens — and the bounded queue.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class ErrorLogTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string ServerStack =
        """
           at Leash.Core.Services.PetService.GetAsync(String id) in D:\build\Leash.Core\Services\PetService.cs:line 42
           at Leash.Api.Controllers.PetsController.Get(String id) in D:\build\Leash.Api\Controllers\PetsController.cs:line 18
        """;

    private CoreHost _core = null!;
    private IErrorLog _errors = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _core = new CoreHost(db.ConnectionString);
        _errors = _core.Get<IErrorLog>();
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

    private static ErrorRecord Error(
        string at = "2030-04-10T09:00:00Z",
        string type = "System.InvalidOperationException",
        string message = "Pet p1 not found",
        string stack = ServerStack,
        string route = "/api/v1/pets/{id}",
        string origin = ErrorOrigins.Server,
        string path = "/api/v1/pets/p1",
        string? user = null) => new(
            DateTimeOffset.Parse(at), origin, "error", type, message, stack, "GET", route, path, 500,
            user, "198.51.100.9", "test-agent", "web", "", "trace-1", null);

    // ── The fingerprint ──────────────────────────────────────────────────

    [Fact]
    public void The_same_problem_with_different_ids_and_line_numbers_is_one_fingerprint()
    {
        var a = Error(message: "Pet p1 not found");
        var b = Error(message: "Pet p_8f2c not found", stack: ServerStack.Replace("line 42", "line 57"));

        Assert.Equal(ErrorFingerprint.Of(a), ErrorFingerprint.Of(b));
    }

    [Fact]
    public void A_different_type_route_or_place_in_our_code_is_a_different_problem()
    {
        var a = Error();

        Assert.NotEqual(ErrorFingerprint.Of(a), ErrorFingerprint.Of(Error(type: "System.NullReferenceException")));
        Assert.NotEqual(ErrorFingerprint.Of(a), ErrorFingerprint.Of(Error(route: "/api/v1/bookings/{id}")));
        Assert.NotEqual(ErrorFingerprint.Of(a), ErrorFingerprint.Of(Error(
            stack: ServerStack.Replace("PetService.GetAsync", "PetService.DeleteAsync"))));
    }

    [Fact]
    public void Framework_frames_and_async_state_machine_numbers_do_not_split_a_problem()
    {
        var direct = Error(stack: "   at Leash.Core.Services.PetService.<GetAsync>d__5.MoveNext() in X.cs:line 3");
        var viaLinq = Error(stack:
            """
               at System.Linq.Enumerable.First[TSource](IEnumerable`1 source)
               at Leash.Core.Services.PetService.<GetAsync>d__12.MoveNext() in X.cs:line 9
            """);

        Assert.Equal(ErrorFingerprint.Of(direct), ErrorFingerprint.Of(viaLinq));
    }

    [Fact]
    public void A_browser_problem_survives_a_new_build_and_a_different_browser()
    {
        var chrome = Error(origin: ErrorOrigins.Browser, type: "TypeError", route: "/booking/{id}",
            message: "Cannot read properties of undefined (reading 'name')",
            stack: "TypeError: Cannot read properties of undefined\n    at PetCard (http://localhost:5173/assets/index-AbC12345.js:1:2000)");
        var nextBuild = chrome with
        {
            StackTrace = "TypeError: x\n    at PetCard (https://leash.example/assets/index-QQq99_9z.js:1:4100)",
        };
        var firefox = chrome with
        {
            StackTrace = "PetCard@https://leash.example/assets/index-Zz00aa11.js:1:900\nrender@https://leash.example/assets/vendor.js:2:10",
        };

        Assert.Equal(ErrorFingerprint.Of(chrome), ErrorFingerprint.Of(nextBuild));
        Assert.Equal(ErrorFingerprint.Of(chrome), ErrorFingerprint.Of(firefox));
    }

    [Fact]
    public void Without_a_stack_the_message_decides_with_its_numbers_and_ids_ignored()
    {
        var a = Error(stack: "", message: "Expected 3 items for order o12");
        var b = Error(stack: "", message: "Expected 7 items for order o_9a");

        Assert.Equal(ErrorFingerprint.Of(a), ErrorFingerprint.Of(b));
    }

    [Fact]
    public void The_title_is_the_short_type_and_the_first_line_of_the_message()
    {
        Assert.Equal("InvalidOperationException: Pet p1 not found",
            ErrorFingerprint.Title(Error(message: "Pet p1 not found\nmore detail")));
        Assert.Equal("Something odd", ErrorFingerprint.Title(Error(type: "", message: "Something odd")));
    }

    // ── Scrubbing ────────────────────────────────────────────────────────

    [Fact]
    public void Emails_tokens_and_passwords_are_scrubbed_from_any_text()
    {
        var dirty = "for maya.chen@example.com: Bearer abc.def-123 token=s3cr3tvalue&x=1 password: hunter2 " +
                    "jwt eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ1MSJ9.c2lnbmF0dXJl key 9f86d081884c7d659a2feaa0c55ad015a3bf4f1b";

        var clean = ErrorScrubber.Clean(dirty, 2_000);

        foreach (var secret in new[] { "maya.chen", "abc.def-123", "s3cr3tvalue", "hunter2", "eyJhbGci", "9f86d081884c" })
            Assert.DoesNotContain(secret, clean);
        Assert.Contains("[email]", clean);
        Assert.Contains("x=1", clean);
    }

    [Fact]
    public void Long_text_is_cut_short()
        => Assert.True(ErrorScrubber.Clean(new string('x', 5_000), 2_000).Length <= 2_001);

    // ── Writing ──────────────────────────────────────────────────────────

    private async Task<(long Events, long Groups)> CountsAsync()
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        return (await conn.ExecuteScalarAsync<long>("SELECT count(*) FROM error_events"),
                await conn.ExecuteScalarAsync<long>("SELECT count(*) FROM error_groups"));
    }

    private sealed record GroupRow(string Status, long EventCount, DateTimeOffset FirstSeenAt, DateTimeOffset LastSeenAt,
        DateTimeOffset? ResolvedAt, string Title, string Origin);

    private async Task<GroupRow> GroupAsync(string fingerprint)
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        return await conn.QuerySingleAsync<GroupRow>(
            """
            SELECT status AS "Status", "eventCount" AS "EventCount", "firstSeenAt" AS "FirstSeenAt",
                   "lastSeenAt" AS "LastSeenAt", "resolvedAt" AS "ResolvedAt", title AS "Title", origin AS "Origin"
            FROM error_groups WHERE fingerprint = @fingerprint
            """, new { fingerprint });
    }

    [Fact]
    public async Task A_flush_writes_each_occurrence_and_one_group_per_problem()
    {
        _errors.TryEnqueue(Error(at: "2030-04-10T09:05:00Z", message: "Pet p2 not found"));
        _errors.TryEnqueue(Error(at: "2030-04-10T09:00:00Z", message: "Pet p1 not found"));
        _errors.TryEnqueue(Error(at: "2030-04-10T09:10:00Z", message: "Pet p3 not found"));
        _errors.TryEnqueue(Error(at: "2030-04-10T09:01:00Z", route: "/api/v1/bookings/{id}"));

        Assert.Equal(4, await _errors.FlushAsync());

        Assert.Equal((4L, 2L), await CountsAsync());
        var group = await GroupAsync(ErrorFingerprint.Of(Error()));
        Assert.Equal(("open", 3L), (group.Status, group.EventCount));
        Assert.Equal(DateTimeOffset.Parse("2030-04-10T09:00:00Z"), group.FirstSeenAt);
        Assert.Equal(DateTimeOffset.Parse("2030-04-10T09:10:00Z"), group.LastSeenAt);
        Assert.Equal("InvalidOperationException: Pet p3 not found", group.Title);   // the latest wording
        Assert.Equal(ErrorOrigins.Server, group.Origin);
    }

    [Fact]
    public async Task Secrets_are_scrubbed_before_anything_is_stored()
    {
        _errors.TryEnqueue(Error(
            message: "Login for maya.chen@example.com failed with password=hunter2",
            stack: ServerStack + "\n   token=abcdef123456",
            path: "/api/v1/pets/p1?token=[redacted]"));
        await _errors.FlushAsync();

        await using var conn = await db.DataSource.OpenConnectionAsync();
        var leaked = await conn.ExecuteScalarAsync<long>(
            """
            SELECT count(*) FROM error_events e
            WHERE row_to_json(e)::text ILIKE '%maya.chen%' OR row_to_json(e)::text ILIKE '%hunter2%'
               OR row_to_json(e)::text ILIKE '%abcdef123456%'
            """);
        Assert.Equal(0, leaked);
        Assert.Equal(0, await conn.ExecuteScalarAsync<long>(
            "SELECT count(*) FROM error_groups WHERE title ILIKE '%maya.chen%' OR title ILIKE '%hunter2%'"));
    }

    [Fact]
    public async Task A_resolved_problem_reopens_only_when_it_happens_after_the_resolution()
    {
        var fingerprint = ErrorFingerprint.Of(Error());
        _errors.TryEnqueue(Error(at: "2030-04-10T09:00:00Z"));
        await _errors.FlushAsync();

        await using (var conn = await db.DataSource.OpenConnectionAsync())
            await conn.ExecuteAsync(
                "UPDATE error_groups SET status = 'resolved', \"resolvedAt\" = '2030-04-10T10:00:00Z', \"resolvedBy\" = 'u22' WHERE fingerprint = @fingerprint",
                new { fingerprint });

        // Queued before the fix shipped: still resolved.
        _errors.TryEnqueue(Error(at: "2030-04-10T09:30:00Z"));
        await _errors.FlushAsync();
        Assert.Equal("resolved", (await GroupAsync(fingerprint)).Status);

        // After it: back to open, the resolution cleared.
        _errors.TryEnqueue(Error(at: "2030-04-10T11:00:00Z"));
        await _errors.FlushAsync();
        var group = await GroupAsync(fingerprint);
        Assert.Equal(("open", 3L), (group.Status, group.EventCount));
        Assert.Null(group.ResolvedAt);
    }

    [Fact]
    public async Task An_ignored_problem_stays_ignored_but_keeps_counting()
    {
        var fingerprint = ErrorFingerprint.Of(Error());
        _errors.TryEnqueue(Error(at: "2030-04-10T09:00:00Z"));
        await _errors.FlushAsync();
        await using (var conn = await db.DataSource.OpenConnectionAsync())
            await conn.ExecuteAsync("UPDATE error_groups SET status = 'ignored' WHERE fingerprint = @fingerprint", new { fingerprint });

        _errors.TryEnqueue(Error(at: "2030-04-10T12:00:00Z"));
        await _errors.FlushAsync();

        var group = await GroupAsync(fingerprint);
        Assert.Equal(("ignored", 2L), (group.Status, group.EventCount));
    }

    [Fact]
    public async Task A_full_queue_drops_and_counts_instead_of_waiting()
    {
        await using var core = new CoreHost(db.ConnectionString, settings: new Dictionary<string, string?>
        {
            ["Telemetry:Errors:QueueCapacity"] = "1",
        });
        var errors = core.Get<IErrorLog>();

        Assert.True(errors.TryEnqueue(Error()));
        Assert.False(errors.TryEnqueue(Error()));
        Assert.Equal(1, errors.Dropped);
        Assert.Equal(1, await errors.FlushAsync());
    }
}
