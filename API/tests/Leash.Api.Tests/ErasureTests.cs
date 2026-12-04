using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Payments;
using Leash.Core.Persistence;
using Leash.Core.Privacy;
using Leash.Core.Repositories;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// The "everything account" (GDPR_PLAN.md Phase 3): one person with a row in
/// every place the personal data map says erasure reaches — owner, caretaker,
/// vet, shelter and adoption applicant at once — and what is left afterwards,
/// table by table. Then the ways it can go wrong: a crash mid-job, a step run
/// twice, the payment provider down, data verification finds left behind.
/// </summary>
internal static class EverythingAccount
{
    public const string Id = "ux";
    public const string Email = "erase.me@example.com";
    public const string Password = "leashdemo123";

    /// <summary>
    /// Rows are cloned from the demo seed and given this person's ids, so the
    /// test does not restate every NOT NULL column of every table.
    /// </summary>
    public static async Task SeedAsync(string connectionString, string id = Id, string email = Email)
    {
        await using var conn = new NpgsqlConnection(connectionString);

        async Task Clone(string table, string sourceWhere, object overrides)
            => await conn.ExecuteAsync(
                $"""
                INSERT INTO {table}
                SELECT (jsonb_populate_record(NULL::{table}, to_jsonb(t) || @json::jsonb)).*
                FROM {table} t WHERE {sourceWhere} LIMIT 1
                """,
                new { json = JsonSerializer.Serialize(overrides) });

        await Clone("users", "id = 'u1'", new Dictionary<string, object?>
        {
            ["id"] = id, ["name"] = "Erin Ashby", ["email"] = email, ["phone"] = "(512) 555-0100",
            ["roles"] = new[] { "owner", "caretaker", "vet", "shelter" }, ["googleId"] = $"g-{id}",
            ["stripeCustomerId"] = $"cus_{id}", ["suspendedReason"] = "Shouted at a vet", ["status"] = "active",
        });

        await Clone("pets", "id = 'p1'", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-p1", ["ownerId"] = id, ["name"] = "Pickles", ["behaviorNotes"] = "Bites the mailman",
            ["vetName"] = "Dr Who", ["vetPhone"] = "555-0101", ["allergies"] = new[] { "chicken" }, ["medications"] = new[] { "Apoquel" },
        });
        await Clone("pets", "id = 'p1'", new Dictionary<string, object?> { ["id"] = $"{id}-p2", ["ownerId"] = id, ["name"] = "Waffles" });
        await Clone("pets", "id = 'p1'", new Dictionary<string, object?> { ["id"] = $"{id}-p3", ["ownerId"] = id, ["name"] = "Mango" });

