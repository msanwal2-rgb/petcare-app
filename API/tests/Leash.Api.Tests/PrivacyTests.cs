using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Privacy;
using Leash.Core.Services.Interfaces;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// The privacy rights (GDPR_PLAN.md Phase 4) at the service level, on the
/// everything account: the copy of a person's data and what stays out of it,
/// the portable file, the downloads' window, the register's deadlines, the
/// staff actions and their audit, and changing the email.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class PrivacyTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string X = EverythingAccount.Id;
    private static readonly StaffActor Admin = new("u22", "203.0.113.7");

    private CoreHost _core = null!;
    private IPrivacyService _privacy = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        await EverythingAccount.SeedAsync(db.ConnectionString);

        // Somebody else's booking with the person as caretaker: theirs to see
        // that it happened, not the owner's note or name.
        await Exec(
            """
            INSERT INTO bookings
            SELECT (jsonb_populate_record(NULL::bookings, to_jsonb(b) || jsonb_build_object(
                'id', 'ux-b2', 'ownerId', 'u1', 'caretakerId', 'ux-c', 'petIds', ARRAY['p1'], 'notes', 'Secret owner note', 'status', 'completed'))).*
            FROM bookings b WHERE id = 'b1'
            """);

        _core = new CoreHost(db.ConnectionString);
        _privacy = _core.Get<IPrivacyService>();
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

    private async Task<T> One<T>(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return await conn.QuerySingleAsync<T>(sql, args ?? new { id = X });
    }

    private async Task Exec(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        await conn.ExecuteAsync(sql, args ?? new { id = X });
    }

    private async Task<PrivacyRequestDto> AskAsync(string type, string? details = null, string? password = EverythingAccount.Password)
    {
        var (request, refusal) = await _privacy.RequestAsync(X, new CreatePrivacyRequest(type, details, password));
        Assert.Null(refusal);
        return request!;
    }

    private async Task<(string Text, ExportFile File)> DownloadAsync(string requestId, string format = "json")
    {
        var (file, refusal) = await _privacy.DownloadAsync(X, requestId, format);
        Assert.Null(refusal);
        return (Encoding.UTF8.GetString(file!.Content), file);
    }

    private async Task<AdminPrivacyRequestDto> RecordAsync(
        string type, string? userId = X, string? contact = null, DateTimeOffset? receivedAt = null, string channel = PrivacyChannels.Email)
    {
        var (request, refusal) = await _privacy.RecordAsync(Admin,
            new AdminCreatePrivacyRequest(type, channel, userId, contact, "Asked by email", receivedAt));
        Assert.Null(refusal);
        return request!;
    }

    private async Task<AdminPrivacyRequestDto> ActAsync(string id, string action, string? reason = null, string? outcome = null, string? purpose = null)
    {
        var (request, refusal) = await _privacy.ApplyAsync(Admin, id, new AdminPrivacyActionRequest(action, reason, outcome, purpose));
        Assert.Null(refusal);
        return request!;
    }

    private async Task<AdminRefusal> RefusedAsync(string id, string action, string? reason = null, string? purpose = null)
    {
        var (_, refusal) = await _privacy.ApplyAsync(Admin, id, new AdminPrivacyActionRequest(action, reason, null, purpose));
        return refusal!;
    }

    private static string TokenOf(string link) => Uri.UnescapeDataString(new Uri(link).Fragment.TrimStart('#')["token=".Length..]);

    // ── The copy (Art. 15) ───────────────────────────────────────────────

    [Fact]
    public async Task A_copy_has_every_section_the_person_has_rows_in_with_the_columns_the_map_returns()
    {
        var request = await AskAsync(PrivacyRequestTypes.Access);
        Assert.Equal((PrivacyRequestStatuses.Completed, true), (request.Status, request.Downloadable));
        Assert.Equal(request.ReceivedAt + PrivacyDeadlines.DownloadWindow, request.AvailableUntil);

        var (text, file) = await DownloadAsync(request.Id);
        Assert.Equal("application/json", file.ContentType);
        Assert.EndsWith(".json", file.FileName);
        var root = JsonDocument.Parse(text).RootElement;
        Assert.Equal(("access", X), (root.GetProperty("kind").GetString(), root.GetProperty("account").GetString()));

        var sections = root.GetProperty("sections");
        string[] expected =
        [
            "account", "pets", "health-records", "caretaker-profile", "caretaker-rates", "caretaker-availability",
            "bookings-made", "bookings-received", "messages-sent", "messages-received", "reviews-written", "reviews-received",
            "vet-profile", "vet-availability", "appointments-made", "shelter-profile", "listings", "applications-made",
            "orders", "notifications", "activity-yours", "activity-about-you", "privacy-requests",
        ];
        Assert.All(expected, key => Assert.True(sections.TryGetProperty(key, out _), $"No \"{key}\" section"));

        // Every row of every section has exactly the columns the map says access returns.
        foreach (var section in sections.EnumerateObject())
        {
            var plan = ExportPlan.Sections.Single(s => s.Key == section.Name);
            var columns = ExportPlan.Columns(plan, ExportKind.Access).Select(c => c.Location.Column).ToList();
            Assert.NotEmpty(section.Value.GetProperty("purposes").EnumerateArray());
            Assert.False(string.IsNullOrEmpty(section.Value.GetProperty("kept").GetString()));
            Assert.All(section.Value.GetProperty("rows").EnumerateArray(),
                row => Assert.Equal(columns, row.EnumerateObject().Select(p => p.Name).ToList()));
        }

        // The person's own words, as they wrote them.
        Assert.Contains("Bites the mailman", text);
        Assert.Contains("Call me on 555-0100", text);
        Assert.Contains("Will do", text);           // a message to them
        Assert.Contains("Erin was lovely", text);   // a review of them
        Assert.Contains("You added Pickles (dog)", text);
        Assert.True(root.GetProperty("elsewhere").GetArrayLength() > 0);
    }

    [Fact]
    public async Task A_copy_leaves_out_credentials_and_other_peoples_words_names_and_addresses()
    {
        var request = await AskAsync(PrivacyRequestTypes.Access);
        var (text, _) = await DownloadAsync(request.Id);

        Assert.DoesNotContain(await One<string>("""SELECT "passwordHash" FROM users WHERE id = @id"""), text);
        Assert.DoesNotContain("hash-ux", text);     // the refresh token
        Assert.DoesNotContain("vhash-ux", text);    // the verification token

        // The booking they took: when and what, not the owner's note.
        var sections = JsonDocument.Parse(text).RootElement.GetProperty("sections");
        var received = Assert.Single(sections.GetProperty("bookings-received").GetProperty("rows").EnumerateArray());
        Assert.False(received.TryGetProperty("ownerId", out _));
        Assert.DoesNotContain("Secret owner note", text);

        // What the caretaker did about them: no name, no address.
        Assert.Contains("Another person accepted your booking", text);
        Assert.DoesNotContain(await One<string>("SELECT name FROM users WHERE id = 'u7'"), text);
        Assert.DoesNotContain(await One<string>("SELECT email FROM users WHERE id = 'u7'"), text);
        Assert.DoesNotContain("198.51.100.7", text);
        Assert.DoesNotContain("u24", text);         // whom they applied to, as an id
    }

    [Fact]
    public async Task The_page_version_is_self_contained()
    {
        var request = await AskAsync(PrivacyRequestTypes.Access);
        var (html, file) = await DownloadAsync(request.Id, "html");

        Assert.StartsWith("text/html", file.ContentType);
        Assert.Contains("Bites the mailman", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<link", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("src=", html, StringComparison.OrdinalIgnoreCase);
    }

    // ── The portable file (Art. 20) ──────────────────────────────────────

    [Fact]
    public async Task A_portable_file_has_only_what_the_person_provided()
    {
        var request = await AskAsync(PrivacyRequestTypes.Portability);
        var (text, file) = await DownloadAsync(request.Id);
        Assert.Contains("portable", file.FileName);

        var root = JsonDocument.Parse(text).RootElement;
        Assert.Equal("portability", root.GetProperty("kind").GetString());
        Assert.False(root.TryGetProperty("elsewhere", out _));

        var sections = root.GetProperty("sections");
        Assert.True(sections.TryGetProperty("pets", out _));
        foreach (var section in sections.EnumerateObject())
        {
            var plan = ExportPlan.Sections.Single(s => s.Key == section.Name);
            Assert.True(plan.Provided, $"\"{section.Name}\" is not something the person provided");
            Assert.False(section.Value.TryGetProperty("purposes", out _));

            var portable = PersonalDataMap.Tables.Single(t => t.Table == plan.Table).Rules
                .Where(r => r.Export == ExportRule.AccessAndPortability).Select(r => r.Location.Column).ToHashSet();
            Assert.All(section.Value.GetProperty("rows").EnumerateArray(),
                row => Assert.All(row.EnumerateObject(), p => Assert.Contains(p.Name, portable)));
        }

        // Records about them that they did not write stay out.
        Assert.False(sections.TryGetProperty("reviews-received", out _));
        Assert.False(sections.TryGetProperty("activity-yours", out _));
        Assert.DoesNotContain("Erin was lovely", text);
    }

    // ── Proving it is them, and the window ───────────────────────────────

    [Fact]
    public async Task A_download_needs_the_password_or_a_recent_sign_in()
    {
        var (_, wrong) = await _privacy.RequestAsync(X, new CreatePrivacyRequest(PrivacyRequestTypes.Access, null, "not-it"));
        Assert.Equal(PrivacyFailure.WrongPassword, wrong!.Kind);
        var (_, missing) = await _privacy.RequestAsync(X, new CreatePrivacyRequest(PrivacyRequestTypes.Access));
        Assert.Equal(PrivacyFailure.WrongPassword, missing!.Kind);

        // Google only: signing in again is the proof.
        await Exec("""UPDATE users SET "passwordHash" = NULL, "lastLoginAt" = now() - interval '1 hour' WHERE id = @id""");
        var (_, stale) = await _privacy.RequestAsync(X, new CreatePrivacyRequest(PrivacyRequestTypes.Access));
        Assert.Equal(PrivacyFailure.SignInAgain, stale!.Kind);
        Assert.Equal("recent_sign_in", (await _privacy.OverviewAsync(X))!.Confirm);

        await Exec("""UPDATE users SET "lastLoginAt" = now() WHERE id = @id""");
        await AskAsync(PrivacyRequestTypes.Access, password: null);
        Assert.Equal(0, await One<int>("SELECT count(*)::int FROM privacy_requests WHERE \"userId\" = @id AND status = 'open'"));
    }

    [Fact]
    public async Task A_download_lasts_seven_days_and_a_new_one_replaces_it()
    {
        var first = await AskAsync(PrivacyRequestTypes.Access);
        var second = await AskAsync(PrivacyRequestTypes.Access);

        var (_, replaced) = await _privacy.DownloadAsync(X, first.Id, "json");
        Assert.Equal(PrivacyFailure.Expired, replaced!.Kind);
        await DownloadAsync(second.Id);
        Assert.NotNull(await One<DateTimeOffset?>("SELECT \"downloadedAt\" FROM privacy_requests WHERE id = @id", new { id = second.Id }));
        Assert.Equal(1, await One<int>("SELECT count(*)::int FROM activity_events WHERE action = 'user.data_downloaded' AND \"actorUserId\" = @id"));

        // Portability is its own download: asking for it leaves the copy alone.
        await AskAsync(PrivacyRequestTypes.Portability);
        await DownloadAsync(second.Id);

        await Exec("""UPDATE privacy_requests SET "availableUntil" = now() - interval '1 minute' WHERE id = @id""", new { id = second.Id });
        var (_, expired) = await _privacy.DownloadAsync(X, second.Id, "json");
        Assert.Equal(PrivacyFailure.Expired, expired!.Kind);
        Assert.False((await _privacy.OverviewAsync(X))!.Requests.Single(r => r.Id == second.Id).Downloadable);
    }

    [Fact]
    public async Task Nobody_downloads_someone_elses_copy()
    {
        var request = await AskAsync(PrivacyRequestTypes.Access);

        var (_, other) = await _privacy.DownloadAsync("u1", request.Id, "json");
        Assert.Equal(PrivacyFailure.NotFound, other!.Kind);
        var (_, format) = await _privacy.DownloadAsync(X, request.Id, "xml");
        Assert.Equal(PrivacyFailure.Invalid, format!.Kind);
    }

    // ── Requests staff answer ────────────────────────────────────────────

    [Fact]
    public async Task Other_requests_wait_for_staff_one_of_a_kind_at_a_time()
    {
        var request = await AskAsync(PrivacyRequestTypes.Rectification, "My phone number is wrong");
        Assert.Equal(PrivacyRequestStatuses.Open, request.Status);
        Assert.Equal(request.ReceivedAt.AddMonths(1), request.DueAt);
        Assert.False(request.Downloadable);

        var (_, twice) = await _privacy.RequestAsync(X, new CreatePrivacyRequest(PrivacyRequestTypes.Rectification, "Again"));
        Assert.Equal(PrivacyFailure.Conflict, twice!.Kind);

        var (withdrawn, _) = await _privacy.WithdrawAsync(X, request.Id);
        Assert.Equal(PrivacyRequestStatuses.Withdrawn, withdrawn!.Status);
        var (_, again) = await _privacy.WithdrawAsync(X, request.Id);
        Assert.Equal(PrivacyFailure.Conflict, again!.Kind);
        await AskAsync(PrivacyRequestTypes.Rectification, "My phone number is still wrong");
    }

    [Fact]
    public async Task The_register_shows_the_most_overdue_first_and_counts_what_is_owed()
    {
        var now = DateTimeOffset.UtcNow;
        var late = await RecordAsync(PrivacyRequestTypes.Access, contact: "someone@example.com", userId: null, receivedAt: now.AddMonths(-2));
        var soon = await RecordAsync(PrivacyRequestTypes.Restriction, receivedAt: now.AddDays(-20));
        var fresh = await RecordAsync(PrivacyRequestTypes.Objection);
        var done = await AskAsync(PrivacyRequestTypes.Access);

        Assert.True(late.Overdue);
        Assert.Equal(late.ReceivedAt.AddMonths(1), late.DueAt);
        Assert.Equal(X, soon.UserId);
        Assert.Equal(EverythingAccount.Email, soon.ContactEmail);

        var (page, _) = await _privacy.SearchAsync("u22", new AdminPrivacyQuery());
        Assert.Equal([late.Id, soon.Id, fresh.Id, done.Id], page!.Items.Select(r => r.Id).ToArray());
        Assert.Equal((4, 3, 1), (page.Total, page.OpenCount, page.OverdueCount));

        var (open, _) = await _privacy.SearchAsync("u22", new AdminPrivacyQuery(Status: PrivacyRequestStatuses.Open, Type: PrivacyRequestTypes.Objection));
        Assert.Equal([fresh.Id], open!.Items.Select(r => r.Id).ToArray());

        var (_, future) = await _privacy.RecordAsync(Admin,
            new AdminCreatePrivacyRequest(PrivacyRequestTypes.Access, PrivacyChannels.Phone, X, null, null, now.AddDays(1)));
        Assert.Equal(AdminFailure.Conflict, future!.Kind);
    }

    [Fact]
    public async Task An_extension_is_once_with_a_reason_the_person_is_told()
    {
        var request = await RecordAsync(PrivacyRequestTypes.Access, receivedAt: DateTimeOffset.UtcNow.AddDays(-25));

        Assert.Equal(AdminFailure.Conflict, (await RefusedAsync(request.Id, "extend")).Kind);
        var extended = await ActAsync(request.Id, "extend", reason: "Three years of records to gather");
        Assert.Equal(request.ReceivedAt.AddMonths(3), extended.DueAt);
        Assert.NotNull(extended.ExtendedAt);
        Assert.Equal(AdminFailure.Conflict, (await RefusedAsync(request.Id, "extend", reason: "More")).Kind);

        var mail = Assert.Single(_core.Mailer.Sent);
        Assert.Equal(EverythingAccount.Email, mail.To);
        Assert.Contains("Three years of records to gather", mail.Text);
    }

    [Fact]
    public async Task Completing_needs_a_verified_identity_then_applies_the_right()
    {
        var restriction = await RecordAsync(PrivacyRequestTypes.Restriction);
        Assert.Equal(AdminFailure.Conflict, (await RefusedAsync(restriction.Id, "complete")).Kind);

        await ActAsync(restriction.Id, "verify_identity");
        var assigned = await ActAsync(restriction.Id, "assign");
        Assert.Equal("u22", assigned.AssignedTo);
        var restricted = await ActAsync(restriction.Id, "complete");
        Assert.Equal(PrivacyRequestStatuses.Completed, restricted.Status);
        Assert.NotNull(restricted.RestrictedAt);
        Assert.Equal(AdminFailure.Conflict, (await RefusedAsync(restriction.Id, "complete")).Kind);

        var lifted = await ActAsync(restriction.Id, "lift_restriction");
        Assert.Null(lifted.RestrictedAt);

        var objection = await RecordAsync(PrivacyRequestTypes.Objection);
        await ActAsync(objection.Id, "verify_identity");
        Assert.Equal(AdminFailure.Conflict, (await RefusedAsync(objection.Id, "complete")).Kind);
        var upheld = await ActAsync(objection.Id, "complete", purpose: "P14");
        Assert.Equal(new[] { "P14" }, upheld.ObjectedTo);
        Assert.Contains("admin business overview", upheld.Outcome);

        var refused = await RecordAsync(PrivacyRequestTypes.Rectification);
        Assert.Equal(AdminFailure.Conflict, (await RefusedAsync(refused.Id, "refuse")).Kind);
        var answered = await ActAsync(refused.Id, "refuse", reason: "The record is correct");
        Assert.Equal((PrivacyRequestStatuses.Refused, "The record is correct"), (answered.Status, answered.Outcome));
    }

    [Fact]
    public async Task Staff_complete_a_copy_for_someone_who_wrote_in_and_can_download_it_for_them()
    {
        var request = await RecordAsync(PrivacyRequestTypes.Access, contact: "erin.other@example.com");

        var (_, unverified) = await _privacy.ExportAsync(Admin, request.Id, "json");
        Assert.Equal(AdminFailure.Conflict, unverified!.Kind);

        await ActAsync(request.Id, "verify_identity");
        var (file, refusal) = await _privacy.ExportAsync(Admin, request.Id, "json");
        Assert.Null(refusal);
        Assert.Contains("Bites the mailman", Encoding.UTF8.GetString(file!.Content));
        Assert.Equal(1, await One<int>("SELECT count(*)::int FROM admin_audit_log WHERE action = 'privacy.export' AND \"targetId\" = @id", new { id = request.Id }));

        // Completing it puts the download in the person's account too.
        var completed = await ActAsync(request.Id, "complete");
        Assert.NotNull(completed.AvailableUntil);
        Assert.True((await _privacy.OverviewAsync(X))!.Requests.Single(r => r.Id == request.Id).Downloadable);
        Assert.Equal("erin.other@example.com", Assert.Single(_core.Mailer.Sent).To);
    }

    [Fact]
    public async Task An_erasure_request_runs_the_erasure_job()
    {
        var request = await RecordAsync(PrivacyRequestTypes.Erasure, contact: "erin.other@example.com");
        await ActAsync(request.Id, "verify_identity");

        var completed = await ActAsync(request.Id, "complete");
        Assert.Equal(PrivacyRequestStatuses.Completed, completed.Status);
        Assert.Equal(AccountStatus.Deleted, await One<string>("SELECT status FROM users WHERE id = @id"));

        // The record of what was asked stays; the address and words are gone, and stay gone.
        var row = await One<(string Contact, string Details, string Status)>(
            "SELECT \"contactEmail\", details, status FROM privacy_requests WHERE id = @id", new { id = request.Id });
        Assert.Equal(("", "", PrivacyRequestStatuses.Completed), row);
        Assert.Equal(1, await One<int>("SELECT count(*)::int FROM admin_audit_log WHERE action = 'user.delete' AND \"targetId\" = @id"));
    }

    [Fact]
    public async Task An_erasure_request_stops_at_blockers_until_staff_give_a_reason()
    {
        await Exec("UPDATE bookings SET status = 'accepted' WHERE id = 'ux-b1'");
        var request = await RecordAsync(PrivacyRequestTypes.Erasure);
        await ActAsync(request.Id, "verify_identity");

        var blocked = await RefusedAsync(request.Id, "complete");
        Assert.Equal(AdminFailure.Conflict, blocked.Kind);
        Assert.NotEmpty(blocked.Blockers!);
        Assert.Equal(AccountStatus.Active, await One<string>("SELECT status FROM users WHERE id = @id"));

        await ActAsync(request.Id, "complete", reason: "The booking is cancelled with the account");
        Assert.Equal(AccountStatus.Deleted, await One<string>("SELECT status FROM users WHERE id = @id"));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("{support}", false)]
    [InlineData("{privacy}", true)]
    public async Task The_register_needs_the_privacy_role_and_every_view_is_audited(string? roles, bool allowed)
    {
        await Exec("""UPDATE users SET "staffRoles" = @roles::text[] WHERE id = 'u3'""", new { roles });
        var request = await RecordAsync(PrivacyRequestTypes.Access);

        var (page, refusal) = await _privacy.SearchAsync("u3", new AdminPrivacyQuery());
        Assert.Equal(allowed, page is not null);
        if (!allowed) Assert.Equal(AdminFailure.NotStaff, refusal!.Kind);

        var (view, _) = await _privacy.GetAsync(new StaffActor("u3"), request.Id);
        Assert.Equal(allowed, view is not null);
        Assert.Equal(allowed ? 1 : 0, await One<int>(
            "SELECT count(*)::int FROM admin_audit_log WHERE action = 'privacy.view' AND \"actorUserId\" = 'u3'"));
    }

    // ── Changing the email (G12) ─────────────────────────────────────────

    [Fact]
    public async Task A_new_email_waits_for_its_link_and_the_old_address_is_told()
    {
        var (_, wrong) = await _privacy.ChangeEmailAsync(X, new ChangeEmailRequest("erin.new@example.com", "not-it"));
        Assert.Equal(PrivacyFailure.WrongPassword, wrong!.Kind);
        var taken = await One<string>("SELECT email FROM users WHERE id = 'u1'");
        var (_, clash) = await _privacy.ChangeEmailAsync(X, new ChangeEmailRequest(taken.ToUpperInvariant(), EverythingAccount.Password));
        Assert.Equal(PrivacyFailure.Conflict, clash!.Kind);

        var (first, _) = await _privacy.ChangeEmailAsync(X, new ChangeEmailRequest("Typo@Example.com", EverythingAccount.Password));
        var (started, _) = await _privacy.ChangeEmailAsync(X, new ChangeEmailRequest(" Erin.New@Example.com ", EverythingAccount.Password));
        Assert.Equal("erin.new@example.com", started!.PendingEmail);

        // Nothing changes until the link is used; the first link was replaced.
        var overview = (await _privacy.OverviewAsync(X))!;
        Assert.Equal((EverythingAccount.Email, "erin.new@example.com"), (overview.Email, overview.PendingEmail));
        Assert.Equal(ConfirmEmailOutcome.InvalidLink, await _privacy.ConfirmEmailAsync(TokenOf(first!.DevLink!)));
        Assert.Equal("erin.new@example.com", _core.Mailer.Sent[^1].To);

        Assert.Equal(ConfirmEmailOutcome.Changed, await _privacy.ConfirmEmailAsync(TokenOf(started.DevLink!)));
        var user = await One<(string Email, bool Verified, string? Pending)>("""SELECT email, verified, "pendingEmail" FROM users WHERE id = @id""");
        Assert.Equal(("erin.new@example.com", true, null), user);
        var told = _core.Mailer.Sent[^1];
        Assert.Equal((EverythingAccount.Email, "Your Leash email was changed"), (told.To, told.Subject));
        Assert.DoesNotContain("erin.new", told.Text);
        Assert.Equal(1, await One<int>("SELECT count(*)::int FROM activity_events WHERE action = 'user.email_changed' AND \"actorUserId\" = @id"));

        Assert.Equal(ConfirmEmailOutcome.InvalidLink, await _privacy.ConfirmEmailAsync(TokenOf(started.DevLink!)));
    }

    [Fact]
    public async Task A_link_for_an_address_someone_else_took_meanwhile_says_so()
    {
        var (started, _) = await _privacy.ChangeEmailAsync(X, new ChangeEmailRequest("erin.new@example.com", EverythingAccount.Password));
        await Exec("UPDATE users SET email = 'erin.new@example.com' WHERE id = 'u2'");

        Assert.Equal(ConfirmEmailOutcome.Taken, await _privacy.ConfirmEmailAsync(TokenOf(started!.DevLink!)));
        Assert.Equal((EverythingAccount.Email, (string?)null),
            await One<(string, string?)>("""SELECT email, "pendingEmail" FROM users WHERE id = @id"""));
    }

    [Fact]
    public async Task A_cancelled_change_makes_its_link_useless()
    {
        var (started, _) = await _privacy.ChangeEmailAsync(X, new ChangeEmailRequest("erin.new@example.com", EverythingAccount.Password));
        await _privacy.CancelEmailChangeAsync(X);

        Assert.Equal(ConfirmEmailOutcome.InvalidLink, await _privacy.ConfirmEmailAsync(TokenOf(started!.DevLink!)));
        Assert.Equal(EverythingAccount.Email, await One<string>("SELECT email FROM users WHERE id = @id"));
    }
}

