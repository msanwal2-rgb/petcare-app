using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Payments;
using Leash.Core.Persistence;
using Leash.Core.Privacy;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// The retention job (GDPR_PLAN.md Phase 5): every rule with rows on both
/// sides of its cut-off, and a second run straight after that changes
/// nothing. Then the deleted-accounts register and the restore gate.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class RetentionTests(DatabaseFixture db) : IAsyncLifetime
{
    private CoreHost _core = null!;
    private FakeSubscriptions _stripe = null!;
    private DateTimeOffset _now;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _stripe = new FakeSubscriptions();
        _core = new CoreHost(db.ConnectionString, services => services.AddSingleton<ISubscriptionProvider>(_stripe));
        _now = Ids.Now();
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

    private Task<RetentionReport> RunAsync(DateTimeOffset? at = null)
        => _core.Get<IPrivacyRetention>().RunAsync(at ?? _now);

    /// <summary>A second run straight after the first: nothing left to do, for every rule.</summary>
    private async Task AssertRerunChangesNothing(DateTimeOffset? at = null)
    {
        var again = await RunAsync(at);
        Assert.Empty(again.Failures);
        Assert.All(again.Counts, c => Assert.True(c.Value == 0, $"{c.Key} changed {c.Value} on the rerun"));
    }

    // ── Every rule runs, and says what it did ───────────────────────────

    [Fact]
    public async Task Every_rule_reports_a_count_and_the_run_is_recorded_without_personal_data()
    {
        var report = await RunAsync();

        Assert.False(report.Skipped);
        Assert.Empty(report.Failures);
        Assert.Equal(RetentionRules.All.Select(r => r.Name).Order(), report.Counts.Keys.Order());

        var run = await One<(string Status, string Counts, string? Error)>(
            """SELECT status, counts::text, error FROM retention_runs ORDER BY "startedAt" DESC LIMIT 1""");
        Assert.Equal("completed", run.Status);
        Assert.Null(run.Error);
        var counts = JsonSerializer.Deserialize<Dictionary<string, int>>(run.Counts)!;
        Assert.Equal(report.Counts.Keys.Order(), counts.Keys.Order());
    }

    [Fact]
    public async Task A_second_instance_skips_while_the_first_holds_the_lock()
    {
        await using var held = await _core.Get<IRetentionRepository>().TryLockAsync();
        Assert.NotNull(held);

        var report = await RunAsync();
        Assert.True(report.Skipped);
    }

    // ── The activity log (B6, D7) ───────────────────────────────────────

    [Fact]
    public async Task Activity_keeps_security_events_12_months_the_rest_24_and_ip_addresses_90_days()
    {
        await Activity("t:auth-13m", _now.AddMonths(-13).AddDays(-1), ActivityCategories.Auth);
        await Activity("t:auth-11m", _now.AddMonths(-11), ActivityCategories.Auth);
        await Activity("t:booking-25m", _now.AddMonths(-25), ActivityCategories.Booking);
        await Activity("t:booking-23m", _now.AddMonths(-23), ActivityCategories.Booking);
        await Activity("t:booking-100d", _now.AddDays(-100), ActivityCategories.Booking);
        await Activity("t:booking-80d", _now.AddDays(-80), ActivityCategories.Booking);

        var report = await RunAsync();

        Assert.Equal(1, report.Counts[RetentionRules.SecurityActivity.Name]);
        Assert.Equal(1, report.Counts[RetentionRules.GeneralActivity.Name]);
        Assert.Equal(new[] { "t:auth-11m", "t:booking-100d", "t:booking-23m", "t:booking-80d" }, await Left());

        // IP addresses: cleared past 90 days, on the rows that are left.
        Assert.Null(await IpOf("t:booking-100d"));
        Assert.Null(await IpOf("t:booking-23m"));
        Assert.Null(await IpOf("t:auth-11m"));
        Assert.Equal("10.0.0.1", await IpOf("t:booking-80d"));

        await AssertRerunChangesNothing();

        async Task<string[]> Left() => (await Query<string>(
            "SELECT summary FROM activity_events WHERE summary LIKE 't:%' ORDER BY summary")).ToArray();
        async Task<string?> IpOf(string summary) => await One<string?>(
            "SELECT host(ip) FROM activity_events WHERE summary = @summary", new { summary });
    }

    [Fact]
    public async Task Whole_months_of_activity_are_dropped_as_partitions_once_all_of_them_is_24_months_old()
    {
        var partitions = _core.Get<ITelemetryMaintenanceRepository>();
        var old = MonthStart(_now.AddMonths(-26));
        var recent = MonthStart(_now.AddMonths(-20));
        var oldPartition = TelemetryPartitions.ActivityMonth(old.Year, old.Month);
        var recentPartition = TelemetryPartitions.ActivityMonth(recent.Year, recent.Month);

        try
        {
            await partitions.EnsurePartitionAsync(PartitionedLog.ActivityEvents, oldPartition);
            await partitions.EnsurePartitionAsync(PartitionedLog.ActivityEvents, recentPartition);
            await Activity("in-old-month-1", old.AddDays(3), ActivityCategories.Booking);
            await Activity("in-old-month-2", old.AddDays(4), ActivityCategories.Order);
            await Activity("in-recent-month", recent.AddDays(3), ActivityCategories.Booking);

            var report = await RunAsync();

            Assert.Equal(2, report.Counts[RetentionRules.GeneralActivity.Name]);
            var left = await partitions.ListPartitionsAsync(PartitionedLog.ActivityEvents);
            Assert.DoesNotContain(oldPartition.Name, left);
            Assert.Contains(recentPartition.Name, left);
            Assert.Equal(1, await One<int>("SELECT count(*)::int FROM activity_events WHERE summary LIKE 'in-%'"));

            await AssertRerunChangesNothing();
        }
        finally
        {
            await partitions.DropPartitionAsync(PartitionedLog.ActivityEvents, oldPartition.Name);
            await partitions.DropPartitionAsync(PartitionedLog.ActivityEvents, recentPartition.Name);
        }

        static DateTimeOffset MonthStart(DateTimeOffset at) => new(at.Year, at.Month, 1, 0, 0, 0, TimeSpan.Zero);
    }

    // ── Records kept for accountability (B6, D15) ───────────────────────

    [Fact]
    public async Task Audit_rows_and_finished_erasures_go_after_6_years_answered_privacy_requests_after_3()
    {
        await Exec(
            """
            INSERT INTO admin_audit_log (id, "actorUserId", action, "targetType", summary, "createdAt") VALUES
              ('aud-old', 'u22', 'user.suspend', 'user', 'old', @old),
              ('aud-kept', 'u22', 'user.suspend', 'user', 'kept', @kept)
            """, new { old = _now.AddYears(-6).AddDays(-1), kept = _now.AddYears(-6).AddDays(1) });

        await ErasureJob("era-old", "completed", _now.AddYears(-6).AddDays(-1));
        await ErasureJob("era-kept", "completed", _now.AddYears(-5));
        await ErasureJob("era-failed-old", "failed", _now.AddYears(-7));
        await Exec("""INSERT INTO erasure_steps ("jobId", step, "position") VALUES ('era-old', 'verify', 1)""");

        await PrivacyRequest("prq-old", "completed", _now.AddYears(-3).AddDays(-1));
        await PrivacyRequest("prq-kept", "completed", _now.AddYears(-2));
        await PrivacyRequest("prq-open-old", "open", null, _now.AddYears(-4));

        var report = await RunAsync();

        Assert.Equal(1, report.Counts[RetentionRules.AuditLog.Name]);
        Assert.Equal(new[] { "aud-kept" }, await Query<string>("SELECT id FROM admin_audit_log WHERE id LIKE 'aud-%'"));

        // A failed job is what staff still have to look at: never expired.
        Assert.Equal(1, report.Counts[RetentionRules.ErasureRecords.Name]);
        Assert.Equal(new[] { "era-failed-old", "era-kept" }, await Query<string>("SELECT id FROM erasure_jobs ORDER BY id"));
        Assert.Equal(0, await One<int>("""SELECT count(*)::int FROM erasure_steps WHERE "jobId" = 'era-old'"""));

        Assert.Equal(1, report.Counts[RetentionRules.PrivacyRequests.Name]);
        Assert.Equal(new[] { "prq-kept", "prq-open-old" }, await Query<string>("SELECT id FROM privacy_requests ORDER BY id"));

        await AssertRerunChangesNothing();
    }

    // ── Tokens and notifications (G9, D10) ──────────────────────────────

    [Fact]
    public async Task Tokens_go_after_expiry_and_notifications_after_12_months_with_their_queued_email()
    {
        await Exec(
            """
            INSERT INTO refresh_tokens (id, "userId", "tokenHash", "issuedAt", "expiresAt") VALUES
              ('rt-old', 'u1', 'h1', @issued, @expiredLongAgo),
              ('rt-grace', 'u1', 'h2', @issued, @expiredRecently);
            INSERT INTO verification_tokens (id, identifier, "tokenHash", type, "expiresAt", "createdAt") VALUES
              ('vt-old', 'u1', 'h3', 'verify_email', @justExpired, @issued),
              ('vt-live', 'u1', 'h4', 'verify_email', @future, @issued);
            INSERT INTO notifications (id, "userId", kind, title, body, href, "createdAt") VALUES
              ('nt-old', 'u1', 'booking_accepted', 'Old', '', '/dashboard', @thirteenMonths),
              ('nt-kept', 'u1', 'booking_accepted', 'Kept', '', '/dashboard', @elevenMonths);
            INSERT INTO notification_outbox (id, "notificationId", channel, "nextAttemptAt", "createdAt") VALUES
              ('ob-old', 'nt-old', 'email', @thirteenMonths, @thirteenMonths);
            """,
            new
            {
                issued = _now.AddDays(-60),
                expiredLongAgo = _now.AddDays(-8),
                expiredRecently = _now.AddDays(-6),
                justExpired = _now.AddMinutes(-1),
                future = _now.AddHours(1),
                thirteenMonths = _now.AddMonths(-13),
                elevenMonths = _now.AddMonths(-11),
            });

        var report = await RunAsync();

        Assert.Equal(1, report.Counts[RetentionRules.RefreshTokens.Name]);
        Assert.Equal(new[] { "rt-grace" }, await Query<string>("SELECT id FROM refresh_tokens WHERE id LIKE 'rt-%'"));
        Assert.Equal(1, report.Counts[RetentionRules.VerificationTokens.Name]);
        Assert.Equal(new[] { "vt-live" }, await Query<string>("SELECT id FROM verification_tokens WHERE id LIKE 'vt-%'"));
        Assert.Equal(1, report.Counts[RetentionRules.Notifications.Name]);
        Assert.Equal(new[] { "nt-kept" }, await Query<string>("SELECT id FROM notifications WHERE id LIKE 'nt-%'"));
        Assert.Equal(0, await One<int>("SELECT count(*)::int FROM notification_outbox WHERE id = 'ob-old'"));

        await AssertRerunChangesNothing();
    }

    // ── Adoption answers (D6) ───────────────────────────────────────────

    [Fact]
    public async Task Adoption_answers_are_blanked_6_months_after_the_decision_and_the_outcome_stays()
    {
        await Application("app-decided-old", ApplicationStatuses.Rejected, _now.AddMonths(-7));
        await Application("app-decided-recent", ApplicationStatuses.Rejected, _now.AddMonths(-5));
        await Application("app-open-old", ApplicationStatuses.Submitted, _now.AddMonths(-7));

        var report = await RunAsync();

        Assert.Equal(1, report.Counts[RetentionRules.AdoptionAnswers.Name]);
        var old = await One<(string Experience, string Message, int Adults, string Status, string PetName)>(
            """SELECT experience, message, "householdAdults", status, "petName" FROM adoption_applications WHERE id = 'app-decided-old'""");
        Assert.Equal(("", "", 0, ApplicationStatuses.Rejected), (old.Experience, old.Message, old.Adults, old.Status));
        Assert.NotEqual("", old.PetName);
        Assert.Equal("Twenty years with dogs", await One<string>("SELECT experience FROM adoption_applications WHERE id = 'app-decided-recent'"));
        Assert.Equal("Twenty years with dogs", await One<string>("SELECT experience FROM adoption_applications WHERE id = 'app-open-old'"));

        await AssertRerunChangesNothing();
    }

    // ── Webhook payloads (B6, G16) ──────────────────────────────────────

    [Fact]
    public async Task Webhook_payloads_go_after_30_days_whatever_became_of_them()
    {
        await Exec(
            """
            INSERT INTO webhook_events (id, type, "eventAt", payload, status, "receivedAt") VALUES
              ('evt-processed-old', 'invoice.paid', @old, '{"email":"a@example.com"}', 'processed', @old),
              ('evt-failed-old', 'invoice.paid', @old, '{"email":"b@example.com"}', 'failed', @old),
              ('evt-recent', 'invoice.paid', @recent, '{}', 'processed', @recent)
            """, new { old = _now.AddDays(-31), recent = _now.AddDays(-29) });

        var report = await RunAsync();

        Assert.Equal(2, report.Counts[RetentionRules.WebhookPayloads.Name]);
        Assert.Equal(new[] { "evt-recent" }, await Query<string>("SELECT id FROM webhook_events WHERE id LIKE 'evt-%'"));

        await AssertRerunChangesNothing();
    }

    // ── Guest accounts (D9) ─────────────────────────────────────────────

    [Fact]
    public async Task Unclaimed_guests_are_erased_90_days_after_their_last_booking_through_the_erasure_job()
    {
        await Account("ug-old", AccountStatus.Guest, created: _now.AddDays(-200));
        await Booking("ug-old", "completed", ends: _now.AddDays(-100));
        await Account("ug-recent", AccountStatus.Guest, created: _now.AddDays(-200));
        await Booking("ug-recent", "completed", ends: _now.AddDays(-30));
        await Account("ug-never-booked", AccountStatus.Pending, created: _now.AddDays(-91));
        await Account("ug-new", AccountStatus.Guest, created: _now.AddDays(-10));
        await Account("ua-claimed", AccountStatus.Active, created: _now.AddDays(-200));
        await Booking("ua-claimed", "completed", ends: _now.AddDays(-100));

        var report = await RunAsync();

        Assert.Equal(2, report.Counts[RetentionRules.GuestAccounts.Name]);
        Assert.Equal(new[] { "ug-never-booked", "ug-old" },
            await Query<string>("SELECT \"userId\" FROM erasure_jobs WHERE source = 'retention' ORDER BY \"userId\""));

        // The worker runs them like any other erasure.
        await _core.Get<IErasureRunner>().RunDueAsync(Ids.Now());
        Assert.Equal(new[] { "deleted", "deleted" },
            await Query<string>("SELECT status FROM users WHERE id IN ('ug-old', 'ug-never-booked')"));
        Assert.Equal("guest", await One<string>("SELECT status FROM users WHERE id = 'ug-recent'"));
        Assert.Equal("active", await One<string>("SELECT status FROM users WHERE id = 'ua-claimed'"));

        // A guest never had an account in their eyes: no "your account has been deleted".
        Assert.DoesNotContain(_core.Mailer.Sent, m => m.To.StartsWith("ug-", StringComparison.Ordinal));

        await AssertRerunChangesNothing();
    }

    // ── Inactive accounts (D8) ──────────────────────────────────────────

    [Fact]
    public async Task An_account_unused_for_3_years_is_warned_then_erased_30_days_later()
    {
        await Account("ui-gone", AccountStatus.Active, created: _now.AddYears(-5), lastLogin: _now.AddYears(-3).AddDays(-1));
        await Account("ui-back", AccountStatus.Active, created: _now.AddYears(-5), lastLogin: _now.AddYears(-3).AddDays(-1));
        await Account("ui-recent", AccountStatus.Active, created: _now.AddYears(-5), lastLogin: _now.AddYears(-3).AddDays(1));

        var report = await RunAsync();

        Assert.Equal(2, report.Counts[RetentionRules.InactiveWarned.Name]);
        Assert.Equal(0, report.Counts[RetentionRules.InactiveAccounts.Name]);
        var warning = Assert.Single(_core.Mailer.Sent, m => m.To == "ui-gone@example.com");
        Assert.Equal("Your Leash account will be deleted", warning.Subject);
        Assert.Contains("sign in", warning.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(_core.Mailer.Sent, m => m.To == "ui-back@example.com");
        Assert.DoesNotContain(_core.Mailer.Sent, m => m.To == "ui-recent@example.com");

        // No second warning on the next run.
        await AssertRerunChangesNothing();

        // One of them signs in before the 30 days are up.
        await Exec("""UPDATE users SET "lastLoginAt" = @at WHERE id = 'ui-back'""", new { at = _now.AddDays(5) });

        var later = _now.AddDays(31);
        report = await RunAsync(later);
        Assert.Equal(1, report.Counts[RetentionRules.InactiveAccounts.Name]);
        Assert.Equal(new[] { "ui-gone" }, await Query<string>("SELECT \"userId\" FROM erasure_jobs WHERE source = 'retention'"));

        await _core.Get<IErasureRunner>().RunDueAsync(Ids.Now());
        Assert.Equal("deleted", await One<string>("SELECT status FROM users WHERE id = 'ui-gone'"));
        Assert.Equal("active", await One<string>("SELECT status FROM users WHERE id = 'ui-back'"));

        // Told it was the 3 years, not "as you asked".
        var confirmation = Assert.Single(_core.Mailer.Sent, m => m.To == "ui-gone@example.com" && m.Subject.Contains("has been deleted"));
        Assert.Contains("3 years", confirmation.Text);

        await AssertRerunChangesNothing(later);
    }

    [Fact]
    public async Task Staff_and_accounts_with_something_under_way_are_neither_warned_nor_erased()
    {
        await Account("ui-staff", AccountStatus.Active, created: _now.AddYears(-5), lastLogin: _now.AddYears(-4), staffRoles: ["support"]);
        await Account("ui-booked", AccountStatus.Active, created: _now.AddYears(-5), lastLogin: _now.AddYears(-4));
        await Booking("ui-booked", "accepted", ends: _now.AddDays(10));

        // An app that keeps refreshing its token is in use, whatever the last password sign-in says.
        await Account("ui-app", AccountStatus.Active, created: _now.AddYears(-5), lastLogin: _now.AddYears(-4));
        await Exec(
            """INSERT INTO refresh_tokens (id, "userId", "tokenHash", "issuedAt", "expiresAt") VALUES ('rt-app', 'ui-app', 'h', @at, @expires)""",
            new { at = _now.AddDays(-3), expires = _now.AddDays(27) });

        var report = await RunAsync();

        Assert.Equal(0, report.Counts[RetentionRules.InactiveWarned.Name]);
        Assert.Empty(_core.Mailer.Sent);
        Assert.Equal(0, await One<int>("""SELECT count(*)::int FROM users WHERE "inactivityWarnedAt" IS NOT NULL"""));
    }

    // ── The deleted-accounts register ───────────────────────────────────

    [Fact]
    public async Task Erasure_writes_the_register_first_with_the_provider_reference_only_until_the_provider_forgets()
    {
        await EverythingAccount.SeedAsync(db.ConnectionString);
        await Exec("""UPDATE orders SET status = 'delivered' WHERE "userId" = @id""", new { id = EverythingAccount.Id });

        Assert.Equal(ErasurePlan.DeletionRegister, ErasurePlan.Steps[0].Name);

        // The provider is down: Leash's part is done, the reference is still needed.
        // (Every source writes the register; Restore is the one that ignores what the seed leaves under way.)
        _stripe.Fail = true;
        var result = await _core.Get<IErasureService>().EraseBySystemAsync(EverythingAccount.Id, ErasureSources.Restore);
        var job = await _core.Get<IErasureRunner>().RunNowAsync(result.JobId!);
        Assert.Equal(ErasureJobStatuses.PendingExternal, job!.Status);

        var entry = await RegisterRow(EverythingAccount.Id);
        Assert.Equal((result.JobId, $"cus_{EverythingAccount.Id}", true), (entry.JobId, entry.ProviderRef, entry.FinanceHold));

        _stripe.Fail = false;
        await Exec("""UPDATE erasure_jobs SET "nextAttemptAt" = now() - interval '1 minute' WHERE id = @id""", new { id = result.JobId });
        job = await _core.Get<IErasureRunner>().RunNowAsync(result.JobId!);
        Assert.Equal(ErasureJobStatuses.Completed, job!.Status);
        Assert.Null((await RegisterRow(EverythingAccount.Id)).ProviderRef);
    }

    [Fact]
    public async Task Register_entries_expire_after_the_backup_window_and_30_days_except_an_id_finance_records_need()
    {
        await RegisterExec(
            """
            INSERT INTO erased_accounts ("userId", "erasedAt", "jobId", "providerRef", "financeHold") VALUES
              ('gone', @old, 'era-1', NULL, false),
              ('held', @old, 'era-2', NULL, true),
              ('pending', @old, 'era-3', 'cus_x', false),
              ('recent', @recent, 'era-4', NULL, false)
            """, new { old = _now.AddDays(-66), recent = _now.AddDays(-64) });

        var report = await RunAsync();

        Assert.Equal(2, report.Counts[RetentionRules.DeletionRegister.Name]);
        var rows = (await RegisterQuery<(string UserId, string? JobId)>(
            """SELECT "userId", "jobId" FROM erased_accounts ORDER BY "userId" """)).ToList();
        Assert.Equal(new (string, string?)[] { ("held", null), ("pending", "era-3"), ("recent", "era-4") }, rows);

        await AssertRerunChangesNothing();
    }

    // ── The restore gate ────────────────────────────────────────────────

    [Fact]
    public async Task The_gate_finds_an_erased_account_a_restore_brought_back_and_erases_it_again()
    {
        await Account("ur", AccountStatus.Active, created: _now.AddYears(-1));
        var erased = await _core.Get<IErasureService>().EraseBySystemAsync("ur", ErasureSources.Retention);
        await _core.Get<IErasureRunner>().RunNowAsync(erased.JobId!);

        var gate = _core.Get<IRestoreGate>();
        Assert.True((await gate.CheckAsync()).Reconciled);
        var mailed = _core.Mailer.Sent.Count(m => m.To == "ur@example.com");

        // What restoring a backup from before the erasure looks like.
        await Exec("DELETE FROM erasure_jobs WHERE \"userId\" = 'ur'");
        await Exec("UPDATE users SET status = 'active', email = 'ur@example.com', name = 'Ursula Restored' WHERE id = 'ur'");

        Assert.Equal(new[] { "ur" }, (await gate.CheckAsync()).Returned);

        var reconciled = await gate.ReconcileAsync();
        Assert.Equal((1, 1), (reconciled.Found, reconciled.Replayed));
        Assert.Empty(reconciled.StillReturned);
        Assert.Equal(("deleted", false), await One<(string, bool)>(
            "SELECT status, email = 'ur@example.com' FROM users WHERE id = 'ur'"));
        Assert.Equal("restore", await One<string>("SELECT source FROM erasure_jobs WHERE \"userId\" = 'ur'"));

        // Replayed, not re-announced: the person was told the first time.
        Assert.Equal(mailed, _core.Mailer.Sent.Count(m => m.To == "ur@example.com"));
    }

    // ── Configuration ───────────────────────────────────────────────────

    [Fact]
    public void Outside_development_the_api_needs_a_register_of_its_own_or_an_explicit_none()
    {
        IConfiguration Config(params (string Key, string? Value)[] values) => new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

        const string main = "Host=db;Port=5432;Database=petapp;Username=leash";
        Assert.Throws<InvalidOperationException>(() => RegisterSetup.Choose(Config(("ConnectionStrings:Default", main)), "Production"));
        Assert.Equal(RegisterSetup.None, RegisterSetup.Choose(Config(("ConnectionStrings:Default", main)), "Development"));
        Assert.Equal(RegisterSetup.None, RegisterSetup.Choose(Config(("Privacy:Register:Provider", "none")), "Production"));
        Assert.Equal(RegisterSetup.Postgres, RegisterSetup.Choose(Config(
            ("ConnectionStrings:Default", main),
            ("ConnectionStrings:Register", "Host=db;Port=5432;Database=petapp_register;Username=leash")), "Production"));

        // The same database twice would roll back together.
        var same = Assert.Throws<InvalidOperationException>(() => RegisterSetup.Choose(Config(
            ("ConnectionStrings:Default", main), ("ConnectionStrings:Register", main)), "Production"));
        Assert.Contains("main database", same.Message);
    }

    // ── Minimization (D17) ──────────────────────────────────────────────

    [Fact]
    public async Task Coordinates_are_kept_to_about_a_kilometre()
    {
        await _core.Get<IUserService>().UpdateAsync("u1",
            new UpdateUserRequest(null, null, null, null, new AddressDto("Austin", "TX", 30.267153, -97.743061)));

        Assert.Equal((30.27, -97.74), await One<(double, double)>("SELECT lat, lng FROM users WHERE id = 'u1'"));
    }

    // ── Helpers ─────────────────────────────────────────────────────────

    private async Task Activity(string summary, DateTimeOffset at, string category)
        => await Exec(
            """
            INSERT INTO activity_events ("occurredAt", "actorUserId", "actorRole", action, category, summary, ip)
            VALUES (@at, 'u1', 'owner', 'test.action', @category, @summary, '10.0.0.1'::inet)
            """, new { at, category, summary });

    private Task ErasureJob(string id, string status, DateTimeOffset finished)
        => Exec(
            """
            INSERT INTO erasure_jobs (id, "userId", source, "requestedBy", "requestedAt", "dueAt", status, "priorStatus", "nextAttemptAt", "completedAt")
            VALUES (@id, 'u2', 'admin', 'u22', @finished, @finished, @status, 'active', @finished,
                    CASE WHEN @status = 'completed' THEN @finished END)
            """, new { id, status, finished });

    private Task PrivacyRequest(string id, string status, DateTimeOffset? responded, DateTimeOffset? received = null)
        => Exec(
            """
            INSERT INTO privacy_requests (id, "userId", type, channel, "receivedAt", "dueAt", status, "respondedAt", "createdBy", "createdAt")
            VALUES (@id, 'u2', 'access', 'self_service', @received, @received, @status, @responded, 'u2', @received)
            """, new { id, status, responded, received = received ?? responded!.Value.AddDays(-10) });

    private Task Application(string id, string status, DateTimeOffset updated)
        => Exec(
            """
            INSERT INTO adoption_applications
            SELECT (jsonb_populate_record(NULL::adoption_applications, to_jsonb(a) || jsonb_build_object(
              'id', @id, 'status', @status, 'updatedAt', @updated, 'experience', 'Twenty years with dogs',
              'message', 'We love her', 'householdAdults', 2))).*
            FROM adoption_applications a LIMIT 1
            """, new { id, status, updated });

    private Task Account(
        string id, string status, DateTimeOffset created, DateTimeOffset? lastLogin = null, string[]? staffRoles = null)
        => Exec(
            """
            INSERT INTO users
            SELECT (jsonb_populate_record(NULL::users, to_jsonb(u) || jsonb_build_object(
              'id', @id, 'email', @id || '@example.com', 'name', 'Test ' || @id, 'status', @status,
              'createdAt', @created, 'lastLoginAt', @lastLogin, 'staffRoles', @staffRoles::text[], 'isOps', false,
              'stripeCustomerId', NULL, 'googleId', NULL))).*
            FROM users u WHERE id = 'u1'
            """, new { id, status, created, lastLogin, staffRoles = staffRoles ?? [] });

    private Task Booking(string ownerId, string status, DateTimeOffset ends)
        => Exec(
            """
            INSERT INTO bookings
            SELECT (jsonb_populate_record(NULL::bookings, to_jsonb(b) || jsonb_build_object(
              'id', 'bk-' || @ownerId, 'ownerId', @ownerId, 'status', @status,
              'startDateTime', @starts, 'endDateTime', @ends))).*
            FROM bookings b WHERE id = 'b1'
            """, new { ownerId, status, starts = ends.AddDays(-2), ends });

    private async Task<(string? JobId, string? ProviderRef, bool FinanceHold)> RegisterRow(string userId)
        => (await RegisterQuery<(string?, string?, bool)>(
            """SELECT "jobId", "providerRef", "financeHold" FROM erased_accounts WHERE "userId" = @userId""", new { userId })).Single();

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

    private async Task<IEnumerable<T>> Query<T>(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return (await conn.QueryAsync<T>(sql, args)).ToList();
    }

    private async Task RegisterExec(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.RegisterConnectionString);
        await conn.ExecuteAsync(sql, args);
    }

    private async Task<IEnumerable<T>> RegisterQuery<T>(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.RegisterConnectionString);
        return (await conn.QueryAsync<T>(sql, args)).ToList();
    }
}

/// <summary>GET /admin/retention over HTTP: the privacy role sees it, an owner does not.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class RetentionEndpointTests(DatabaseFixture db) : IAsyncLifetime
{
    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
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

    [Fact]
    public async Task Staff_with_the_privacy_role_see_the_rules_the_runs_and_the_register()
    {
        var staff = await SignedInAsync("priya.raman@example.com");
        var response = await staff.GetAsync("/api/v1/admin/retention");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(RetentionRules.All.Count, body.GetProperty("rules").GetArrayLength());
        Assert.True(body.GetProperty("register").GetProperty("enabled").GetBoolean());
        Assert.Equal(0, body.GetProperty("accountsBack").GetInt32());

        var owner = await SignedInAsync("maya.chen@example.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/v1/admin/retention")).StatusCode);
    }
}
