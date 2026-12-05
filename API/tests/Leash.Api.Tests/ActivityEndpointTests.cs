using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// The activity log over HTTP (STATUS §3-MON, Phase 3): the main journeys
/// walked end to end with the rows they leave asserted — who, in what
/// capacity, to whom, about what — and the admin-only reads: filters, keyset
/// pages, and the actor-or-subject user filter never returning a row twice.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class ActivityEndpointTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string DemoPassword = "leashdemo123";
    private const string Maya = "maya.chen@example.com";               // u1, owner
    private const string Liam = "liam.novak@example.com";              // u7, caretaker c1
    private const string Naomi = "naomi.ruiz@example.com";             // u17, vet v1
    private const string Apa = "hello@austinpetsalive.example.com";    // u24, shelter sh1
    private const string Rosa = "rosa.delgado@example.com";            // u21, ops
    private const string Priya = "priya.raman@example.com";            // u22, admin
    private const string Tom = "tom.okafor@example.com";               // u23, support + finance

    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        await Exec("""
            UPDATE users SET "passwordHash" = (SELECT "passwordHash" FROM users WHERE id = 'u1')
            WHERE id IN ('u21', 'u22', 'u23')
            """);
        await Calendars.OpenCaretakerAsync(db.ConnectionString, "c1");
        await Calendars.OpenVetAsync(db.ConnectionString, "v1");
        _app = new LeashApp(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task Exec(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        await conn.ExecuteAsync(sql, args);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private async Task<HttpClient> SignedInAsync(string email, string password = DemoPassword)
    {
        var client = _app.CreateSessionClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private sealed record Act(
        long Id, string Action, string Category, string? ActorUserId, string ActorRole, string? SubjectUserId,
        string TargetType, string TargetId, string Summary, string? Metadata, string Source);

    /// <summary>Every row, oldest first; sign-ins left out unless asked for, since every journey starts with some.</summary>
    private async Task<Act[]> ActsAsync(bool signIns = false)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return [.. await conn.QueryAsync<Act>(
            """
            SELECT id AS "Id", action AS "Action", category AS "Category", "actorUserId" AS "ActorUserId",
                   "actorRole" AS "ActorRole", "subjectUserId" AS "SubjectUserId", "targetType" AS "TargetType",
                   "targetId" AS "TargetId", summary AS "Summary",
                   replace(metadata::text, '": ', '":') AS "Metadata", source AS "Source"
            FROM activity_events
            WHERE @signIns OR action <> 'user.signed_in'
            ORDER BY id
            """, new { signIns })];
    }

    private static Act Only(IEnumerable<Act> acts, string action) => Assert.Single(acts, a => a.Action == action);

    private static void Is(Act act, string? actor, string role, string? subject, string targetType, string? targetId = null)
    {
        Assert.Equal((actor, role, subject, targetType), (act.ActorUserId, act.ActorRole, act.SubjectUserId, act.TargetType));
        if (targetId is not null) Assert.Equal(targetId, act.TargetId);
    }

    // ── The journeys ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_booking_from_request_to_reviews_leaves_one_row_per_step()
    {
        var owner = await SignedInAsync(Maya);
        var caretaker = await SignedInAsync(Liam);
        var start = Calendars.DaysAhead(3, hour: 10);

        var created = await owner.PostAsJsonAsync("/api/v1/bookings", new
        {
            caretakerId = "c1", petIds = new[] { "p1" }, serviceType = "walking",
            startDateTime = start, endDateTime = start.AddHours(1), notes = "He pulls at squirrels.",
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await JsonOf(created)).GetProperty("id").GetString()!;

        foreach (var status in new[] { "accepted", "in_progress", "completed" })
            Assert.Equal(HttpStatusCode.OK,
                (await caretaker.PatchAsJsonAsync($"/api/v1/bookings/{id}/status", new { status })).StatusCode);
        Assert.Equal(HttpStatusCode.Created,
            (await owner.PostAsJsonAsync($"/api/v1/bookings/{id}/messages", new { body = "Thank you!" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync(
            $"/api/v1/bookings/{id}/reviews", new { toUserId = "u7", rating = 5, comment = "Lovely." })).StatusCode);

        // A refused move records nothing.
        Assert.Equal(HttpStatusCode.Conflict,
            (await owner.PatchAsJsonAsync($"/api/v1/bookings/{id}/status", new { status = "accepted" })).StatusCode);

        var acts = await ActsAsync();
        Assert.Equal(
            ["booking.requested", "booking.accepted", "booking.started", "booking.completed", "message.sent", "review.posted"],
            acts.Select(a => a.Action));

        var requested = Only(acts, "booking.requested");
        Is(requested, "u1", "owner", "u7", "booking", id);
        Assert.Contains("\"serviceType\":\"walking\"", requested.Metadata);
        Assert.Contains("\"priceCents\":", requested.Metadata);
        Assert.DoesNotContain("squirrels", requested.Metadata + requested.Summary);   // the owner's notes stay out

        Is(Only(acts, "booking.accepted"), "u7", "caretaker", "u1", "booking", id);
        Assert.Contains("\"from\":\"requested\"", Only(acts, "booking.accepted").Metadata);
        Is(Only(acts, "message.sent"), "u1", "owner", "u7", "booking", id);
        Assert.DoesNotContain("Thank you", Only(acts, "message.sent").Summary + Only(acts, "message.sent").Metadata);
        Is(Only(acts, "review.posted"), "u1", "owner", "u7", "booking", id);
        Assert.DoesNotContain("Lovely", Only(acts, "review.posted").Metadata ?? "");

        // An owner cancelling is the owner's act, done to the caretaker.
        var second = await owner.PostAsJsonAsync("/api/v1/bookings", new
        {
            caretakerId = "c1", petIds = new[] { "p1" }, serviceType = "walking",
            startDateTime = start.AddDays(1), endDateTime = start.AddDays(1).AddHours(1),
        });
        var secondId = (await JsonOf(second)).GetProperty("id").GetString()!;
        await owner.PatchAsJsonAsync($"/api/v1/bookings/{secondId}/status", new { status = "cancelled" });
        Is(Only(await ActsAsync(), "booking.cancelled"), "u1", "owner", "u7", "booking", secondId);
    }

    [Fact]
    public async Task A_visit_from_request_to_summary_leaves_one_row_per_step()
    {
        var owner = await SignedInAsync(Maya);
        var vet = await SignedInAsync(Naomi);
        var start = Calendars.DaysAhead(4, hour: 10);

        var created = await owner.PostAsJsonAsync("/api/v1/appointments", new
        {
            vetId = "v1", petId = "p1", mode = "in_clinic", reason = "Itchy ears", symptoms = new[] { "scratching" },
            startDateTime = start, endDateTime = start.AddMinutes(30), notes = "", utcOffsetMinutes = 0,
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await JsonOf(created)).GetProperty("id").GetString()!;

        await vet.PatchAsJsonAsync($"/api/v1/appointments/{id}/status", new { status = "confirmed" });
        Assert.Equal(HttpStatusCode.OK, (await vet.PostAsJsonAsync($"/api/v1/appointments/{id}/reschedule",
            new { startDateTime = start.AddHours(2), endDateTime = start.AddHours(2).AddMinutes(30) })).StatusCode);
        await vet.PatchAsJsonAsync($"/api/v1/appointments/{id}/status", new { status = "in_progress" });
        Assert.Equal(HttpStatusCode.Created, (await vet.PostAsJsonAsync($"/api/v1/appointments/{id}/visit-summary", new
        {
            records = new object[] { new { type = "visit_note", title = "Ear mites", details = "Drops for a week." } },
        })).StatusCode);

        var acts = await ActsAsync();
        Assert.Equal(
            ["appointment.requested", "appointment.confirmed", "appointment.rescheduled", "appointment.started", "appointment.completed"],
            acts.Select(a => a.Action));

        Is(Only(acts, "appointment.requested"), "u1", "owner", "u17", "appointment", id);
        Is(Only(acts, "appointment.confirmed"), "u17", "vet", "u1", "appointment", id);
        var completed = Only(acts, "appointment.completed");
        Is(completed, "u17", "vet", "u1", "appointment", id);
        Assert.Contains("\"withSummary\":true", completed.Metadata);
        Assert.Contains("\"records\":1", completed.Metadata);

        // Nothing clinical, and nothing the owner wrote about the animal.
        var everything = string.Join(" ", acts.Select(a => a.Summary + a.Metadata));
        Assert.DoesNotContain("Itchy", everything);
        Assert.DoesNotContain("scratching", everything);
        Assert.DoesNotContain("mites", everything);
    }

    [Fact]
    public async Task Signing_up_in_and_out_verifying_and_resetting_are_recorded_and_a_refused_login_is_not()
    {
        var client = _app.CreateSessionClient();
        var signup = await client.PostAsJsonAsync("/api/v1/auth/signup",
            new { name = "Ada Lovelace", email = "ada@example.com", password = "analytical1", agreement = TestAgreement.Body });
        Assert.Equal(HttpStatusCode.Created, signup.StatusCode);
        var body = await JsonOf(signup);
        var ada = body.GetProperty("user").GetProperty("id").GetString()!;
        var verifyToken = System.Web.HttpUtility.ParseQueryString(
            new Uri(body.GetProperty("devLink").GetString()!).Fragment.TrimStart('#'))["token"];

        Assert.Equal(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/api/v1/auth/verify-email", new { token = verifyToken })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);

        // Signed out already: a second logout records nothing.
        await _app.CreateSessionClient().PostAsync("/api/v1/auth/logout", null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _app.CreateSessionClient().PostAsJsonAsync(
            "/api/v1/auth/login", new { email = "ada@example.com", password = "wrong-password" })).StatusCode);
        await SignedInAsync("ada@example.com", "analytical1");

        var forgot = await JsonOf(await _app.CreateSessionClient().PostAsJsonAsync(
            "/api/v1/auth/forgot-password", new { email = "ada@example.com" }));
        var resetToken = System.Web.HttpUtility.ParseQueryString(new Uri(forgot.GetProperty("devLink").GetString()!).Fragment.TrimStart('#'))["token"];
        Assert.Equal(HttpStatusCode.OK, (await _app.CreateSessionClient().PostAsJsonAsync(
            "/api/v1/auth/reset-password", new { token = resetToken, password = "brandnew12" })).StatusCode);

        var acts = await ActsAsync(signIns: true);
        Assert.Equal(
            ["user.signed_up", "user.email_verified", "user.signed_out", "user.signed_in", "user.password_reset"],
            acts.Select(a => a.Action));
        Assert.All(acts, a => Assert.Equal((ada, "owner", "auth"), (a.ActorUserId, a.ActorRole, a.Category)));
        Assert.Contains("\"method\":\"password\"", Only(acts, "user.signed_in").Metadata);
        Assert.Contains("\"credential\":\"cookie\"", Only(acts, "user.signed_in").Metadata);
        Assert.All(acts, a => Assert.DoesNotContain("ada@example.com", a.Summary + a.Metadata));
    }

    [Fact]
    public async Task A_guest_booking_and_the_guest_claiming_the_account_are_the_guests_acts()
    {
        var start = Calendars.DaysAhead(3, 10);
        var booked = await _app.CreateSessionClient().PostAsJsonAsync("/api/v1/guest/bookings", new
        {
            guest = new { name = "Sam Lee", email = "sam.guest@example.com", phone = "+1 512 555 0100" },
            pet = new { name = "Biscuit", species = "dog", breed = "Beagle", sex = "male", dob = "2021-04-02", weightLbs = 24 },
            booking = new
            {
                caretakerId = "c1", serviceType = "walking", startDateTime = start, endDateTime = start.AddHours(1),
                notes = "", utcOffsetMinutes = 0,
            },
            saveAccount = true,
            agreement = TestAgreement.Body,
        });
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        var link = (await JsonOf(booked)).GetProperty("devLink").GetString()!;
        var token = System.Web.HttpUtility.ParseQueryString(new Uri(link).Fragment.TrimStart('#'))["token"];

        Assert.Equal(HttpStatusCode.OK, (await _app.CreateSessionClient().PostAsJsonAsync(
            "/api/v1/auth/set-password", new { token, password = "guestpass1" })).StatusCode);

        var acts = await ActsAsync();
        Assert.Equal(["guest_booking.requested", "guest.claimed"], acts.Select(a => a.Action));
        var request = Only(acts, "guest_booking.requested");
        Is(request, request.ActorUserId, "guest", "u7", "booking");
        Assert.Contains("\"newAccount\":true", request.Metadata);
        Is(Only(acts, "guest.claimed"), request.ActorUserId, "guest", null, "user", request.ActorUserId);
    }

    [Fact]
    public async Task Pets_health_records_profiles_and_a_published_calendar_are_recorded()
    {
        var owner = await SignedInAsync(Maya);
        var vet = await SignedInAsync(Naomi);
        var caretaker = await SignedInAsync(Liam);

        var pet = await owner.PostAsJsonAsync("/api/v1/pets", new Dictionary<string, object?>
        {
            ["name"] = "Pickle", ["species"] = "dog", ["breed"] = "Pug", ["sex"] = "female", ["dob"] = "2024-01-01",
            ["weightLbs"] = 20, ["photoUrl"] = "/photos/photo-1517849845537-4d257902454a.jpg", ["vaccinated"] = true,
            ["allergies"] = Array.Empty<string>(), ["medications"] = Array.Empty<string>(),
            ["behaviorNotes"] = "Curious", ["feedingInstructions"] = "1 cup twice daily",
            ["vetContact"] = new { name = "Vet", phone = "(555) 000-0000" },
        });
        Assert.Equal(HttpStatusCode.Created, pet.StatusCode);
        var petId = (await JsonOf(pet)).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await owner.PatchAsJsonAsync($"/api/v1/pets/{petId}", new { weightLbs = 21 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/pets/{petId}")).StatusCode);

        var record = await vet.PostAsJsonAsync("/api/v1/pets/p1/medical-records", new
        {
            type = "vaccination", title = "Rabies booster", occurredAt = "2026-07-12T16:15:00.000Z", appointmentId = "a3",
        });
        Assert.Equal(HttpStatusCode.Created, record.StatusCode);
        var recordId = (await JsonOf(record)).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.NoContent, (await vet.DeleteAsync($"/api/v1/medical-records/{recordId}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await owner.PatchAsJsonAsync("/api/v1/users/u1", new { phone = "+1 512 555 0199" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await caretaker.PatchAsJsonAsync("/api/v1/users/u7/caretaker-profile", new { bio = "Walks in all weathers." })).StatusCode);

        // A calendar replaced whole: two days open from tomorrow, nothing else.
        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
        var slots = new[] { new { start = "09:00", end = "12:00" } };
        Assert.Equal(HttpStatusCode.OK, (await vet.PatchAsJsonAsync("/api/v1/users/u17/vet-profile", new
        {
            availability = new[]
            {
                new { date = tomorrow.ToString("yyyy-MM-dd"), slots },
                new { date = tomorrow.AddDays(1).ToString("yyyy-MM-dd"), slots },
            },
        })).StatusCode);

        var acts = await ActsAsync();
        Assert.Equal(
            ["pet.created", "pet.updated", "pet.deleted", "medical_record.added", "medical_record.deleted",
             "user.updated", "caretaker_profile.updated", "availability.vet_saved"],
            acts.Select(a => a.Action));

        Is(Only(acts, "pet.created"), "u1", "owner", null, "pet", petId);
        Assert.Contains("\"weightLbs\"", Only(acts, "pet.updated").Metadata);
        Is(Only(acts, "medical_record.added"), "u17", "vet", "u1", "medical_record", recordId);
        Assert.Contains("\"type\":\"vaccination\"", Only(acts, "medical_record.added").Metadata);
        Assert.DoesNotContain("Rabies", Only(acts, "medical_record.added").Summary + Only(acts, "medical_record.added").Metadata);

        // The field changed, never its new value.
        var updated = Only(acts, "user.updated");
        Assert.Contains("\"phone\"", updated.Metadata);
        Assert.DoesNotContain("555 0199", updated.Metadata);

        Assert.Contains("\"bio\"", Only(acts, "caretaker_profile.updated").Metadata);

        // Every day the seed had open for v1 (and Calendars opened) from today
        // on, bar the two kept, is closed; the two are open.
        var saved = Only(acts, "availability.vet_saved");
        Is(saved, "u17", "vet", null, "vet_profile", "v1");
        var meta = JsonDocument.Parse(saved.Metadata!).RootElement;
        Assert.Equal(2, meta.GetProperty("openDays").GetInt32());
        Assert.Equal(tomorrow.ToString("yyyy-MM-dd"), meta.GetProperty("from").GetString());
        Assert.True(meta.GetProperty("closed").GetInt32() > 50);
    }

    [Fact]
    public async Task Orders_and_membership_are_recorded_with_the_customer_as_actor_or_subject()
    {
        var maya = await SignedInAsync(Maya);
        var placed = await maya.PostAsJsonAsync("/api/v1/orders", new
        {
            items = new[] { new { productId = "prod13", quantity = 1 } },
            shippingAddress = new
            {
                name = "Test Buyer", line1 = "1 Main Street", line2 = "", city = "Austin", state = "TX",
                postalCode = "78704", country = "US", phone = "(512) 555-0100",
            },
            deliveryInstructions = "",
        });
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var orderId = (await JsonOf(placed)).GetProperty("id").GetString()!;   // flattened (PlacedOrder)
        Assert.Equal(HttpStatusCode.OK, (await maya.PostAsync($"/api/v1/orders/{orderId}/cancel", null)).StatusCode);

        var rosa = await SignedInAsync(Rosa);
        Assert.Equal(HttpStatusCode.OK,
            (await rosa.PatchAsJsonAsync("/api/v1/orders/o3/status", new { status = "packed", location = "Austin, TX" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await maya.PostAsync("/api/v1/membership/checkout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await maya.PostAsync("/api/v1/membership/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await maya.PostAsync("/api/v1/membership/resume", null)).StatusCode);

        var acts = await ActsAsync();
        var orderActs = acts.Where(a => a.TargetId == orderId).ToArray();
        Is(Only(orderActs, "order.placed"), "u1", "owner", null, "order", orderId);
        Assert.Contains("\"totalCents\":", Only(orderActs, "order.placed").Metadata);
        Is(Only(orderActs, "order.cancelled"), "u1", "owner", null, "order", orderId);

        var packed = Only(acts.Where(a => a.TargetId == "o3"), "order.status_moved");
        Is(packed, "u21", "staff", "u1", "order", "o3");
        Assert.Contains("\"to\":\"packed\"", packed.Metadata);

        Is(Only(acts, "membership.started"), null, "system", "u1", "subscription");
        Is(Only(acts, "membership.cancelled"), "u1", "owner", null, "subscription");
        Is(Only(acts, "membership.resumed"), "u1", "owner", null, "subscription");
    }

    [Fact]
    public async Task An_adoption_from_application_to_reversal_is_recorded_on_both_sides()
    {
        var maya = await SignedInAsync(Maya);
        var apa = await SignedInAsync(Apa);

        var applied = await maya.PostAsJsonAsync("/api/v1/adoptions/applications", new
        {
            listingId = "al2", householdAdults = 2, householdChildren = 1, hasOtherPets = false,
            homeType = "apartment", fencedYard = false, ownsHome = false, hoursAlonePerDay = 3,
            experience = "Grew up with dogs", message = "Hello",
        });
        Assert.Equal(HttpStatusCode.Created, applied.StatusCode);
        var id = (await JsonOf(applied)).GetProperty("id").GetString()!;
        await apa.PatchAsJsonAsync($"/api/v1/adoptions/applications/{id}/status", new { status = "under_review" });
        await apa.PatchAsJsonAsync($"/api/v1/adoptions/applications/{id}/status", new { status = "approved" });
        Assert.Equal(HttpStatusCode.OK, (await maya.PostAsync($"/api/v1/adoptions/applications/{id}/payment", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await apa.PostAsJsonAsync($"/api/v1/adoptions/applications/{id}/complete", new { })).StatusCode);

        var tom = await SignedInAsync(Tom);
        Assert.Equal(HttpStatusCode.OK,
            (await tom.PostAsJsonAsync($"/api/v1/admin/adoptions/{id}/reverse", new { reason = "Allergic after all" })).StatusCode);

        var acts = (await ActsAsync()).Where(a => a.TargetId == id).ToArray();
        Assert.Equal(
            ["application.submitted", "application.under_review", "application.approved", "adoption.fee_paid",
             "adoption.completed", "admin.adoption.reverse"],
            acts.Select(a => a.Action));
        Is(Only(acts, "application.submitted"), "u1", "owner", "u24", "adoption_application");
        Is(Only(acts, "application.approved"), "u24", "shelter", "u1", "adoption_application");
        Is(Only(acts, "adoption.fee_paid"), null, "system", "u1", "adoption_application");
        Is(Only(acts, "adoption.completed"), "u24", "shelter", "u1", "adoption_application");
        Is(Only(acts, "admin.adoption.reverse"), "u23", "staff", "u1", "adoption_application");
        Assert.DoesNotContain("Allergic", Only(acts, "admin.adoption.reverse").Metadata ?? "");
    }

    // ── The reads ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("/api/v1/admin/monitoring/activity")]
    [InlineData("/api/v1/admin/monitoring/activity?userId=u1")]   // the admin user page's section
    [InlineData("/api/v1/admin/monitoring/activity/actions")]
    public async Task Only_an_admin_reads_activity(string path)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _app.CreateSessionClient().GetAsync(path)).StatusCode);

        foreach (var email in new[] { Tom, Rosa, Maya })
        {
            var refused = await (await SignedInAsync(email)).GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Contains("admin", (await JsonOf(refused)).GetProperty("error").GetString());
        }

        Assert.Equal(HttpStatusCode.OK, (await (await SignedInAsync(Priya)).GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task The_catalogue_lists_every_action_with_its_category()
    {
        var catalogue = await JsonOf(await (await SignedInAsync(Priya)).GetAsync("/api/v1/admin/monitoring/activity/actions"));

        var actions = catalogue.GetProperty("actions").EnumerateArray().ToArray();
        Assert.Equal(Leash.Core.Models.Enums.ActivityActions.All.Count, actions.Length);
        Assert.Contains(actions, a => a.GetProperty("name").GetString() == "booking.declined"
                                      && a.GetProperty("category").GetString() == "booking");
        Assert.Contains("system", catalogue.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task A_row_reads_back_with_names_filled_in_and_its_context()
    {
        var owner = await SignedInAsync(Maya);
        var start = Calendars.DaysAhead(3, hour: 10);
        await owner.PostAsJsonAsync("/api/v1/bookings", new
        {
            caretakerId = "c1", petIds = new[] { "p1" }, serviceType = "walking",
            startDateTime = start, endDateTime = start.AddHours(1),
        });

        var page = await JsonOf(await (await SignedInAsync(Priya)).GetAsync(
            "/api/v1/admin/monitoring/activity?action=booking.requested"));
        var item = Assert.Single(page.GetProperty("items").EnumerateArray());

        Assert.StartsWith("Maya Chen requested", item.GetProperty("summary").GetString());
        Assert.Contains("Liam Novak", item.GetProperty("summary").GetString());
        Assert.Equal("u1", item.GetProperty("actor").GetProperty("id").GetString());
        Assert.Equal("u7", item.GetProperty("subject").GetProperty("id").GetString());
        Assert.Equal("Booking requested", item.GetProperty("label").GetString());
        Assert.Equal("walking", item.GetProperty("metadata").GetProperty("serviceType").GetString());
        Assert.NotEqual("", item.GetProperty("requestId").GetString());
        Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z$", item.GetProperty("occurredAt").GetString());
    }

    /// <summary>
    /// 150 rows a third of a second apart, in tied threes, around five users:
    /// u1 as actor, as subject, as both (written raw, as no service would),
    /// and with the system as actor — plus rows that are nobody's business.
    /// </summary>
    private async Task SeedAsync()
        => await Exec("""
            INSERT INTO activity_events ("occurredAt", "actorUserId", "actorRole", action, category,
                                         "targetType", "targetId", "subjectUserId", summary, source)
            SELECT now() - interval '1 hour' - make_interval(secs => g / 3),
                   CASE g % 5 WHEN 0 THEN 'u1' WHEN 1 THEN 'u7' WHEN 2 THEN 'u1' WHEN 3 THEN 'u17' ELSE NULL END,
                   CASE g % 5 WHEN 0 THEN 'owner' WHEN 1 THEN 'caretaker' WHEN 2 THEN 'owner' WHEN 3 THEN 'vet' ELSE 'system' END,
                   CASE WHEN g % 2 = 0 THEN 'booking.accepted' ELSE 'pet.updated' END,
                   CASE WHEN g % 2 = 0 THEN 'booking' ELSE 'pet' END,
                   CASE WHEN g % 2 = 0 THEN 'booking' ELSE 'pet' END,
                   CASE WHEN g % 2 = 0 THEN 'b-seed-' || (g % 4) ELSE 'p1' END,
                   CASE g % 5 WHEN 0 THEN NULL WHEN 1 THEN 'u1' WHEN 2 THEN 'u1' WHEN 3 THEN 'u2' ELSE 'u1' END,
                   '{actor} did something to {subject}', 'web'
            FROM generate_series(1, 150) g;

            -- A month ago: outside the default window.
            INSERT INTO activity_events ("occurredAt", "actorUserId", "actorRole", action, category, summary, source)
            SELECT now() - interval '30 days' - make_interval(secs => g), 'u1', 'owner', 'pet.updated', 'pet', '{actor} updated a pet', 'web'
            FROM generate_series(1, 5) g;
            """);

    private async Task<(List<JsonElement> Items, int Total, int Pages)> WalkAsync(HttpClient admin, string filter, int limit)
    {
        var items = new List<JsonElement>();
        string? cursor = null;
        var pages = 0;
        int total;
        do
        {
            var response = await admin.GetAsync(
                $"/api/v1/admin/monitoring/activity?limit={limit}{filter}" + (cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var page = await JsonOf(response);
            items.AddRange(page.GetProperty("items").EnumerateArray().Select(i => i.Clone()));
            total = page.GetProperty("total").GetInt32();
            cursor = page.GetProperty("nextCursor").ValueKind == JsonValueKind.Null ? null : page.GetProperty("nextCursor").GetString();
            pages++;
        } while (cursor is not null && pages < 50);
        return (items, total, pages);
    }

    private static void StrictlyNewestFirst(List<JsonElement> items)
    {
        var keys = items.Select(i => (At: i.GetProperty("occurredAt").GetString()!, Id: i.GetProperty("id").GetInt64())).ToList();
        Assert.Equal(keys.Count, keys.Select(k => k.Id).Distinct().Count());
        for (var i = 1; i < keys.Count; i++)
        {
            var order = string.CompareOrdinal(keys[i - 1].At, keys[i].At);
            Assert.True(order > 0 || (order == 0 && keys[i - 1].Id > keys[i].Id), $"out of order at {i}");
        }
    }

    [Fact]
    public async Task The_user_filter_pages_through_actor_and_subject_rows_once_each()
    {
        await SeedAsync();
        var admin = await SignedInAsync(Priya);

        // g % 5 in {0, 1, 2, 4}: 120 of the 150; the row where u1 is both comes once.
        var (items, total, pages) = await WalkAsync(admin, "&userId=u1", limit: 25);

        Assert.Equal(120, items.Count);
        Assert.Equal(120, total);
        Assert.Equal(5, pages);
        StrictlyNewestFirst(items);
        Assert.All(items, i => Assert.True(
            i.GetProperty("actor").ValueKind != JsonValueKind.Null && i.GetProperty("actor").GetProperty("id").GetString() == "u1"
            || i.GetProperty("subject").ValueKind != JsonValueKind.Null && i.GetProperty("subject").GetProperty("id").GetString() == "u1"));
    }

    [Theory]
    [InlineData("&userId=u1&category=booking", 60)]
    [InlineData("&userId=u1&role=system", 30)]
    [InlineData("&userId=u1&action=pet.updated&role=owner", 30)]
    [InlineData("&userId=u2", 30)]
    [InlineData("&targetType=booking&targetId=b-seed-0", 37)]                 // g = 4, 8 … 148
    [InlineData("&userId=u1&targetType=booking&targetId=b-seed-2", 31)]       // g = 2, 6 … 150, less g ≡ 18 (mod 20)
    [InlineData("&category=pet", 75)]
    [InlineData("&source=web", 150)]
    [InlineData("&source=ios", 0)]
    public async Task Filters_combine_with_the_user_filter_and_with_paging(string filter, int expected)
    {
        await SeedAsync();
        var admin = await SignedInAsync(Priya);

        var (items, total, _) = await WalkAsync(admin, filter, limit: 7);

        Assert.Equal(expected, items.Count);
        Assert.Equal(expected, total);
        StrictlyNewestFirst(items);
    }

    [Fact]
    public async Task The_window_defaults_to_a_week_and_can_reach_back_further()
    {
        await SeedAsync();
        var admin = await SignedInAsync(Priya);

        var (recent, _, _) = await WalkAsync(admin, "&userId=u1", limit: 100);
        Assert.Equal(120, recent.Count);

        var from = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-40).ToString("O"));
        var (all, total, _) = await WalkAsync(admin, $"&userId=u1&from={from}", limit: 100);
        Assert.Equal(125, all.Count);
        Assert.Equal(125, total);
        StrictlyNewestFirst(all);
    }

    [Theory]
    [InlineData("action=made.up", "action")]
    [InlineData("category=nope", "category")]
    [InlineData("role=king", "role")]
    [InlineData("source=fax", "source")]
    [InlineData("targetId=b1", "targetType")]
    [InlineData("limit=500", "limit")]
    [InlineData("from=2024-01-01T00:00:00Z&to=2025-06-01T00:00:00Z", "to")]
    public async Task A_bad_filter_is_a_400_naming_the_field(string query, string field)
    {
        var response = await (await SignedInAsync(Priya)).GetAsync($"/api/v1/admin/monitoring/activity?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains((await JsonOf(response)).GetProperty("issues").EnumerateArray(),
            i => i.GetProperty("path").GetString() == field);
    }
}