        await Clone("medical_records", "true", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-m1", ["petId"] = $"{id}-p1", ["authorUserId"] = id, ["appointmentId"] = null,
            ["title"] = "Pickles allergy", ["details"] = "Rash after chicken",
        });
        await Clone("medical_records", "true", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-m2", ["petId"] = $"{id}-p2", ["authorUserId"] = "u17", ["appointmentId"] = null,
        });

        // A finished booking with caretaker c1 (u7), and its thread.
        await Clone("bookings", "id = 'b1'", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-b1", ["ownerId"] = id, ["caretakerId"] = "c1", ["petIds"] = new[] { $"{id}-p2" },
            ["status"] = "completed", ["notes"] = "Waffles hates thunder",
        });
        await Clone("messages", "true", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-msg1", ["bookingId"] = $"{id}-b1", ["fromUserId"] = id, ["body"] = "Call me on 555-0100",
        });
        await Clone("messages", "true", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-msg2", ["bookingId"] = $"{id}-b1", ["fromUserId"] = "u7", ["body"] = "Will do",
        });

        // A review the person wrote, and one written about them as a provider.
        await Clone("reviews", "true", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-r1", ["bookingId"] = $"{id}-b1", ["kind"] = "booking", ["fromUserId"] = id, ["toUserId"] = "u7",
            ["rating"] = 5, ["comment"] = "Great with Waffles",
        });
        await Clone("reviews", "true", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-r2", ["bookingId"] = $"{id}-b-other", ["kind"] = "booking", ["fromUserId"] = "u1", ["toUserId"] = id,
            ["rating"] = 4, ["comment"] = "Erin was lovely",
        });

        // A finished visit with vet v1 (u17), for the pet with the health record.
        await Clone("vet_appointments", "true", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-a1", ["ownerId"] = id, ["vetId"] = "v1", ["petId"] = $"{id}-p1", ["status"] = "completed",
            ["reason"] = "Pickles limps", ["symptoms"] = new[] { "limping" }, ["notes"] = "Left hind leg",
        });

        // Provider profiles of every kind, with what hangs off them.
        await Clone("caretaker_profiles", "id = 'c1'", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-c", ["userId"] = id, ["bio"] = "Erin loves dogs", ["rating"] = 4.0, ["reviewCount"] = 1,
        });
        await Clone("pricing_entries", "\"caretakerId\" = 'c1'", new Dictionary<string, object?> { ["id"] = $"{id}-pr1", ["caretakerId"] = $"{id}-c" });
        await Clone("availability_days", "true", new Dictionary<string, object?> { ["id"] = $"{id}-av1", ["caretakerId"] = $"{id}-c" });
        await Clone("vet_profiles", "id = 'v1'", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-v", ["userId"] = id, ["clinicName"] = "Ashby Vets", ["licenseNumber"] = "LX-1", ["clinicPhone"] = "555-0102",
        });
        await Clone("vet_availability_days", "true", new Dictionary<string, object?> { ["id"] = $"{id}-vav1", ["vetId"] = $"{id}-v" });
        await Clone("shelter_profiles", "id = 'sh1'", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-sh", ["userId"] = id, ["name"] = "Ashby Rescue", ["email"] = "rescue@ashby.example", ["phone"] = "555-0103",
        });
        await Clone("adoption_listings", "true", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-l1", ["shelterId"] = $"{id}-sh", ["petId"] = $"{id}-p3", ["status"] = "available", ["story"] = "Mango was found by the river",
        });

        // An adoption they applied for, decided.
        await Clone("adoption_applications", "true", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-ap1", ["applicantId"] = id, ["shelterId"] = "sh1", ["status"] = "completed",
            ["householdAdults"] = 2, ["householdChildren"] = 1, ["hasOtherPets"] = true, ["otherPetsNotes"] = "A cat called Tom",
            ["homeType"] = "house", ["fencedYard"] = true, ["ownsHome"] = true, ["hoursAlonePerDay"] = 3,
            ["experience"] = "Raised dogs", ["message"] = "Please pick us", ["decisionNote"] = "Lovely family",
        });

        // A delivered order: kept by law, but not its delivery note.
        await Clone("orders", "true", new Dictionary<string, object?>
        {
            ["id"] = $"{id}-o1", ["userId"] = id, ["status"] = "delivered", ["deliveryInstructions"] = "Leave by the gnome", ["shipName"] = "Erin Ashby",
        });

        await conn.ExecuteAsync(
            """
            INSERT INTO notifications (id, "userId", kind, title, body, href, "readAt", "createdAt")
            VALUES (@id || '-n1', @id, 'booking_accepted', 'Booking accepted', 'Waffles is booked', '/dashboard', NULL, now());

            INSERT INTO refresh_tokens (id, "userId", "tokenHash", "issuedAt", "expiresAt", "revokedAt", "replacedById", "userAgent")
            VALUES (@id || '-rt1', @id, 'hash-' || @id, now(), now() + interval '30 days', NULL, NULL, 'Firefox');

            INSERT INTO verification_tokens (id, identifier, "tokenHash", type, "expiresAt", "createdAt")
            VALUES (@id || '-vt1', @id, 'vhash-' || @id, 'verify_email', now() + interval '1 day', now());

            INSERT INTO activity_events ("occurredAt", "actorUserId", "actorRole", action, category, "targetType", "targetId",
                                         "subjectUserId", summary, metadata, ip, source, "requestId")
            VALUES
              (now() - interval '1 day', @id, 'owner', 'pet.created', 'pet', 'pet', @id || '-p1', NULL,
               '{actor} added Pickles (dog)', '{"species":"dog"}', '203.0.113.9', 'web', ''),
              (now() - interval '1 day', 'u7', 'caretaker', 'booking.accepted', 'booking', 'booking', @id || '-b1', @id,
               '{actor} accepted {subject}''s booking', NULL, '198.51.100.7', 'web', ''),
              (now() - interval '1 day', @id, 'owner', 'application.submitted', 'adoption', 'adoption_application', @id || '-ap1', 'u24',
               '{actor} applied to {subject} to adopt Biscuit', NULL, '203.0.113.9', 'web', '');

            INSERT INTO admin_audit_log (id, "actorUserId", action, "targetType", "targetId", summary, metadata, ip, "createdAt")
            VALUES (@id || '-au1', 'u22', 'user.suspend', 'user', @id, 'Suspended account ' || @id,
                    '{"reason": "Shouted at a vet"}', '203.0.113.7', now() - interval '2 days');
            """, new { id });
    }
}

