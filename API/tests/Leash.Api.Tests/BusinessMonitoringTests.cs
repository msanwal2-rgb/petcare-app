using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Dtos;
using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// The Overview's business section (STATUS §3-MON, Phase 4), at the service
/// level, against a fixture whose every figure is worked out below by hand.
/// The rules (MONITORING_PROMPT.md Part C, and the owner's payment rule):
/// booked = created in the window, declined and cancelled left out unless
/// asked for; earned = completed work at its recorded price (vets are paid
/// offline, completed counts as paid); spent = payments through Leash net of
/// refunds, plus completed care settled offline.
///
/// The fixture lives in March 2031, a window no seeded row reaches.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class BusinessMonitoringTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string Admin = "u22";
    private static readonly DateTimeOffset From = new(2031, 3, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2031, 4, 1, 0, 0, 0, TimeSpan.Zero);

    private CoreHost _core = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _core = new CoreHost(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

    private async Task Exec(string sql, object? args = null)
    {
        await using var conn = new NpgsqlConnection(db.ConnectionString);
        await conn.ExecuteAsync(sql, args);
    }

    private Task Booking(string id, string owner, string caretaker, string status, int cents, string created)
        => Exec("""
            INSERT INTO bookings (id, "ownerId", "caretakerId", "petIds", "serviceType", "startDateTime", "endDateTime",
                                  notes, status, "createdAt", "priceTotalCents")
            VALUES (@id, @owner, @caretaker, ARRAY['p1'], 'walking', @at::timestamptz + interval '3 days',
                    @at::timestamptz + interval '3 days 1 hour', '', @status, @at::timestamptz, @cents)
            """, new { id, owner, caretaker, status, cents, at = created });

    private Task Visit(string id, string owner, string vet, string status, int cents, string created)
        => Exec("""
            INSERT INTO vet_appointments (id, "ownerId", "vetId", "petId", mode, reason, symptoms, "startDateTime",
                                          "endDateTime", status, notes, "createdAt", "baseFeeCents", "feeCents")
            VALUES (@id, @owner, @vet, 'p1', 'in_clinic', 'Check-up', ARRAY[]::text[], @at::timestamptz + interval '3 days',
                    @at::timestamptz + interval '3 days 30 minutes', @status, '', @at::timestamptz, @cents, @cents)
            """, new { id, owner, vet, status, cents, at = created });

    private Task Payment(string id, string user, string status, int cents, int refunded, string created)
        => Exec("""
            INSERT INTO payments (id, "userId", kind, provider, "providerRef", status, "amountCents", "amountRefundedCents",
                                  "createdAt", "updatedAt")
            VALUES (@id, @user, 'order', 'demo', @id, @status, @cents, @refunded, @at::timestamptz, @at::timestamptz)
            """, new { id, user, status, cents, refunded, at = created });

    /// <summary>
    /// In the window unless dated otherwise. u1 Maya, u2 Daniel, u3 Priya Nair;
    /// c1 is Liam Novak (u7), c2 Ava Bennett (u8); v1 Dr. Naomi Ruiz (u17),
    /// v2 Dr. Samuel Okafor (u18).
    /// </summary>
    private async Task SeedAsync()
    {
        await Booking("tb1", "u1", "c1", "completed", 10_000, "2031-03-05T10:00:00Z");
        await Booking("tb2", "u1", "c1", "accepted", 5_000, "2031-03-06T10:00:00Z");
        await Booking("tb3", "u2", "c2", "completed", 20_000, "2031-03-07T10:00:00Z");
        await Booking("tb4", "u2", "c1", "declined", 9_999, "2031-03-08T10:00:00Z");
        await Booking("tb5", "u3", "c2", "cancelled", 7_777, "2031-03-09T10:00:00Z");
        await Booking("tb6", "u1", "c1", "completed", 3_000, "2031-02-15T10:00:00Z");    // the previous span
        await Booking("tb7", "u2", "c1", "completed", 50_000, "2031-04-05T10:00:00Z");   // after the window

        await Visit("ta1", "u1", "v1", "completed", 8_000, "2031-03-10T10:00:00Z");
        await Visit("ta2", "u3", "v1", "confirmed", 6_000, "2031-03-11T10:00:00Z");
        await Visit("ta3", "u3", "v2", "completed", 12_000, "2031-03-12T10:00:00Z");
        await Visit("ta4", "u2", "v2", "declined", 4_000, "2031-03-13T10:00:00Z");

        await Payment("tp1", "u1", "paid", 2_500, 0, "2031-03-14T10:00:00Z");
        await Payment("tp2", "u2", "partially_refunded", 10_000, 3_000, "2031-03-15T10:00:00Z");
        await Payment("tp3", "u3", "failed", 9_000, 0, "2031-03-16T10:00:00Z");
        await Payment("tp4", "u1", "refunded", 4_000, 4_000, "2031-03-17T10:00:00Z");
        await Payment("tp5", "u3", "paid", 1_000, 0, "2031-02-20T10:00:00Z");            // the previous span
    }

    private async Task<BusinessOverviewDto> ReadAsync(bool includeCancelled = false, string caller = Admin)
    {
        var (overview, refusal) = await _core.Get<IMonitoringService>().BusinessAsync(
            caller, new BusinessQuery { From = From, To = To, IncludeCancelled = includeCancelled }, Ids.Now());
        Assert.Null(refusal);
        return overview!;
    }

    private static (string, long)[] Bars(IEnumerable<LeaderDto> board) => [.. board.Select(b => (b.UserId, b.Value))];

    [Fact]
    public async Task Booked_counts_bookings_and_visits_made_in_the_window_without_the_declined_or_cancelled()
    {
        await SeedAsync();
        var o = await ReadAsync();

        // u1: tb1, tb2, ta1. u3: ta2, ta3. u2: tb3 (tb4, ta4 declined; tb7 after the window).
        Assert.Equal([("u1", 3L), ("u3", 2L), ("u2", 1L)], Bars(o.OwnersBooking));
        Assert.Equal([("u17", 2L), ("u18", 1L)], Bars(o.VetsBooked));
        Assert.Equal([("u7", 2L), ("u8", 1L)], Bars(o.CaretakersBooked));

        Assert.Equal("Maya Chen", o.OwnersBooking[0].Name);
        Assert.Equal("v1", o.VetsBooked[0].ProfileId);
        Assert.Equal("c1", o.CaretakersBooked[0].ProfileId);
        Assert.Null(o.OwnersBooking[0].ProfileId);
    }

    [Fact]
    public async Task Restricted_people_and_upheld_objections_leave_the_leaderboards_but_not_the_totals()
    {
        await SeedAsync();
        var before = await ReadAsync();

        // Maya restricted (Art. 18); Dr. Ruiz objected to the leaderboards (P14);
        // Priya objected only to the activity log (P13), which is not this.
        await Exec("""UPDATE users SET "restrictedAt" = now() WHERE id = 'u1'""");
        await Exec("""UPDATE users SET "objectedTo" = '{P14}' WHERE id = 'u17'""");
        await Exec("""UPDATE users SET "objectedTo" = '{P13}' WHERE id = 'u3'""");
        var o = await ReadAsync();

        Assert.Equal([("u3", 2L), ("u2", 1L)], Bars(o.OwnersBooking));
        Assert.Equal([("u18", 1L)], Bars(o.VetsBooked));
        Assert.DoesNotContain(o.VetsEarning, l => l.UserId == "u17");
        Assert.DoesNotContain(o.OwnersSpending, s => s.UserId == "u1");
        Assert.Equal(Bars(before.CaretakersBooked), Bars(o.CaretakersBooked));
        Assert.Equal(before.Tiles, o.Tiles);
    }

    [Fact]
    public async Task The_toggle_counts_declined_and_cancelled_too_and_ties_go_by_name()
    {
        await SeedAsync();
        var o = await ReadAsync(includeCancelled: true);

        // Three each: Daniel Reyes, Maya Chen, Priya Nair, in that order.
        Assert.Equal([("u2", 3L), ("u1", 3L), ("u3", 3L)], Bars(o.OwnersBooking));
        Assert.Equal([("u17", 2L), ("u18", 2L)], Bars(o.VetsBooked));
        Assert.Equal((5, 4), (o.Tiles.Bookings, o.Tiles.Visits));
        Assert.True(o.IncludeCancelled);
    }

    [Fact]
    public async Task Earned_is_completed_work_at_its_recorded_price()
    {
        await SeedAsync();
        var o = await ReadAsync();

        Assert.Equal([("u18", 12_000L), ("u17", 8_000L)], Bars(o.VetsEarning));
        Assert.Equal([("u8", 20_000L), ("u7", 10_000L)], Bars(o.CaretakersEarning));

        // Earnings never count what was not completed, toggle or not.
        var all = await ReadAsync(includeCancelled: true);
        Assert.Equal(Bars(o.VetsEarning), Bars(all.VetsEarning));
        Assert.Equal(Bars(o.CaretakersEarning), Bars(all.CaretakersEarning));
    }

    [Fact]
    public async Task Spent_stacks_payments_through_Leash_net_of_refunds_on_completed_care_settled_offline()
    {
        await SeedAsync();
        var o = await ReadAsync();

        // u2: 10,000 − 3,000 through Leash + tb3 20,000 offline.
        // u1: 2,500 + (4,000 − 4,000) through Leash + tb1 10,000 + ta1 8,000 offline.
        // u3: the failed payment counts nothing; ta3 12,000 offline.
        Assert.Equal(
            [("u2", 7_000L, 20_000L, 27_000L), ("u1", 2_500L, 18_000L, 20_500L), ("u3", 0L, 12_000L, 12_000L)],
            o.OwnersSpending.Select(s => (s.UserId, s.ThroughLeashCents, s.SettledOfflineCents, s.TotalCents)));
    }

    [Fact]
    public async Task The_tiles_compare_the_window_with_the_span_before_it()
    {
        await SeedAsync();
        var o = await ReadAsync();

        Assert.Equal(new BusinessTilesDto(3, 3, 50_000, 9_500), o.Tiles);
        Assert.Equal(new BusinessTilesDto(1, 0, 3_000, 1_000), o.Previous);
        Assert.Equal((From, To), (o.From, o.To));
    }

    [Fact]
    public async Task Each_board_is_the_top_ten()
    {
        for (var i = 1; i <= 12; i++)
            await Booking($"tt{i}", $"u{i}", "c1", "requested", 1_000, $"2031-03-{i + 1:00}T10:00:00Z");

        var o = await ReadAsync();

        Assert.Equal(10, o.OwnersBooking.Length);
        Assert.Equal([("u7", 12L)], Bars(o.CaretakersBooked));
    }

    [Fact]
    public async Task An_empty_window_has_empty_boards_and_zero_tiles()
    {
        var o = await ReadAsync();

        Assert.Empty(o.OwnersBooking);
        Assert.Empty(o.OwnersSpending);
        Assert.Equal(new BusinessTilesDto(0, 0, 0, 0), o.Tiles);
    }

    [Theory]
    [InlineData("u23")]   // support + finance
    [InlineData("u21")]   // ops
    [InlineData("u1")]    // a customer
    public async Task Only_an_admin_reads_the_business_figures(string caller)
    {
        var (overview, refusal) = await _core.Get<IMonitoringService>().BusinessAsync(
            caller, new BusinessQuery { From = From, To = To }, Ids.Now());

        Assert.Null(overview);
        Assert.Equal(AdminFailure.NotStaff, refusal!.Kind);
    }
}
