using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Models.Enums;
using Leash.Core.Payments;
using Leash.Core.Persistence;
using Leash.Core.Repositories;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// The activity log's write side (STATUS §3-MON, Phase 3), at the service
/// level: a row commits with its action or not at all, what it is stamped
/// with, how names are filled in on the way out, what account deletion clears,
/// and the staff refund's record landing in the refund's own transaction.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class ActivityLogTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string Admin = "u22";   // Priya, admin
    private const string Finance = "u23"; // Tom, support + finance

    private readonly MutableContext _context = new();
    private CoreHost _core = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _core = NewHost();
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

    private CoreHost NewHost(Action<IServiceCollection>? more = null) => new(db.ConnectionString, services =>
    {
        services.AddSingleton<IRequestContext>(_context);
        more?.Invoke(services);
    });

    private async Task<T> One<T>(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return await conn.QuerySingleAsync<T>(sql, args);
    }

    private async Task<Row[]> RowsAsync(string? action = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        return [.. await conn.QueryAsync<Row>(
            """
            SELECT action AS "Action", category AS "Category", "actorUserId" AS "ActorUserId", "actorRole" AS "ActorRole",
                   "subjectUserId" AS "SubjectUserId", summary AS "Summary", metadata::text AS "Metadata",
                   host(ip) AS "Ip", source AS "Source", "requestId" AS "RequestId", "occurredAt" AS "OccurredAt"
            FROM activity_events WHERE @action::text IS NULL OR action = @action ORDER BY id
            """, new { action })];
    }

    private sealed record Row(
        string Action, string Category, string? ActorUserId, string ActorRole, string? SubjectUserId,
        string Summary, string? Metadata, string? Ip, string Source, string RequestId, DateTime OccurredAt);

    private async Task RecordAsync(ActivityEntry entry)
    {
        await using var scope = await _core.Get<IUnitOfWork>().BeginAsync();
        await _core.Get<IActivityLog>().RecordAsync(entry, scope);
        await scope.CommitAsync();
    }

    private static ActivityEntry Declined(string actor = "u17", string? subject = "u1") => new(
        ActivityActions.AppointmentDeclined, ActivityActor.Vet(actor), "appointment", "a1",
        "{actor} declined {subject}'s visit", subject, new { from = "requested", to = "declined" });

    // ── Writing ──────────────────────────────────────────────────────────

    [Fact]
    public async Task A_row_commits_with_its_action_and_carries_the_callers_context()
    {
        _context.Set("203.0.113.7", ClientSources.Web, "req-42");

        await RecordAsync(Declined());

        var row = Assert.Single(await RowsAsync());
        Assert.Equal(("appointment.declined", "appointment", "u17", "vet", "u1"),
            (row.Action, row.Category, row.ActorUserId, row.ActorRole, row.SubjectUserId));
        Assert.Equal(("203.0.113.7", "web", "req-42"), (row.Ip, row.Source, row.RequestId));
        Assert.Equal("{actor} declined {subject}'s visit", row.Summary);
        Assert.Contains("\"from\": \"requested\"", row.Metadata);
        Assert.True(DateTime.UtcNow - row.OccurredAt.ToUniversalTime() < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task An_action_that_rolls_back_takes_its_row_with_it()
    {
        await using (var scope = await _core.Get<IUnitOfWork>().BeginAsync())
            await _core.Get<IActivityLog>().RecordAsync(Declined(), scope);   // disposed without commit

        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task A_row_cannot_be_written_outside_a_transaction()
        => await Assert.ThrowsAsync<ArgumentNullException>(
            () => _core.Get<IActivityLog>().RecordAsync(Declined(), null!));

    [Fact]
    public async Task Outside_a_request_the_source_is_system_with_no_address()
    {
        // The default context (jobs, service tests).
        await using var plain = new CoreHost(db.ConnectionString);
        await using (var scope = await plain.Get<IUnitOfWork>().BeginAsync())
        {
            await plain.Get<IActivityLog>().RecordAsync(Declined(), scope);
            await scope.CommitAsync();
        }

        var row = Assert.Single(await RowsAsync());
        Assert.Equal(((string?)null, "system", ""), (row.Ip, row.Source, row.RequestId));
    }

    [Fact]
    public async Task A_system_action_never_carries_the_address_of_the_request_it_ran_in()
    {
        _context.Set("203.0.113.7", ClientSources.Web, "req-7");

        await RecordAsync(new ActivityEntry(ActivityActions.OrderCancelled, ActivityActor.System,
            "order", "o9", "{actor} cancelled {subject}'s unpaid order", "u2"));

        var row = Assert.Single(await RowsAsync());
        Assert.Equal(((string?)null, "system", (string?)null), (row.ActorUserId, row.ActorRole, row.Ip));
        Assert.Equal(("web", "req-7"), (row.Source, row.RequestId));   // still says which call it rode in on
    }

    [Fact]
    public async Task An_address_that_does_not_parse_is_dropped_rather_than_failing_the_action()
    {
        _context.Set("not-an-address", ClientSources.Web, "req-8");

        await RecordAsync(Declined());

        Assert.Null(Assert.Single(await RowsAsync()).Ip);
    }

    [Theory]
    [InlineData("u1", "owner")]
    [InlineData("u7", "caretaker")]
    [InlineData("u17", "vet")]
    [InlineData("u24", "shelter")]
    [InlineData(Admin, "staff")]
    public async Task An_account_level_action_takes_the_accounts_own_role(string userId, string role)
    {
        await RecordAsync(new ActivityEntry(ActivityActions.UserUpdated, ActivityActor.Account(userId),
            "user", userId, "{actor} updated their details"));

        Assert.Equal(role, Assert.Single(await RowsAsync()).ActorRole);
    }

    [Fact]
    public async Task A_subject_who_is_the_actor_is_not_recorded_as_the_subject()
    {
        await RecordAsync(Declined(actor: "u17", subject: "u17"));

        Assert.Null(Assert.Single(await RowsAsync()).SubjectUserId);
    }

    [Fact]
    public async Task Literals_cannot_become_placeholders()
        => Assert.Equal("Biscuit actor", ActivityText.Literal("Biscuit {actor}"));

    // ── Names, and account deletion ──────────────────────────────────────

    [Fact]
    public async Task Names_are_filled_in_when_read_so_deleting_an_account_takes_its_name_out()
    {
        _context.Set("203.0.113.7", ClientSources.Web, "req-1");
        await RecordAsync(Declined(actor: "u17", subject: "u1"));                       // u1 as subject
        _context.Set("198.51.100.9", ClientSources.Web, "req-2");
        await RecordAsync(new ActivityEntry(ActivityActions.PetUpdated, ActivityActor.Owner("u1"),
            "pet", "p1", "{actor} updated Biscuit", Metadata: new { fields = new[] { "weightLbs" } }));   // u1 as actor
        _context.Set("192.0.2.50", ClientSources.Web, "req-3");
        await RecordAsync(Declined(actor: "u17", subject: "u2"));                       // not u1 at all

        var monitoring = _core.Get<IMonitoringService>();
        var (before, _) = await monitoring.ListActivityAsync(Admin, new ActivityQuery { UserId = "u1" }, Ids.Now());
        Assert.Contains(before!.Items, i => i.Summary == "Dr. Naomi Ruiz declined Maya Chen's visit");
        Assert.Contains(before.Items, i => i.Summary == "Maya Chen updated Biscuit");

        var (_, refusal) = await _core.Get<IAdminUserService>().DeleteAsync(new StaffActor(Admin, "10.1.1.1"), "u1", "Testing: has live work");
        Assert.Null(refusal);

        var (after, _) = await monitoring.ListActivityAsync(Admin, new ActivityQuery { UserId = "u1" }, Ids.Now());
        var declined = Assert.Single(after!.Items, i => i.Action == "appointment.declined");
        Assert.Equal("Dr. Naomi Ruiz declined Deleted account's visit", declined.Summary);
        // The pet's name was typed by the person, so it goes too (GDPR_PLAN.md Phase 3).
        Assert.Single(after.Items, i => i.Summary == "Deleted account updated a pet");

        // Every row u1 is in — as subject or as actor — has lost its address;
        // the rows and everything else on them are kept.
        var rows = await RowsAsync();
        Assert.Equal(5, rows.Length);   // the three above, the deletion's audit mirror and user.erased: nothing removed
        Assert.All(rows.Where(r => r.ActorUserId == "u1" || r.SubjectUserId == "u1"), r => Assert.Null(r.Ip));
        Assert.Contains(rows, r => r.Metadata?.Contains("weightLbs") == true);
        Assert.Equal("192.0.2.50", Assert.Single(rows, r => r.SubjectUserId == "u2").Ip);
    }

    // ── The admin mirror ─────────────────────────────────────────────────

    [Fact]
    public async Task An_audited_action_is_mirrored_without_staff_free_text_or_emails()
    {
        var (_, refusal) = await _core.Get<IAdminUserService>().ApplyAsync(
            new StaffActor(Finance, "10.0.0.5"), "u2", new AdminUserActionRequest("suspend", Reason: "Chargeback fraud, see ticket 9"));
        Assert.Null(refusal);

        var row = Assert.Single(await RowsAsync("admin.user.suspend"));
        Assert.Equal(("admin", "u23", "staff", "u2"), (row.Category, row.ActorUserId, row.ActorRole, row.SubjectUserId));
        Assert.Equal("{actor} suspended {subject}", row.Summary);
        Assert.DoesNotContain("Chargeback", row.Metadata ?? "");
        Assert.DoesNotContain("@", row.Summary);

        // The audit log keeps the reason, as before.
        Assert.Contains("Chargeback", await One<string>(
            "SELECT metadata::text FROM admin_audit_log WHERE action = 'user.suspend'"));
    }

    [Fact]
    public async Task An_audit_action_with_no_activity_entry_writes_nothing()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _core.Get<IAuditLog>().RecordAsync(
            new StaffActor(Admin), "made.up", "user", "u1", "Did something"));

        Assert.Equal(0, await One<int>("SELECT count(*)::int FROM admin_audit_log WHERE action = 'made.up'"));
        Assert.Empty(await RowsAsync());
    }

    // ── A staff refund and its record ────────────────────────────────────

    [Fact]
    public async Task A_staff_refund_is_audited_in_the_same_transaction_as_the_refund_row()
    {
        var (result, refusal) = await _core.Get<IAdminFinanceService>().RefundAsync(
            new StaffActor(Finance, "10.0.0.5"), "pay_seed_o1", new AdminRefundRequest(AmountCents: 1000, Note: "Torn bag"));
        Assert.Null(refusal);

        var audited = await One<string>("SELECT metadata::text FROM admin_audit_log WHERE action = 'payment.refund'");
        Assert.Contains(result!.RefundId, audited);

        var row = Assert.Single(await RowsAsync("admin.payment.refund"));
        Assert.Equal(("u23", "u1"), (row.ActorUserId, row.SubjectUserId));
        Assert.Equal("{actor} refunded $10.00 to {subject}", row.Summary);
        Assert.Contains(result.RefundId, row.Metadata);
        Assert.DoesNotContain("Torn bag", row.Metadata);
    }

    [Fact]
    public async Task If_the_activity_write_fails_no_refund_is_recorded_and_the_provider_is_never_called()
    {
        var stripe = new FakeStripe();
        await using var host = NewHost(services =>
        {
            services.AddSingleton<IPaymentProvider>(stripe);
            services.AddSingleton<IActivityRepository>(sp => new FailingActivity(
                new ActivityRepository(sp.GetRequiredService<NpgsqlDataSource>()), "admin.payment.refund"));
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Get<IAdminFinanceService>().RefundAsync(
            new StaffActor(Finance), "pay_seed_o1", new AdminRefundRequest(AmountCents: 1000)));

        await AssertNothingRefundedAsync();
        Assert.DoesNotContain(stripe.Calls, c => c.StartsWith("refund:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task If_the_audit_write_fails_no_refund_is_recorded_and_the_provider_is_never_called()
    {
        var stripe = new FakeStripe();
        await using var host = NewHost(services =>
        {
            services.AddSingleton<IPaymentProvider>(stripe);
            services.AddSingleton<IAuditRepository>(sp => new FailingAudit(
                new AuditRepository(sp.GetRequiredService<NpgsqlDataSource>())));
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Get<IAdminFinanceService>().RefundAsync(
            new StaffActor(Finance), "pay_seed_o1", new AdminRefundRequest(AmountCents: 1000)));

        await AssertNothingRefundedAsync();
        Assert.Empty(stripe.Calls);

        // Nothing happened, so the admin can simply try again.
        var (_, refusal) = await _core.Get<IAdminFinanceService>().RefundAsync(
            new StaffActor(Finance), "pay_seed_o1", new AdminRefundRequest(AmountCents: 1000));
        Assert.Null(refusal);
        Assert.Equal(1, await One<int>("SELECT count(*)::int FROM admin_audit_log WHERE action = 'payment.refund'"));
    }

    [Fact]
    public async Task A_refund_the_provider_refuses_is_still_on_record_as_requested()
    {
        var stripe = new FakeStripe { RefundFailure = new PaymentProviderException("card_closed", definitive: true) };
        await using var host = NewHost(services => services.AddSingleton<IPaymentProvider>(stripe));

        var (_, refusal) = await host.Get<IAdminFinanceService>().RefundAsync(
            new StaffActor(Finance), "pay_seed_o1", new AdminRefundRequest(AmountCents: 1000));

        Assert.Equal(AdminFailure.ProviderFailed, refusal!.Kind);
        Assert.Equal("failed", await One<string>("""SELECT status FROM refunds WHERE "paymentId" = 'pay_seed_o1'"""));
        Assert.Equal(1, await One<int>("SELECT count(*)::int FROM admin_audit_log WHERE action = 'payment.refund'"));
        Assert.Single(await RowsAsync("admin.payment.refund"));
    }

    private async Task AssertNothingRefundedAsync()
    {
        Assert.Equal(0, await One<int>("""SELECT count(*)::int FROM refunds WHERE "paymentId" = 'pay_seed_o1'"""));
        Assert.Equal(("paid", 0), await One<(string, int)>(
            """SELECT status, "amountRefundedCents" FROM payments WHERE id = 'pay_seed_o1'"""));
        Assert.Equal(0, await One<int>("SELECT count(*)::int FROM admin_audit_log WHERE action = 'payment.refund'"));
        Assert.Empty(await RowsAsync("admin.payment.refund"));
    }

    // ── Test doubles ─────────────────────────────────────────────────────

    private sealed class MutableContext : IRequestContext
    {
        public string? Ip { get; private set; }
        public string Source { get; private set; } = ClientSources.Web;
        public string AppVersion => "";
        public string RequestId { get; private set; } = "";
        public string UserAgent => "";

        public void Set(string? ip, string source, string requestId) => (Ip, Source, RequestId) = (ip, source, requestId);
    }

    private sealed class FailingActivity(IActivityRepository inner, string failOn) : IActivityRepository
    {
        public Task InsertAsync(ActivityRow row, ITransactionScope scope, CancellationToken ct = default)
            => row.Action == failOn ? throw new InvalidOperationException("activity write failed") : inner.InsertAsync(row, scope, ct);

        public Task<int> ClearIpForUserAsync(string userId, ITransactionScope scope, CancellationToken ct = default)
            => inner.ClearIpForUserAsync(userId, scope, ct);

        public Task<(IReadOnlyList<ActivityEventEntity> Rows, string? NextCursor, int Total)> ListAsync(
            ActivityQuery query, DateTimeOffset from, DateTimeOffset to, int limit, int countCap, CancellationToken ct = default)
            => inner.ListAsync(query, from, to, limit, countCap, ct);
    }

    private sealed class FailingAudit(IAuditRepository inner) : IAuditRepository
    {
        public Task InsertAsync(string actorUserId, string action, string targetType, string targetId, string summary,
            string? metadataJson, string ip, DateTimeOffset at, ITransactionScope? scope = null, CancellationToken ct = default)
            => throw new InvalidOperationException("audit write failed");

        public Task<(IReadOnlyList<AuditEntryEntity> Rows, string? NextCursor, int Total)> ListAsync(
            AdminAuditQuery query, int limit, CancellationToken ct = default)
            => inner.ListAsync(query, limit, ct);
    }
}