[Collection(DatabaseCollection.Name)]
public sealed class ErasureTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string X = EverythingAccount.Id;
    private static readonly StaffActor Admin = new("u22", "203.0.113.7");

    private CoreHost _core = null!;
    private FakeSubscriptions _stripe = null!;
    private IErasureService _erasure = null!;
    private IErasureRunner _runner = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        await EverythingAccount.SeedAsync(db.ConnectionString);
        _stripe = new FakeSubscriptions();
        _core = new CoreHost(db.ConnectionString, services => services.AddSingleton<ISubscriptionProvider>(_stripe));
        _erasure = _core.Get<IErasureService>();
        _runner = _core.Get<IErasureRunner>();
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

    private async Task<T> One<T>(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return await conn.QuerySingleAsync<T>(sql, args ?? new { id = X });
    }

    private async Task<int> Count(string sql) => await One<int>(sql);

    private async Task<IEnumerable<T>> QueryAsync<T>(string sql)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return await conn.QueryAsync<T>(sql);
    }

    private async Task Exec(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        await conn.ExecuteAsync(sql, args ?? new { id = X });
    }

    private Task<(ErasureJobDto? Job, string? CancelLink, ErasureRefusal? Refusal)> Ask(string when, string? password = EverythingAccount.Password)
        => _erasure.RequestAsync(X, new ErasureRequest(password, when));

    private static string TokenOf(string link) => Uri.UnescapeDataString(new Uri(link).Fragment.TrimStart('#')["token=".Length..]);

    // ── The everything account ───────────────────────────────────────────

    [Fact]
    public async Task Everything_the_map_says_goes_is_gone_and_everything_it_keeps_is_kept()
    {
        // Two privacy requests (Phase 4): one from the account, one written in
        // from the same address before the person was matched to it.
        await Exec(
            """
            INSERT INTO privacy_requests (id, "userId", "contactEmail", type, channel, details, "receivedAt", "dueAt",
                                          status, "createdBy", "createdAt")
            VALUES ('prq-1', @id, @email, 'rectification', 'self_service', 'My vet is Dr Who', now(), now() + interval '1 month',
                    'completed', @id, now()),
                   ('prq-2', NULL, upper(@email), 'access', 'email', 'Send me everything', now(), now() + interval '1 month',
                    'open', 'u22', now())
            """, new { id = X, email = EverythingAccount.Email });
        await Exec("""UPDATE users SET "pendingEmail" = 'erin.next@example.com' WHERE id = @id""");

        var (job, _, refusal) = await Ask(ErasureWhen.Now);
        Assert.Null(refusal);
        Assert.Equal(ErasureJobStatuses.Completed, job!.Status);
        Assert.All(job.Steps, s => Assert.Equal(ErasureStepStatuses.Done, s.Status));

        // users: scrubbed and kept, because retained records point at it.
        var user = await One<(string Status, string Name, string Email, string Phone, string? Hash, string? Google, string? Customer, string Reason, string Avatar)>(
            """SELECT status, name, email, phone, "passwordHash", "googleId", "stripeCustomerId", "suspendedReason", "avatarUrl" FROM users WHERE id = @id""");
        Assert.Equal(AccountStatus.Deleted, user.Status);
        Assert.Equal("Deleted account", user.Name);
        Assert.Equal($"deleted+{X}@removed.invalid", user.Email);
        Assert.Equal("", user.Phone);
        Assert.Null(user.Hash);
        Assert.Null(user.Google);
        Assert.Null(user.Customer);
        Assert.Equal("", user.Reason);
        Assert.Equal("", user.Avatar);
        Assert.Equal([$"cus_{X}"], _stripe.CustomersDeleted);
        Assert.Null(await One<string?>("""SELECT "pendingEmail" FROM users WHERE id = @id"""));

        // pets: deleted, except the one a vet appointment points at, kept empty.
        Assert.Equal(1, await Count("""SELECT count(*)::int FROM pets WHERE "ownerId" = @id"""));
        var kept = await One<(string Name, string Notes, string Vet, string[] Allergies)>(
            """SELECT name, "behaviorNotes", "vetName", COALESCE(allergies, '{}') FROM pets WHERE id = @id || '-p1'""");
        Assert.Equal(("A pet", "", ""), (kept.Name, kept.Notes, kept.Vet));
        Assert.Empty(kept.Allergies);
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM medical_records WHERE id LIKE @id || '-%'"""));

        // bookings and the thread: kept for the caretaker, the person's words gone.
        Assert.Equal("", await One<string>("""SELECT notes FROM bookings WHERE id = @id || '-b1'"""));
        Assert.Equal("Message deleted", await One<string>("""SELECT body FROM messages WHERE id = @id || '-msg1'"""));
        Assert.Equal("Will do", await One<string>("""SELECT body FROM messages WHERE id = @id || '-msg2'"""));

        // reviews: their stars stay without words; reviews about them go.
        Assert.Equal((5, ""), await One<(int, string)>("""SELECT rating, comment FROM reviews WHERE id = @id || '-r1'"""));
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM reviews WHERE "toUserId" = @id"""));

        // the vet keeps the visit, without the owner's words.
        var visit = await One<(string Reason, string[] Symptoms, string Notes)>(
            """SELECT reason, COALESCE(symptoms, '{}'), notes FROM vet_appointments WHERE id = @id || '-a1'""");
        Assert.Equal(("", ""), (visit.Reason, visit.Notes));
        Assert.Empty(visit.Symptoms);

        // profiles: emptied, rows kept; what hangs off them deleted.
        Assert.Equal(("", 0.0), await One<(string, double)>("""SELECT bio, rating FROM caretaker_profiles WHERE "userId" = @id"""));
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM pricing_entries WHERE "caretakerId" = @id || '-c'"""));
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM availability_days WHERE "caretakerId" = @id || '-c'"""));
        Assert.Equal(("", ""), await One<(string, string)>("""SELECT "clinicName", "licenseNumber" FROM vet_profiles WHERE "userId" = @id"""));
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM vet_availability_days WHERE "vetId" = @id || '-v'"""));
        Assert.Equal(("Deleted account", "", ""), await One<(string, string, string)>("""SELECT name, email, phone FROM shelter_profiles WHERE "userId" = @id"""));
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM adoption_listings WHERE "shelterId" = @id || '-sh'"""));

        // the shelter keeps the outcome; the answers are gone (D6, U7).
        var application = await One<(string Status, int Adults, string Experience, string Message, string Note, string Other)>(
            """SELECT status, "householdAdults", experience, message, "decisionNote", "otherPetsNotes" FROM adoption_applications WHERE id = @id || '-ap1'""");
        Assert.Equal(("completed", 0, "", "", "", ""), application);

        // orders: kept by law (D3), all but the delivery note.
        Assert.Equal(("", "Erin Ashby"), await One<(string, string)>("""SELECT "deliveryInstructions", "shipName" FROM orders WHERE id = @id || '-o1'"""));

        // the person's own rows elsewhere.
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM notifications WHERE "userId" = @id"""));
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM refresh_tokens WHERE "userId" = @id"""));
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM verification_tokens WHERE identifier = @id"""));

        // the logs: no address, no pet's name, no staff note.
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM activity_events WHERE ("actorUserId" = @id OR "subjectUserId" = @id) AND ip IS NOT NULL"""));
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM activity_events WHERE summary LIKE '%Pickles%' OR summary LIKE '%Biscuit%' AND "actorUserId" = @id"""));
        Assert.Equal("{actor} added a pet", await One<string>("""SELECT summary FROM activity_events WHERE action = 'pet.created' AND "actorUserId" = @id"""));
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM admin_audit_log WHERE "targetId" = @id AND metadata ? 'reason' AND "createdAt" < now() - interval '1 day'"""));

        // privacy requests: what was asked and how it was answered stays (D15); the address and words go.
        Assert.Equal(
            [("prq-1", "", "", "rectification"), ("prq-2", "", "", "access")],
            (await QueryAsync<(string, string, string, string)>(
                """SELECT id, "contactEmail", details, type FROM privacy_requests ORDER BY id""")).ToArray());

        // the record that it happened, and the one email.
        Assert.Null(await One<string?>("""SELECT "notifyEmail" FROM erasure_jobs WHERE "userId" = @id"""));
        Assert.Equal(1, await Count("""SELECT count(*)::int FROM activity_events WHERE action = 'user.erased' AND "subjectUserId" = @id"""));
        var mail = Assert.Single(_core.Mailer.Sent);
        Assert.Equal((EverythingAccount.Email, "Your Leash account has been deleted"), (mail.To, mail.Subject));
        Assert.DoesNotContain("Pickles", mail.Text);
    }

    [Fact]
    public async Task Other_parties_keep_a_working_view()
    {
        await Ask(ErasureWhen.Now);

        // The caretaker still has the booking on their list, the thread reads,
        // and their own words are untouched.
        var bookings = _core.Get<IBookingService>();
        var page = await bookings.ListForCaretakerAsync("u7", "c1", null, 100);
        Assert.Contains(page!.Items, b => b.Id == $"{X}-b1");
        Assert.Equal("Will do", await One<string>("""SELECT body FROM messages WHERE id = @id || '-msg2'"""));

        // The public projection of the account is gone, not a husk.
        Assert.Null(await _core.Get<IUserService>().GetPublicAsync(X));
        Assert.Null(await _core.Get<ICaretakerService>().GetAsync($"{X}-c"));
        Assert.Null(await _core.Get<IVetService>().GetAsync($"{X}-v"));
        Assert.Null(await _core.Get<IShelterService>().GetAsync($"{X}-sh"));
    }

    // ── Restricted at once ───────────────────────────────────────────────

    [Fact]
    public async Task A_window_restricts_at_once_and_hides_the_account_until_the_work_starts()
    {
        var (job, link, refusal) = await Ask(ErasureWhen.InSevenDays);
        Assert.Null(refusal);
        Assert.Equal(ErasureJobStatuses.Scheduled, job!.Status);
        Assert.NotNull(link);
        Assert.Contains("/cancel-deletion#token=", link);

        Assert.Equal(AccountStatus.RestrictedForErasure, await One<string>("SELECT status FROM users WHERE id = @id"));
        Assert.NotNull(await One<DateTimeOffset?>("""SELECT "revokedAt" FROM refresh_tokens WHERE "userId" = @id"""));
        Assert.Null(await _core.Get<ICaretakerService>().GetAsync($"{X}-c"));
        Assert.Null(await _core.Get<IAdoptionListingService>().GetAsync(null, $"{X}-l1"));

        // Nobody can start new work with them meanwhile.
        var booking = await _core.Get<IBookingService>().CreateAsync("u1", new CreateBookingRequest(
            $"{X}-c", ["p1"], ServiceTypes.Boarding, Ids.Now().AddDays(10), Ids.Now().AddDays(11), ""));
        Assert.Equal(BookingFailure.CaretakerNotFound, booking.Failure);

        // Not due for a week: the worker leaves it alone, and nothing is touched.
        Assert.Equal(0, await _runner.RunDueAsync(Ids.Now()));
        Assert.Equal("Call me on 555-0100", await One<string>("""SELECT body FROM messages WHERE id = @id || '-msg1'"""));

        // The email carries the way back.
        var mail = Assert.Single(_core.Mailer.Sent);
        Assert.Contains("/cancel-deletion#token=", mail.Text);
    }

    [Fact]
    public async Task The_emailed_link_cancels_inside_the_window_and_gives_the_account_back()
    {
        var (_, link, _) = await Ask(ErasureWhen.InSevenDays);
        var token = TokenOf(link!);

        Assert.Equal(CancelErasureOutcome.Cancelled, await _erasure.CancelByTokenAsync(token));
        Assert.Equal(AccountStatus.Active, await One<string>("SELECT status FROM users WHERE id = @id"));
        var job = await One<(string Status, string? Email)>("""SELECT status, "notifyEmail" FROM erasure_jobs WHERE "userId" = @id""");
        Assert.Equal((ErasureJobStatuses.Cancelled, (string?)null), job);
        Assert.Equal(1, await Count("""SELECT count(*)::int FROM activity_events WHERE action = 'user.erasure_cancelled' AND "actorUserId" = @id"""));

        // Single use.
        Assert.Equal(CancelErasureOutcome.InvalidLink, await _erasure.CancelByTokenAsync(token));
        Assert.Equal(CancelErasureOutcome.InvalidLink, await _erasure.CancelByTokenAsync("not-a-token"));
    }

    [Fact]
    public async Task Once_the_work_has_started_the_link_is_too_late()
    {
        var (_, link, _) = await Ask(ErasureWhen.InSevenDays);
        await Exec("""UPDATE erasure_steps SET attempts = 1 WHERE step = 'activity-literals'""");

        Assert.Equal(CancelErasureOutcome.TooLate, await _erasure.CancelByTokenAsync(TokenOf(link!)));
        Assert.Equal(AccountStatus.RestrictedForErasure, await One<string>("SELECT status FROM users WHERE id = @id"));
    }

    [Fact]
    public async Task When_the_window_runs_out_the_worker_erases()
    {
        await Ask(ErasureWhen.InSevenDays);
        await Exec("""UPDATE erasure_jobs SET "dueAt" = now() - interval '1 minute', "nextAttemptAt" = now() - interval '1 minute'""");

        Assert.Equal(1, await _runner.RunDueAsync(Ids.Now()));
        Assert.Equal(ErasureJobStatuses.Completed, await One<string>("""SELECT status FROM erasure_jobs WHERE "userId" = @id"""));
        Assert.Equal(AccountStatus.Deleted, await One<string>("SELECT status FROM users WHERE id = @id"));
    }

    // ── Re-authentication and blockers ───────────────────────────────────

    [Fact]
    public async Task A_wrong_password_changes_nothing()
    {
        var (_, _, refusal) = await Ask(ErasureWhen.Now, "not-my-password");
        Assert.Equal(ErasureFailure.WrongPassword, refusal!.Kind);
        Assert.Equal(ErasureFailure.WrongPassword, (await Ask(ErasureWhen.Now, null)).Refusal!.Kind);
        Assert.Equal(AccountStatus.Active, await One<string>("SELECT status FROM users WHERE id = @id"));
        Assert.Equal(0, await Count("SELECT count(*)::int FROM erasure_jobs"));
    }

    [Fact]
    public async Task Without_a_password_only_a_recent_sign_in_will_do()
    {
        await Exec("""UPDATE users SET "passwordHash" = NULL, "lastLoginAt" = now() - interval '1 hour' WHERE id = @id""");
        Assert.Equal(ErasureFailure.SignInAgain, (await Ask(ErasureWhen.Now, null)).Refusal!.Kind);
        Assert.False((await _erasure.OverviewAsync(X))!.RecentSignIn);

        await Exec("""UPDATE users SET "lastLoginAt" = now() - interval '2 minutes' WHERE id = @id""");
        Assert.Equal("recent_sign_in", (await _erasure.OverviewAsync(X))!.Confirm);
        Assert.Null((await Ask(ErasureWhen.Now, null)).Refusal);
    }

    [Fact]
    public async Task Live_work_blocks_the_person_and_says_what_to_do()
    {
        await Exec("""UPDATE bookings SET status = 'accepted' WHERE id = @id || '-b1'""");
        await Exec("""UPDATE orders SET status = 'shipped' WHERE id = @id || '-o1'""");

        var overview = await _erasure.OverviewAsync(X);
        Assert.Equal(["booking", "order"], overview!.Blockers.Select(b => b.Kind));

        var (_, _, refusal) = await Ask(ErasureWhen.Now);
        Assert.Equal(ErasureFailure.Blocked, refusal!.Kind);
        Assert.Equal(["booking", "order"], refusal.Blockers!.Select(b => b.Kind));
        Assert.Equal(AccountStatus.Active, await One<string>("SELECT status FROM users WHERE id = @id"));
    }

    [Fact]
    public async Task An_admin_overrides_blockers_only_with_a_reason_and_the_reason_is_kept()
    {
        await Exec("""UPDATE bookings SET status = 'accepted' WHERE id = @id || '-b1'""");
        var users = _core.Get<IAdminUserService>();

        var (_, refused) = await users.DeleteAsync(Admin, X);
        Assert.Equal(AdminFailure.Conflict, refused!.Kind);
        Assert.Equal("booking", Assert.Single(refused.Blockers!).Kind);

        var (deleted, refusal) = await users.DeleteAsync(Admin, X, "Court order 4411");
        Assert.Null(refusal);
        Assert.Equal(AccountStatus.Deleted, deleted!.Status);

        var audit = await One<(string Summary, string Metadata)>(
            """SELECT summary, metadata::text FROM admin_audit_log WHERE action = 'user.delete' AND "targetId" = @id""");
        Assert.Equal($"Deleted account {X}", audit.Summary);
        Assert.Contains("Court order 4411", audit.Metadata);
        Assert.Contains("booking", audit.Metadata);
    }

    [Fact]
    public async Task An_admin_brings_a_scheduled_deletion_forward_rather_than_starting_another()
    {
        await Ask(ErasureWhen.InSevenDays);
        var (_, refusal) = await _core.Get<IAdminUserService>().DeleteAsync(Admin, X);
        Assert.Null(refusal);

        Assert.Equal(1, await Count("SELECT count(*)::int FROM erasure_jobs"));
        Assert.Equal(ErasureJobStatuses.Completed, await One<string>("""SELECT status FROM erasure_jobs WHERE "userId" = @id"""));
    }

    [Fact]
    public async Task Staff_cancel_only_with_the_admin_role_and_only_before_it_starts()
    {
        await Ask(ErasureWhen.InSevenDays);

        Assert.Equal(AdminFailure.NotStaff, (await _erasure.CancelAsStaffAsync(new StaffActor("u23"), X)).Refusal!.Kind);

        var (job, refusal) = await _erasure.CancelAsStaffAsync(Admin, X);
        Assert.Null(refusal);
        Assert.Equal(ErasureJobStatuses.Cancelled, job!.Status);
        Assert.Equal(AccountStatus.Active, await One<string>("SELECT status FROM users WHERE id = @id"));
        Assert.Equal($"Cancelled the deletion of account {X}",
            await One<string>("""SELECT summary FROM admin_audit_log WHERE action = 'user.erasure_cancel'"""));
    }

    [Fact]
    public async Task While_it_is_being_deleted_staff_cannot_suspend_or_reactivate_it()
    {
        await Ask(ErasureWhen.InSevenDays);
        var (_, refusal) = await _core.Get<IAdminUserService>().ApplyAsync(Admin, X, new AdminUserActionRequest("reactivate"));
        Assert.Equal(AdminFailure.Conflict, refusal!.Kind);
    }

    // ── Resumable, idempotent, honest ────────────────────────────────────

    [Fact]
    public async Task A_job_interrupted_mid_step_is_finished_by_whoever_picks_it_up()
    {
        await Ask(ErasureWhen.InSevenDays);
        await Exec("""UPDATE erasure_jobs SET "dueAt" = now() - interval '1 minute', "nextAttemptAt" = now() - interval '1 minute'""");

        // A worker claims the job, does a batch of one row in each of the first two steps, and dies.
        var repo = _core.Get<IErasureRepository>();
        var job = Assert.Single(await repo.ClaimAsync(Ids.Now(), Ids.Now() - ErasureRunner.Lease, 1));
        var lease = job.LockedAt!.Value;
        var now = Ids.Now();
        Assert.Equal(1, await repo.RunBatchAsync(job, "activity-literals", lease, now, 1));
        Assert.Equal(1, await repo.RunBatchAsync(job, "audit-notes", now, now, 1));

        // While its lease is live, nobody else takes the job.
        Assert.Equal(0, await _runner.RunDueAsync(Ids.Now()));

        // Its lease runs out; the next worker takes over and the dead one,
        // should it wake, can change nothing.
        await Exec("""UPDATE erasure_jobs SET "lockedAt" = now() - interval '11 minutes'""");
        Assert.Equal(1, await _runner.RunDueAsync(Ids.Now()));
        await Assert.ThrowsAsync<ErasureLeaseLostException>(() => repo.RunBatchAsync(job, "messages", now, Ids.Now(), 1));

        Assert.Equal(ErasureJobStatuses.Completed, await One<string>("""SELECT status FROM erasure_jobs WHERE "userId" = @id"""));
        Assert.Equal("Message deleted", await One<string>("""SELECT body FROM messages WHERE id = @id || '-msg1'"""));
    }

    [Fact]
    public async Task Every_step_run_again_finds_nothing_to_do()
    {
        var (job, _, _) = await Ask(ErasureWhen.Now);
        Assert.Equal(ErasureJobStatuses.Completed, job!.Status);

        // Put the whole job back as if nothing had run, and run it again.
        await Exec("""
            UPDATE erasure_steps SET status = 'pending', "rowsDone" = 0, "doneAt" = NULL;
            UPDATE erasure_jobs SET status = 'running', "completedAt" = NULL, "lockedAt" = NULL, "nextAttemptAt" = now() - interval '1 minute';
            """);
        var again = await _runner.RunNowAsync(job.Id);

        Assert.Equal(ErasureJobStatuses.Completed, again!.Status);
        Assert.All(again.Steps, s => Assert.Equal(0, s.RowsDone));
    }

    [Fact]
    public async Task A_payment_provider_outage_is_pending_external_never_completed()
    {
        _stripe.Fail = true;
        var (job, _, _) = await Ask(ErasureWhen.Now);

        Assert.Equal(ErasureJobStatuses.PendingExternal, job!.Status);
        Assert.Null(job.CompletedAt);
        Assert.Contains(ErasurePlan.StripeCustomer, job.LastError);
        // Everything in Leash is already done.
        Assert.Equal(AccountStatus.Deleted, await One<string>("SELECT status FROM users WHERE id = @id"));
        Assert.Empty(_core.Mailer.Sent);

        // It comes back; the next attempt finishes the job.
        _stripe.Fail = false;
        await Exec("""UPDATE erasure_jobs SET "nextAttemptAt" = now() - interval '1 minute'""");
        Assert.Equal(1, await _runner.RunDueAsync(Ids.Now()));
        Assert.Equal(ErasureJobStatuses.Completed, await One<string>("""SELECT status FROM erasure_jobs WHERE "userId" = @id"""));
        Assert.Equal([$"cus_{X}"], _stripe.CustomersDeleted);
        Assert.Single(_core.Mailer.Sent);
    }

    [Fact]
    public async Task A_mail_outage_is_pending_external_and_the_address_is_kept_until_it_goes()
    {
        _core.Mailer.FailWith = "Resend is down";
        var (job, _, _) = await Ask(ErasureWhen.Now);
        Assert.Equal(ErasureJobStatuses.PendingExternal, job!.Status);
        Assert.Equal(EverythingAccount.Email, await One<string?>("""SELECT "notifyEmail" FROM erasure_jobs WHERE "userId" = @id"""));

        _core.Mailer.FailWith = null;
        await Exec("""UPDATE erasure_jobs SET "nextAttemptAt" = now() - interval '1 minute'""");
        await _runner.RunDueAsync(Ids.Now());
        Assert.Null(await One<string?>("""SELECT "notifyEmail" FROM erasure_jobs WHERE "userId" = @id"""));
        Assert.Equal(ErasureJobStatuses.Completed, await One<string>("""SELECT status FROM erasure_jobs WHERE "userId" = @id"""));
    }

    [Fact]
    public async Task Verification_fails_the_job_when_anything_is_left()
    {
        // Every in-Leash step marked done without having run: the bookkeeping
        // lies, and verification must not believe it.
        await Ask(ErasureWhen.InSevenDays);
        await Exec("""
            UPDATE erasure_steps SET status = 'done' WHERE step NOT IN ('stripe-customer', 'verify', 'confirmation-email');
            UPDATE erasure_jobs SET "dueAt" = now() - interval '1 minute', "nextAttemptAt" = now() - interval '1 minute';
            """);
        await _runner.RunDueAsync(Ids.Now());

        var job = await One<(string Status, string Error)>("""SELECT status, "lastError" FROM erasure_jobs WHERE "userId" = @id""");
        Assert.Equal(ErasureJobStatuses.Failed, job.Status);
        Assert.Contains("messages", job.Error);
        Assert.Contains("users.email", job.Error);
        // Names places, never data.
        Assert.DoesNotContain("555-0100", job.Error);
        Assert.DoesNotContain(EverythingAccount.Email, job.Error);
        Assert.DoesNotContain(_core.Mailer.Sent, m => m.Subject.Contains("has been deleted"));
    }

    [Fact]
    public async Task Batches_are_bounded_and_a_large_history_still_finishes()
    {
        // The load test's heaviest account had 70,000 activity rows (GDPR_PLAN.md
        // Phase 3, acceptance). Each names the pet and carries an address, so two
        // steps each work through 71 batches of at most 1,000 rows.
        await Exec("""
            INSERT INTO activity_events ("occurredAt", "actorUserId", "actorRole", action, category, "targetType", "targetId",
                                         "subjectUserId", summary, metadata, ip, source, "requestId")
            SELECT now() - make_interval(secs => g), @id, 'owner', 'pet.updated', 'pet', 'pet', @id || '-p1', NULL,
                   '{actor} updated Pickles', NULL, '203.0.113.9', 'web', ''
            FROM generate_series(1, 70000) g
            """);

        var (job, _, _) = await Ask(ErasureWhen.Now);
        Assert.Equal(ErasureJobStatuses.Completed, job!.Status);
        Assert.Equal(70_002, job.Steps.Single(s => s.Step == "activity-literals").RowsDone);
        Assert.True(job.Steps.Single(s => s.Step == "activity-addresses").RowsDone >= 70_000);
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM activity_events WHERE summary LIKE '%Pickles%'"""));
        Assert.Equal(0, await Count("""SELECT count(*)::int FROM activity_events WHERE "actorUserId" = @id AND ip IS NOT NULL"""));
    }

    // ── G3 ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Audit_summaries_name_accounts_by_id_never_by_email()
    {
        var users = _core.Get<IAdminUserService>();
        await users.ApplyAsync(Admin, "u2", new AdminUserActionRequest("suspend", Reason: "Testing"));
        await users.ApplyAsync(Admin, "u2", new AdminUserActionRequest("reactivate"));
        await users.ApplyAsync(Admin, "u3", new AdminUserActionRequest("verify", Verified: true));
        await users.ApplyAsync(Admin, "u3", new AdminUserActionRequest("set_roles", Roles: ["owner", "caretaker"]));

        await using var conn = new NpgsqlConnection(db.ConnectionString);
        var summaries = (await conn.QueryAsync<string>("SELECT summary FROM admin_audit_log")).ToList();
        Assert.NotEmpty(summaries);
        Assert.DoesNotContain(summaries, s => s.Contains('@'));
        Assert.Contains("Suspended account u2", summaries);
    }

    [Fact]
    public async Task The_migration_rewrites_emails_already_in_the_audit_log()
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        await conn.ExecuteAsync("""
            INSERT INTO admin_audit_log (id, "actorUserId", action, "targetType", "targetId", summary, metadata, ip, "createdAt") VALUES
              ('old1', 'u22', 'user.suspend', 'user', 'u2', 'Suspended daniel.reyes@example.com', NULL, '', now()),
              ('old2', 'u22', 'user.delete', 'user', 'u3', 'Deleted the account formerly at priya.nair@example.com', NULL, '', now()),
              ('old3', 'u22', 'professional.background_check', 'caretaker_profile', 'c1', 'Marked jamie@example.com''s caretaker profile "verified"', NULL, '', now()),
              ('old4', 'u22', 'setting.update', 'setting', 'x', 'Changed by someone@example.org', NULL, '', now());
            DROP TABLE erasure_steps, erasure_jobs;
            DELETE FROM schema_version WHERE script = '010_erasure';
            """);

        await conn.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(RepoPaths.Db(), "changes", "010_erasure.sql")));

        var rows = (await conn.QueryAsync<(string Id, string Summary)>("SELECT id, summary FROM admin_audit_log WHERE id LIKE 'old%' ORDER BY id")).ToList();
        Assert.Equal(
            [
                ("old1", "Suspended account u2"),
                ("old2", "Deleted account u3"),
                ("old3", "Marked account u7's caretaker profile \"verified\""),
                ("old4", "Changed by an account"),
            ], rows);
    }
}

/// <summary>The HTTP side: status codes, the cookie, the blockers in the 409.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class ErasureEndpointTests(DatabaseFixture db) : IAsyncLifetime
{
    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        await EverythingAccount.SeedAsync(db.ConnectionString);
        await using (var conn = new NpgsqlConnection(db.ConnectionString))
        {
            await conn.ExecuteAsync("""UPDATE users SET "passwordHash" = (SELECT "passwordHash" FROM users WHERE id = 'u1') WHERE id = 'u22'""");
        }
        _app = new LeashApp(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = _app.CreateSessionClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = EverythingAccount.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Deleting_now_answers_202_and_ends_the_session()
    {
        var client = await SignedInAsync(EverythingAccount.Email);

        var overview = await JsonOf(await client.GetAsync("/api/v1/me/erasure"));
        Assert.Equal("password", overview.GetProperty("confirm").GetString());
        Assert.Equal(0, overview.GetProperty("blockers").GetArrayLength());

        var response = await client.PostAsJsonAsync("/api/v1/me/erasure", new { password = EverythingAccount.Password, when = "now" });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("completed", (await JsonOf(response)).GetProperty("job").GetProperty("status").GetString());

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
        var again = await _app.CreateSessionClient().PostAsJsonAsync("/api/v1/auth/login",
            new { email = EverythingAccount.Email, password = EverythingAccount.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, again.StatusCode);
    }

    [Fact]
    public async Task Refusals_have_their_own_status_codes()
    {
        var client = await SignedInAsync(EverythingAccount.Email);

        var wrong = await client.PostAsJsonAsync("/api/v1/me/erasure", new { password = "nope-nope", when = "now" });
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);

        var invalid = await client.PostAsJsonAsync("/api/v1/me/erasure", new { password = EverythingAccount.Password, when = "tomorrow" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        await using (var conn = new NpgsqlConnection(db.ConnectionString))
            await conn.ExecuteAsync("""UPDATE bookings SET status = 'accepted' WHERE id = 'ux-b1'""");
        var blocked = await client.PostAsJsonAsync("/api/v1/me/erasure", new { password = EverythingAccount.Password, when = "now" });
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var body = await JsonOf(blocked);
        Assert.Equal("blocked", body.GetProperty("code").GetString());
        Assert.Equal("booking", body.GetProperty("blockers")[0].GetProperty("kind").GetString());

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _app.CreateSessionClient().PostAsJsonAsync("/api/v1/me/erasure", new { when = "now" })).StatusCode);
    }

    [Fact]
    public async Task The_cancel_link_is_anonymous_and_single_use()
    {
        var client = await SignedInAsync(EverythingAccount.Email);
        var scheduled = await client.PostAsJsonAsync("/api/v1/me/erasure", new { password = EverythingAccount.Password, when = "in_7_days" });
        Assert.Equal(HttpStatusCode.Accepted, scheduled.StatusCode);

        // The development mode hands back the link the email carries.
        var link = (await JsonOf(scheduled)).GetProperty("devLink").GetString()!;
        var token = Uri.UnescapeDataString(new Uri(link).Fragment["#token=".Length..]);

        var anonymous = _app.CreateSessionClient();
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync("/api/v1/auth/erasure/cancel", new { token })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsJsonAsync("/api/v1/auth/erasure/cancel", new { token })).StatusCode);

        // And the account signs in again.
        await SignedInAsync(EverythingAccount.Email);
    }

    [Fact]
    public async Task The_console_deletes_shows_the_job_and_needs_a_reason_past_blockers()
    {
        var admin = await SignedInAsync("priya.raman@example.com");

        await using (var conn = new NpgsqlConnection(db.ConnectionString))
            await conn.ExecuteAsync("""UPDATE orders SET status = 'packed' WHERE id = 'ux-o1'""");

        var blocked = await admin.DeleteAsync("/api/v1/admin/users/ux");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("order", (await JsonOf(blocked)).GetProperty("blockers")[0].GetProperty("kind").GetString());

        var deleted = await admin.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/admin/users/ux")
        {
            Content = JsonContent.Create(new { reason = "Asked by email; order written off" }),
        });
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal("deleted", (await JsonOf(deleted)).GetProperty("status").GetString());

        var job = await JsonOf(await admin.GetAsync("/api/v1/admin/users/ux/erasure"));
        Assert.Equal("completed", job.GetProperty("status").GetString());
        Assert.Equal("admin", job.GetProperty("source").GetString());
        Assert.Equal(ErasurePlan.Steps.Count, job.GetProperty("steps").GetArrayLength());
    }
}

/// <summary>The plan held to the map, and to the code that writes typed words into the logs.</summary>
public sealed class ErasurePlanCoverageTests
{
    private static readonly ErasureRule[] Erasing = [ErasureRule.Delete, ErasureRule.Scrub, ErasureRule.Blank, ErasureRule.Pseudonymize];

    private static bool Covered(PersonalDataRule rule)
        => ErasurePlan.Steps.Any(s => s.Covers.Contains(rule.Location.IsColumn ? rule.Location.Name : rule.Location.System)
                                      || (rule.Location.IsColumn && s.Covers.Contains(rule.Location.Table)));

    [Fact]
    public void Every_column_the_map_says_erasure_changes_has_a_step()
    {
        var missing = PersonalDataMap.Tables.SelectMany(t => t.Rules)
            .Where(r => Erasing.Contains(r.Erasure) && !Covered(r))
            .Select(r => r.Location.Name).ToList();

        Assert.True(missing.Count == 0,
            "The map says erasure changes these, but no step in ErasurePlan covers them. Add a step " +
            $"(and its SQL in ErasureRepository), or correct the rule:\n  {string.Join("\n  ", missing)}");
    }

    [Fact]
    public void Every_external_place_erasure_reaches_has_a_step()
    {
        var missing = PersonalDataMap.External
            .Where(r => Erasing.Contains(r.Erasure) && !Covered(r))
            .Select(r => r.Location.ToString()).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void A_step_covers_only_places_the_map_has()
    {
        var columns = PersonalDataMap.Tables.SelectMany(t => t.Rules).Select(r => r.Location.Name).ToHashSet();
        var tables = PersonalDataMap.Tables.Select(t => t.Table).ToHashSet();
        var systems = PersonalDataMap.External.Select(r => r.Location.System).ToHashSet();

        var unknown = ErasurePlan.Steps.SelectMany(s => s.Covers)
            .Where(c => !columns.Contains(c) && !tables.Contains(c) && !systems.Contains(c)).ToList();
        Assert.Empty(unknown);
    }

    [Fact]
    public void Every_database_step_has_sql_and_every_sql_is_a_step()
    {
        var planned = ErasurePlan.Steps.Where(s => s.Kind == ErasureStepKind.Database).Select(s => s.Name).Order();
        Assert.Equal(planned, ErasureRepository.DatabaseSteps.Order());
        Assert.Equal(ErasurePlan.Steps.Count, ErasurePlan.Steps.Select(s => s.Name).Distinct().Count());
    }

    /// <summary>
    /// A pet's name goes into the activity log through <c>ActivityText.Literal</c>.
    /// Erasure can only take it out again if it knows the action's wording
    /// without it, so every action written next to a <c>Literal</c> must have one.
    /// </summary>
    [Fact]
    public void Every_activity_line_that_quotes_typed_words_has_a_version_without_them()
    {
        var core = Path.Combine(Path.GetDirectoryName(RepoPaths.Db())!, "API", "src", "Leash.Core", "Services");
        var actions = typeof(ActivityActions).GetFields()
            .Where(f => f.FieldType == typeof(ActivityAction))
            .ToDictionary(f => f.Name, f => ((ActivityAction)f.GetValue(null)!).Name);

        var missing = new List<string>();
        foreach (var file in Directory.GetFiles(core, "*.cs"))
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (!lines[i].Contains("ActivityText.Literal(")) continue;

                var window = string.Join("\n", lines[Math.Max(0, i - 8)..Math.Min(lines.Length, i + 8)]);
                var names = Regex.Matches(window, @"ActivityActions\.(\w+)").Select(m => actions[m.Groups[1].Value])
                    .Concat(Regex.Matches(window, @"audit\.RecordAsync\(actor, ""([a-z_.]+)""").Select(m => $"admin.{m.Groups[1].Value}"))
                    .ToList();

                if (names.Count == 0) missing.Add($"{Path.GetFileName(file)}:{i + 1} (no action found nearby)");
                missing.AddRange(names.Where(n => !ErasureRepository.LiteralFreeSummaries.ContainsKey(n))
                    .Select(n => $"{Path.GetFileName(file)}:{i + 1} {n}"));
            }
        }

        Assert.True(missing.Count == 0,
            "These activity lines quote typed words but ErasureRepository.LiteralFreeSummaries has no wording without them:\n  " +
            string.Join("\n  ", missing.Distinct()));
    }
}