/// <summary>The privacy endpoints over HTTP: status codes, headers, and who may call what.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class PrivacyEndpointTests(DatabaseFixture db) : IAsyncLifetime
{
    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        await EverythingAccount.SeedAsync(db.ConnectionString);
        await using (var conn = new NpgsqlConnection(db.ConnectionString))
            await conn.ExecuteAsync("""UPDATE users SET "passwordHash" = (SELECT "passwordHash" FROM users WHERE id = 'u1') WHERE id = 'u22'""");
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
    public async Task A_copy_is_asked_for_and_downloaded_as_an_uncached_attachment()
    {
        var client = await SignedInAsync(EverythingAccount.Email);

        var created = await client.PostAsJsonAsync("/api/v1/me/privacy-requests", new { type = "access", password = EverythingAccount.Password });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await JsonOf(created)).GetProperty("id").GetString();

        var download = await client.GetAsync($"/api/v1/me/privacy-requests/{id}/download?format=json");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/json", download.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
        Assert.True(download.Headers.CacheControl!.NoStore);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/me/privacy-requests/{id}/download?format=xml")).StatusCode);
        var overview = await JsonOf(await client.GetAsync("/api/v1/me/privacy"));
        Assert.Equal(1, overview.GetProperty("requests").GetArrayLength());

        await using (var conn = new NpgsqlConnection(db.ConnectionString))
            await conn.ExecuteAsync("""UPDATE privacy_requests SET "availableUntil" = now() - interval '1 minute'""");
        Assert.Equal(HttpStatusCode.Gone, (await client.GetAsync($"/api/v1/me/privacy-requests/{id}/download")).StatusCode);
    }

    [Fact]
    public async Task Refusals_have_their_own_status_codes()
    {
        var client = await SignedInAsync(EverythingAccount.Email);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/me/privacy-requests",
            new { type = "access", password = "not-it" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/me/privacy-requests",
            new { type = "erasure" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/me/privacy-requests",
            new { type = "rectification" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/me/privacy-requests/prq_nope/download")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _app.CreateSessionClient().GetAsync("/api/v1/me/privacy")).StatusCode);

        // Only staff with the privacy role see the register.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/privacy-requests")).StatusCode);
    }

    [Fact]
    public async Task The_email_is_changed_through_a_link_that_works_signed_out()
    {
        var client = await SignedInAsync(EverythingAccount.Email);

        var started = await client.PostAsJsonAsync("/api/v1/me/email", new { newEmail = "erin.new@example.com", password = EverythingAccount.Password });
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var body = await JsonOf(started);
        Assert.Equal("erin.new@example.com", body.GetProperty("pendingEmail").GetString());
        var link = body.GetProperty("devLink").GetString()!;
        var raw = Uri.UnescapeDataString(new Uri(link).Fragment.TrimStart('#')["token=".Length..]);

        var anonymous = _app.CreateSessionClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsJsonAsync("/api/v1/auth/email/confirm", new { token = "nope" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync("/api/v1/auth/email/confirm", new { token = raw })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await SignedInAsync("erin.new@example.com")).GetAsync("/api/v1/me/privacy")).StatusCode);
    }

    [Fact]
    public async Task Staff_record_act_on_and_export_a_request()
    {
        var admin = await SignedInAsync(await EmailOf("u22"));

        var created = await admin.PostAsJsonAsync("/api/v1/admin/privacy-requests",
            new { type = "access", channel = "email", userId = EverythingAccount.Id, details = "By email" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await JsonOf(created)).GetProperty("id").GetString();

        Assert.Equal(HttpStatusCode.Conflict, (await admin.GetAsync($"/api/v1/admin/privacy-requests/{id}/export")).StatusCode);
        var verified = await admin.PatchAsJsonAsync($"/api/v1/admin/privacy-requests/{id}", new { action = "verify_identity" });
        Assert.Equal("verified", (await JsonOf(verified)).GetProperty("identityStatus").GetString());

        var export = await admin.GetAsync($"/api/v1/admin/privacy-requests/{id}/export?format=html");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal("text/html", export.Content.Headers.ContentType!.MediaType);

        var list = await JsonOf(await admin.GetAsync("/api/v1/admin/privacy-requests"));
        Assert.Equal(1, list.GetProperty("openCount").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PatchAsJsonAsync($"/api/v1/admin/privacy-requests/{id}",
            new { action = "delete_everything" })).StatusCode);
    }

    private async Task<string> EmailOf(string userId)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return await conn.QuerySingleAsync<string>("SELECT email FROM users WHERE id = @userId", new { userId });
    }
}
