using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Legal;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// Notices, acceptances and consents over HTTP (GDPR_PLAN.md Phase 2): what
/// anyone sees, what signup and a guest booking record, the update prompt and
/// the terms gate, and the admin side — who may draft and publish, and that a
/// published version never changes.
///
/// The seed (D002) publishes version 1 of each document, pending legal
/// review, and records every seeded account's acceptance of it.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class LegalEndpointTests(DatabaseFixture db) : IAsyncLifetime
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
        await Calendars.OpenCaretakerAsync(db.ConnectionString, "c1");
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

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = _app.CreateSessionClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = DemoPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    /// <summary>A new draft of <paramref name="kind"/> by Priya; returns its id.</summary>
    private static async Task<string> DraftAsync(HttpClient admin, string kind, string body = "# New version\n\nChanged text.")
    {
        var created = await admin.PostAsJsonAsync("/api/v1/admin/legal", new { kind, title = "New " + kind, body });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await JsonOf(created)).GetProperty("document").GetProperty("id").GetString()!;
    }

    private static async Task<JsonElement> PublishAsync(
        HttpClient admin, string id, bool material = true, string? summary = null, DateTimeOffset? effectiveAt = null)
    {
        var response = await admin.PostAsJsonAsync($"/api/v1/admin/legal/{id}/publish",
            new { legalReview = "pending", materialChange = material, changeSummary = summary, effectiveAt });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await JsonOf(response)).GetProperty("document");
    }

    private static object Booking()
    {
        var start = Calendars.DaysAhead(3, 10);
        return new
        {
            caretakerId = "c1", petIds = new[] { "p1" }, serviceType = "walking",
            startDateTime = start, endDateTime = start.AddHours(1), notes = "", utcOffsetMinutes = 0,
        };
    }

    // ── What anyone sees ────────────────────────────────────────────────

    [Fact]
    public async Task Anyone_sees_the_published_versions_marked_pending_review_and_never_a_draft()
    {
        var priya = await SignedInAsync(Priya);
        var draftId = await DraftAsync(priya, "terms", "# Secret draft\n\nNot published.");

        var anonymous = _app.CreateSessionClient();
        var current = await JsonOf(await anonymous.GetAsync("/api/v1/legal/current"));
        Assert.Equal(TestAgreement.TermsId, current.GetProperty("terms").GetProperty("id").GetString());
        Assert.Equal(TestAgreement.NoticeId, current.GetProperty("privacyNotice").GetProperty("id").GetString());
        Assert.Equal("pending", current.GetProperty("terms").GetProperty("legalReview").GetString());
        Assert.Equal(LegalReview.PendingBanner, current.GetProperty("pendingReviewBanner").GetString());
        Assert.Equal(18, current.GetProperty("minimumAge").GetInt32());

        var terms = await anonymous.GetAsync("/api/v1/legal/terms");
        Assert.Equal(HttpStatusCode.OK, terms.StatusCode);
        var text = (await JsonOf(terms)).GetProperty("body").GetString()!;
        Assert.Contains("DRAFT — PENDING LEGAL REVIEW", text);
        Assert.DoesNotContain("Secret draft", text);

        Assert.Equal(1, (await JsonOf(await anonymous.GetAsync("/api/v1/legal/terms/versions"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/v1/legal/terms?version=2")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/v1/legal/nonsense")).StatusCode);

        // The draft is in the admin list, and only there.
        var overview = await JsonOf(await priya.GetAsync("/api/v1/admin/legal"));
        var draft = overview.GetProperty("documents").EnumerateArray().Single(d => d.GetProperty("id").GetString() == draftId);
        Assert.Equal("draft", draft.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("version").ValueKind);
    }

    // ── Signing up and booking as a guest ────────────────────────────────

    [Fact]
    public async Task Signup_records_the_exact_versions_the_time_the_source_and_the_age()
    {
        var response = await _app.CreateSessionClient().PostAsJsonAsync("/api/v1/auth/signup", new
        {
            name = "Ada Lovelace", email = "ada@example.com", password = "analytical1", agreement = TestAgreement.Body,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var userId = (await JsonOf(response)).GetProperty("user").GetProperty("id").GetString();

        var accepted = await One<(string DocumentId, int Version, string Source, int? Age)>(
            """SELECT "documentId", version, source, "confirmedMinimumAge" FROM terms_acceptances WHERE "userId" = @userId""", new { userId });
        Assert.Equal((TestAgreement.TermsId, 1, "signup", (int?)18), accepted);
        var acknowledged = await One<(string DocumentId, int Version, string Source)>(
            """SELECT "documentId", version, source FROM notice_acknowledgements WHERE "userId" = @userId""", new { userId });
        Assert.Equal((TestAgreement.NoticeId, 1, "signup"), acknowledged);

        // Neither is consent: nothing optional was switched on.
        Assert.Equal(0, await One<int>("""SELECT count(*)::int FROM consents WHERE "userId" = @userId""", new { userId }));
        // No IP address is kept with an acceptance: the table has no column for one.
        Assert.Equal(0, await One<int>(
            """SELECT count(*)::int FROM information_schema.columns WHERE table_name IN ('terms_acceptances', 'notice_acknowledgements', 'consents') AND column_name ILIKE '%ip%'"""));
    }

    [Theory]
    [InlineData(false, TestAgreement.TermsId, TestAgreement.NoticeId, HttpStatusCode.BadRequest, "agreement.ageConfirmed")]
    [InlineData(true, null, TestAgreement.NoticeId, HttpStatusCode.BadRequest, "agreement.termsId")]
    [InlineData(true, TestAgreement.TermsId, null, HttpStatusCode.BadRequest, "agreement.noticeId")]
    [InlineData(true, "ld-old-version", TestAgreement.NoticeId, HttpStatusCode.Conflict, null)]
    public async Task Signup_without_a_complete_agreement_creates_nothing(
        bool age, string? termsId, string? noticeId, HttpStatusCode expected, string? path)
    {
        var response = await _app.CreateSessionClient().PostAsJsonAsync("/api/v1/auth/signup", new
        {
            name = "Ada Lovelace", email = "ada@example.com", password = "analytical1",
            agreement = new { termsId, noticeId, ageConfirmed = age },
        });

        Assert.Equal(expected, response.StatusCode);
        var body = await JsonOf(response);
        if (path is not null)
            Assert.Contains(body.GetProperty("issues").EnumerateArray(), i => i.GetProperty("path").GetString() == path);
        else
            Assert.Equal("documents_changed", body.GetProperty("code").GetString());
        Assert.Equal(0, await One<int>("SELECT count(*)::int FROM users WHERE email = 'ada@example.com'"));
    }

    [Fact]
    public async Task A_guest_accepts_on_their_guest_record_without_an_account()
    {
        var start = Calendars.DaysAhead(3, 10);
        var booking = new
        {
            guest = new { name = "Sam Lee", email = "sam.guest@example.com", phone = "+1 512 555 0100" },
            pet = new { name = "Biscuit", species = "dog", breed = "Beagle", sex = "male", dob = "2021-04-02", weightLbs = 24 },
            booking = new { caretakerId = "c1", serviceType = "walking", startDateTime = start, endDateTime = start.AddHours(1), notes = "", utcOffsetMinutes = 0 },
            saveAccount = false,
        };

        var refused = await _app.CreateSessionClient().PostAsJsonAsync("/api/v1/guest/bookings", booking);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(0, await One<int>("SELECT count(*)::int FROM users WHERE email = 'sam.guest@example.com'"));

        var created = await _app.CreateSessionClient().PostAsJsonAsync("/api/v1/guest/bookings",
            new { booking.guest, booking.pet, booking.booking, booking.saveAccount, agreement = TestAgreement.Body });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var row = await One<(string Status, string Source, int Version)>(
            """
            SELECT u.status, t.source, t.version FROM terms_acceptances t JOIN users u ON u.id = t."userId"
            WHERE u.email = 'sam.guest@example.com'
            """);
        Assert.Equal("guest", row.Status);
        Assert.Equal(("guest_booking", 1), (row.Source, row.Version));
    }

    // ── New versions: the update prompt and the terms gate ──────────────

    [Fact]
    public async Task New_terms_hold_new_bookings_until_accepted_and_both_acceptances_are_kept()
    {
        var priya = await SignedInAsync(Priya);
        var v2 = await PublishAsync(priya, await DraftAsync(priya, "terms"));
        var v2Id = v2.GetProperty("id").GetString()!;
        Assert.Equal(2, v2.GetProperty("version").GetInt32());
        Assert.Equal("current", v2.GetProperty("status").GetString());

        var maya = await SignedInAsync(Maya);

        var pending = (await JsonOf(await maya.GetAsync("/api/v1/me/legal"))).GetProperty("pending");
        var owed = Assert.Single(pending.EnumerateArray());
        Assert.Equal(("terms", "accept", v2Id), (owed.GetProperty("kind").GetString(), owed.GetProperty("action").GetString(), owed.GetProperty("documentId").GetString()));
        Assert.True(owed.GetProperty("isUpdate").GetBoolean());
        Assert.False(owed.GetProperty("needsAgeConfirmation").GetBoolean());

        // Starting something new waits…
        var held = await maya.PostAsJsonAsync("/api/v1/bookings", Booking());
        Assert.Equal(HttpStatusCode.Conflict, held.StatusCode);
        Assert.Equal("terms_required", (await JsonOf(held)).GetProperty("code").GetString());

        // …but reading and the privacy rights do not.
        Assert.Equal(HttpStatusCode.OK, (await maya.GetAsync("/api/v1/bookings")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await maya.GetAsync("/api/v1/me/privacy")).StatusCode);

        // Answering with the version the page showed before it changed.
        var stale = await maya.PostAsJsonAsync("/api/v1/me/legal", new { termsId = TestAgreement.TermsId });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("documents_changed", (await JsonOf(stale)).GetProperty("code").GetString());

        var accepted = await maya.PostAsJsonAsync("/api/v1/me/legal", new { termsId = v2Id });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var status = await JsonOf(accepted);
        Assert.Equal(0, status.GetProperty("pending").GetArrayLength());
        Assert.Equal([1, 2], status.GetProperty("acceptances").EnumerateArray().Select(a => a.GetProperty("version").GetInt32()).Order());

        // Accepting again records nothing more: one row per person per version.
        Assert.Equal(HttpStatusCode.OK, (await maya.PostAsJsonAsync("/api/v1/me/legal", new { termsId = v2Id })).StatusCode);
        Assert.Equal(2, await One<int>("""SELECT count(*)::int FROM terms_acceptances WHERE "userId" = 'u1'"""));
        Assert.Equal(1, await One<int>("""SELECT count(*)::int FROM activity_events WHERE action = 'user.terms_accepted' AND "actorUserId" = 'u1'"""));

        Assert.Equal(HttpStatusCode.Created, (await maya.PostAsJsonAsync("/api/v1/bookings", Booking())).StatusCode);
    }

    [Fact]
    public async Task A_correction_is_not_asked_again_but_must_say_what_changed()
    {
        var priya = await SignedInAsync(Priya);
        var id = await DraftAsync(priya, "terms");

        var unexplained = await priya.PostAsJsonAsync($"/api/v1/admin/legal/{id}/publish",
            new { legalReview = "pending", materialChange = false });
        Assert.Equal(HttpStatusCode.Conflict, unexplained.StatusCode);

        var v2 = await PublishAsync(priya, id, material: false, summary: "Fixed a typo in section 4");
        Assert.False(v2.GetProperty("materialChange").GetBoolean());

        var maya = await SignedInAsync(Maya);
        Assert.Equal(0, (await JsonOf(await maya.GetAsync("/api/v1/me/legal"))).GetProperty("pending").GetArrayLength());
        Assert.Equal(HttpStatusCode.Created, (await maya.PostAsJsonAsync("/api/v1/bookings", Booking())).StatusCode);

        // A new account accepts the version in effect, the correction.
        var current = await JsonOf(await _app.CreateSessionClient().GetAsync("/api/v1/legal/current"));
        Assert.Equal(id, current.GetProperty("terms").GetProperty("id").GetString());
    }

    [Fact]
    public async Task A_new_privacy_notice_is_acknowledged_not_accepted_and_does_not_hold_bookings()
    {
        var priya = await SignedInAsync(Priya);
        var v2Id = (await PublishAsync(priya, await DraftAsync(priya, "privacy_notice"))).GetProperty("id").GetString()!;

        var maya = await SignedInAsync(Maya);
        var owed = Assert.Single((await JsonOf(await maya.GetAsync("/api/v1/me/legal"))).GetProperty("pending").EnumerateArray());
        Assert.Equal(("privacy_notice", "acknowledge"), (owed.GetProperty("kind").GetString(), owed.GetProperty("action").GetString()));
        Assert.Equal(HttpStatusCode.Created, (await maya.PostAsJsonAsync("/api/v1/bookings", Booking())).StatusCode);

        var status = await JsonOf(await maya.PostAsJsonAsync("/api/v1/me/legal", new { noticeId = v2Id }));
        Assert.Equal(0, status.GetProperty("pending").GetArrayLength());
        Assert.Equal(2, status.GetProperty("acknowledgements").GetArrayLength());
        Assert.Equal(0, await One<int>("""SELECT count(*)::int FROM terms_acceptances WHERE "userId" = 'u1' AND version = 2"""));
    }

    [Fact]
    public async Task A_version_effective_later_is_scheduled_and_owed_by_nobody_yet()
    {
        var priya = await SignedInAsync(Priya);
        var v2 = await PublishAsync(priya, await DraftAsync(priya, "terms"), effectiveAt: DateTimeOffset.UtcNow.AddDays(14));
        Assert.Equal("scheduled", v2.GetProperty("status").GetString());

        var current = await JsonOf(await _app.CreateSessionClient().GetAsync("/api/v1/legal/current"));
        Assert.Equal(TestAgreement.TermsId, current.GetProperty("terms").GetProperty("id").GetString());

        var maya = await SignedInAsync(Maya);
        Assert.Equal(0, (await JsonOf(await maya.GetAsync("/api/v1/me/legal"))).GetProperty("pending").GetArrayLength());

        // And no version may take effect before the one published before it.
        var earlier = await priya.PostAsJsonAsync($"/api/v1/admin/legal/{await DraftAsync(priya, "terms")}/publish",
            new { legalReview = "pending", materialChange = true, effectiveAt = DateTimeOffset.UtcNow.AddDays(7) });
        Assert.Equal(HttpStatusCode.Conflict, earlier.StatusCode);
    }

    [Fact]
    public async Task Someone_who_never_confirmed_their_age_confirms_it_with_the_new_terms()
    {
        await Exec("""UPDATE terms_acceptances SET "confirmedMinimumAge" = NULL WHERE "userId" = 'u1'""");
        var priya = await SignedInAsync(Priya);
        var v2Id = (await PublishAsync(priya, await DraftAsync(priya, "terms"))).GetProperty("id").GetString()!;

        var maya = await SignedInAsync(Maya);
        var owed = Assert.Single((await JsonOf(await maya.GetAsync("/api/v1/me/legal"))).GetProperty("pending").EnumerateArray());
        Assert.True(owed.GetProperty("needsAgeConfirmation").GetBoolean());

        var refused = await maya.PostAsJsonAsync("/api/v1/me/legal", new { termsId = v2Id });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await maya.PostAsJsonAsync("/api/v1/me/legal", new { termsId = v2Id, ageConfirmed = true })).StatusCode);
        Assert.Equal(18, await One<int>("""SELECT "confirmedMinimumAge" FROM terms_acceptances WHERE "userId" = 'u1' AND version = 2"""));
    }

    // ── Admin: who may do what ──────────────────────────────────────────

    [Theory]
    [InlineData("GET", "/api/v1/admin/legal")]
    [InlineData("GET", "/api/v1/admin/legal/outstanding")]
    [InlineData("GET", "/api/v1/admin/legal/ld-seed-terms")]
    [InlineData("POST", "/api/v1/admin/legal")]
    [InlineData("PATCH", "/api/v1/admin/legal/ld-seed-terms")]
    [InlineData("DELETE", "/api/v1/admin/legal/ld-seed-terms")]
    [InlineData("POST", "/api/v1/admin/legal/ld-seed-terms/publish")]
    [InlineData("GET", "/api/v1/admin/users/u1/legal")]
    [InlineData("GET", "/api/v1/me/legal")]
    [InlineData("POST", "/api/v1/me/legal")]
    [InlineData("GET", "/api/v1/me/consents")]
    [InlineData("PUT", "/api/v1/me/consents/marketing_email")]
    public async Task Every_legal_route_but_the_public_ones_refuses_an_anonymous_caller(string method, string path)
    {
        var response = await _app.CreateSessionClient().SendAsync(
            new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { }) });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(Maya)]
    [InlineData(Rosa)]
    [InlineData(Tom)]
    public async Task Only_an_admin_drafts_or_publishes_and_only_privacy_staff_see_the_records(string email)
    {
        var priya = await SignedInAsync(Priya);
        var draftId = await DraftAsync(priya, "terms");
        var client = await SignedInAsync(email);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/legal")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/users/u2/legal")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/admin/legal", new { kind = "terms", title = "x", body = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync($"/api/v1/admin/legal/{draftId}", new { body = "mine now" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync($"/api/v1/admin/legal/{draftId}/publish",
            new { legalReview = "pending", materialChange = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/v1/admin/legal/{draftId}")).StatusCode);

        Assert.Equal("draft", await One<string>("SELECT status FROM legal_documents WHERE id = @draftId", new { draftId }));
    }

    [Fact]
    public async Task Publishing_says_whether_a_lawyer_approved_it_and_is_audited()
    {
        var priya = await SignedInAsync(Priya);
        var id = await DraftAsync(priya, "cookie_policy");

        // No review status: refused, so nothing is ever published as approved by default.
        Assert.Equal(HttpStatusCode.BadRequest, (await priya.PostAsJsonAsync($"/api/v1/admin/legal/{id}/publish",
            new { materialChange = true })).StatusCode);
        // Approved needs who approved it.
        Assert.Equal(HttpStatusCode.BadRequest, (await priya.PostAsJsonAsync($"/api/v1/admin/legal/{id}/publish",
            new { legalReview = "approved", materialChange = true })).StatusCode);
        // Pending cannot carry an approval reference.
        Assert.Equal(HttpStatusCode.BadRequest, (await priya.PostAsJsonAsync($"/api/v1/admin/legal/{id}/publish",
            new { legalReview = "pending", approvalReference = "Smith LLP", materialChange = true })).StatusCode);

        var published = await priya.PostAsJsonAsync($"/api/v1/admin/legal/{id}/publish",
            new { legalReview = "approved", approvalReference = "J. Smith, Smith LLP, letter of 2026-12-01", materialChange = true });
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var doc = (await JsonOf(published)).GetProperty("document");
        Assert.Equal("approved", doc.GetProperty("legalReview").GetString());
        Assert.Equal(2, doc.GetProperty("version").GetInt32());
        Assert.Equal("Priya Raman", doc.GetProperty("publishedByName").GetString());

        var audit = await One<(string ActorId, string Metadata)>(
            """SELECT "actorUserId", metadata::text FROM admin_audit_log WHERE action = 'legal.publish' AND "targetId" = @id""", new { id });
        Assert.Equal("u22", audit.ActorId);
        Assert.Contains("\"approvalReference\": \"J. Smith, Smith LLP, letter of 2026-12-01\"", audit.Metadata);
        Assert.Equal(1, await One<int>("SELECT count(*)::int FROM activity_events WHERE action = 'admin.legal.publish'"));
    }

    [Fact]
    public async Task A_published_version_cannot_be_changed_or_deleted_by_anyone()
    {
        var priya = await SignedInAsync(Priya);

        Assert.Equal(HttpStatusCode.Conflict, (await priya.PatchAsJsonAsync($"/api/v1/admin/legal/{TestAgreement.TermsId}",
            new { body = "Rewritten history" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await priya.DeleteAsync($"/api/v1/admin/legal/{TestAgreement.TermsId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await priya.PostAsJsonAsync($"/api/v1/admin/legal/{TestAgreement.TermsId}/publish",
            new { legalReview = "pending", materialChange = true })).StatusCode);

        // Nor directly in the database.
        var update = await Assert.ThrowsAsync<PostgresException>(() =>
            Exec("UPDATE legal_documents SET body = 'Rewritten history' WHERE id = @id", new { id = TestAgreement.TermsId }));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, update.SqlState);
        var delete = await Assert.ThrowsAsync<PostgresException>(() =>
            Exec("DELETE FROM legal_documents WHERE id = @id", new { id = TestAgreement.TermsId }));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, delete.SqlState);
        Assert.DoesNotContain("Rewritten history", await One<string>("SELECT body FROM legal_documents WHERE id = @id", new { id = TestAgreement.TermsId }));
    }

    [Fact]
    public async Task A_draft_is_started_from_the_repository_text_edited_and_deleted()
    {
        var priya = await SignedInAsync(Priya);

        var created = await priya.PostAsJsonAsync("/api/v1/admin/legal", new { kind = "privacy_notice", fromRepositoryDraft = true });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var draft = await JsonOf(created);
        var id = draft.GetProperty("document").GetProperty("id").GetString()!;
        Assert.Contains("DRAFT — PENDING LEGAL REVIEW", draft.GetProperty("body").GetString());
        Assert.Equal("pending", draft.GetProperty("document").GetProperty("legalReview").GetString());

        var edited = await priya.PatchAsJsonAsync($"/api/v1/admin/legal/{id}", new { body = "# Edited", changeSummary = "Shorter" });
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.Equal("# Edited", (await JsonOf(edited)).GetProperty("body").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await priya.DeleteAsync($"/api/v1/admin/legal/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await priya.GetAsync($"/api/v1/admin/legal/{id}")).StatusCode);
        Assert.Equal(3, await One<int>("SELECT count(*)::int FROM admin_audit_log WHERE action = 'legal.draft' AND \"targetId\" = @id", new { id }));
        Assert.Equal(HttpStatusCode.BadRequest, (await priya.PostAsJsonAsync("/api/v1/admin/legal", new { kind = "manifesto", title = "x", body = "x" })).StatusCode);
    }

    [Fact]
    public async Task Admins_see_who_has_not_accepted_and_one_persons_records()
    {
        var priya = await SignedInAsync(Priya);
        var before = await JsonOf(await priya.GetAsync("/api/v1/admin/legal/outstanding?kind=terms"));
        Assert.Equal(0, before.GetProperty("total").GetInt32());

        var v2Id = (await PublishAsync(priya, await DraftAsync(priya, "terms"))).GetProperty("id").GetString()!;
        var everyone = await JsonOf(await priya.GetAsync("/api/v1/admin/legal/outstanding?kind=terms"));
        Assert.Equal(2, everyone.GetProperty("requiredVersion").GetInt32());
        var total = everyone.GetProperty("total").GetInt32();
        Assert.True(total > 0);
        Assert.Contains(everyone.GetProperty("users").EnumerateArray(), u => u.GetProperty("userId").GetString() == "u1");

        var maya = await SignedInAsync(Maya);
        await maya.PostAsJsonAsync("/api/v1/me/legal", new { termsId = v2Id });
        var after = await JsonOf(await priya.GetAsync("/api/v1/admin/legal/outstanding?kind=terms&limit=100"));
        Assert.Equal(total - 1, after.GetProperty("total").GetInt32());
        Assert.DoesNotContain(after.GetProperty("users").EnumerateArray(), u => u.GetProperty("userId").GetString() == "u1");

        var records = await JsonOf(await priya.GetAsync("/api/v1/admin/users/u1/legal"));
        Assert.Equal(["signup", "update_prompt"], records.GetProperty("acceptances").EnumerateArray().Select(a => a.GetProperty("source").GetString()).Order());

        var overview = await JsonOf(await priya.GetAsync("/api/v1/admin/legal"));
        Assert.Contains(overview.GetProperty("outstanding").EnumerateArray(),
            o => o.GetProperty("kind").GetString() == "terms" && o.GetProperty("outstanding").GetInt32() == total - 1);
        Assert.Equal(HttpStatusCode.NotFound, (await priya.GetAsync("/api/v1/admin/legal/outstanding?kind=cookie_policy")).StatusCode);
    }

    // ── Consents ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Marketing_is_off_and_not_offered_by_default_and_withdrawing_always_works()
    {
        var maya = await SignedInAsync(Maya);

        var consents = await JsonOf(await maya.GetAsync("/api/v1/me/consents"));
        var marketing = consents.GetProperty("purposes").EnumerateArray().Single(p => p.GetProperty("key").GetString() == "marketing_email");
        Assert.False(marketing.GetProperty("offered").GetBoolean());
        Assert.False(marketing.GetProperty("granted").GetBoolean());

        var refused = await maya.PutAsJsonAsync("/api/v1/me/consents/marketing_email", new { granted = true });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("not_offered", (await JsonOf(refused)).GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.OK, (await maya.PutAsJsonAsync("/api/v1/me/consents/marketing_email", new { granted = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await maya.PutAsJsonAsync("/api/v1/me/consents/everything", new { granted = true })).StatusCode);
        Assert.Equal(0, await One<int>("SELECT count(*)::int FROM consents"));
    }
}

/// <summary>
/// Phase 2 below HTTP: Google sign-up, consents when they are offered, and the
/// age policy's configuration.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class LegalServiceTests(DatabaseFixture db) : IAsyncLifetime
{
    private CoreHost _core = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _core = new CoreHost(db.ConnectionString, settings: new Dictionary<string, string?>
        {
            ["Legal:Consents:MarketingEmail"] = "true",
        });
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

    private async Task<T> One<T>(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return await conn.QuerySingleAsync<T>(sql, args);
    }

    [Fact]
    public async Task A_new_Google_account_needs_the_agreement_and_records_it_as_google_signup()
    {
        var auth = _core.Get<IAuthService>();
        var identity = new OAuthIdentity("new.google@gmail.com", true, "google-sub-legal", "New Google");

        var refused = await auth.LinkOrCreateOAuthUserAsync(identity);
        Assert.Equal(OAuthFailure.AgreementNeeded, refused.Failure);
        Assert.Equal(0, await One<int>("SELECT count(*)::int FROM users WHERE email = 'new.google@gmail.com'"));

        var (agreement, _) = await _core.Get<ILegalService>().ValidateAgreementAsync(
            new LegalAgreementRequest(TestAgreement.TermsId, TestAgreement.NoticeId, true));
        var created = await auth.LinkOrCreateOAuthUserAsync(identity, agreement);
        Assert.True(created.Created);
        Assert.Equal("google_signup", await One<string>(
            """SELECT source FROM terms_acceptances WHERE "userId" = @id""", new { id = created.User!.Id }));

        // Signing in again later is not a new agreement, and needs none.
        var again = await auth.LinkOrCreateOAuthUserAsync(identity);
        Assert.Null(again.Failure);
        Assert.Equal(1, await One<int>("""SELECT count(*)::int FROM terms_acceptances WHERE "userId" = @id""", new { id = created.User.Id }));
    }

    [Fact]
    public async Task Marketing_consent_is_given_explicitly_withdrawn_and_its_history_kept()
    {
        var legal = _core.Get<ILegalService>();
        Assert.False((await legal.ConsentsAsync("u1")).Purposes.Single(p => p.Key == LegalPolicy.MarketingEmail).Granted);

        var (granted, refusal) = await legal.SetConsentAsync("u1", LegalPolicy.MarketingEmail, true);
        Assert.Null(refusal);
        var purpose = granted!.Purposes.Single(p => p.Key == LegalPolicy.MarketingEmail);
        Assert.True(purpose.Offered && purpose.Granted);
        var record = Assert.Single(granted.History);
        Assert.Equal(("your_data", 1), (record.Source, record.NoticeVersion));

        // Giving it twice is still one consent.
        await legal.SetConsentAsync("u1", LegalPolicy.MarketingEmail, true);
        Assert.Single((await legal.ConsentsAsync("u1")).History);

        var (withdrawn, _) = await legal.SetConsentAsync("u1", LegalPolicy.MarketingEmail, false);
        Assert.False(withdrawn!.Purposes.Single(p => p.Key == LegalPolicy.MarketingEmail).Granted);
        Assert.NotNull(Assert.Single(withdrawn.History).WithdrawnAt);

        // Given again: a new record; the withdrawn one stays.
        var (again, _) = await legal.SetConsentAsync("u1", LegalPolicy.MarketingEmail, true);
        Assert.Equal(2, again!.History.Count);
        Assert.Single(again.History, h => h.WithdrawnAt is null);

        Assert.Equal(["user.consent_granted", "user.consent_granted", "user.consent_withdrawn"],
            (await QueryStrings("""SELECT action FROM activity_events WHERE action LIKE 'user.consent%' AND "actorUserId" = 'u1' ORDER BY action""")));
    }

    private async Task<List<string>> QueryStrings(string sql)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return [.. await conn.QueryAsync<string>(sql)];
    }

    [Fact]
    public void The_minimum_age_is_configurable_per_country_and_never_below_13()
    {
        static LegalPolicy With(params (string Key, string Value)[] values) => new(new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build());

        Assert.Equal(18, With().MinimumAgeFor(null));
        Assert.Equal(16, With(("Legal:MinimumAge", "16")).MinimumAgeFor(null));
        Assert.Equal(13, With(("Legal:MinimumAge", "10")).MinimumAgeFor(null));

        var byCountry = With(("Legal:MinimumAgeByCountry:de", "16"), ("Legal:MinimumAgeByCountry:GB", "not a number"));
        Assert.Equal(16, byCountry.MinimumAgeFor("DE"));
        Assert.Equal(18, byCountry.MinimumAgeFor("GB"));
        Assert.Equal(18, byCountry.MinimumAgeFor("FR"));
        Assert.Equal(18, byCountry.MinimumAgeFor(null));

        Assert.All(With().Purposes, p => Assert.False(p.Offered));
    }

    [Fact]
    public async Task The_configured_age_is_what_signup_asks_for_and_records()
    {
        await using var core = new CoreHost(db.ConnectionString, settings: new Dictionary<string, string?> { ["Legal:MinimumAge"] = "21" });
        var legal = core.Get<ILegalService>();

        Assert.Equal(21, (await legal.CurrentAsync()).MinimumAge);
        var (_, refusal) = await legal.ValidateAgreementAsync(new LegalAgreementRequest(TestAgreement.TermsId, TestAgreement.NoticeId, false));
        Assert.Contains("21", refusal!.Message);
        var (agreement, _) = await legal.ValidateAgreementAsync(new LegalAgreementRequest(TestAgreement.TermsId, TestAgreement.NoticeId, true));
        Assert.Equal(21, agreement!.MinimumAge);
    }
}
