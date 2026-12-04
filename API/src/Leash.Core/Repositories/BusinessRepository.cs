using Dapper;
using Leash.Core.Models.Entities;
using Leash.Core.Models.Enums;
using Leash.Core.Repositories.Interfaces;
using Npgsql;

namespace Leash.Core.Repositories;

/// <summary>
/// The Overview's business figures (STATUS §3-MON, Phase 4), read straight
/// from <c>bookings</c>, <c>vet_appointments</c> and <c>payments</c>.
///
/// The rules, once each, here:
///  - <b>booked</b>: created in the window (<c>createdAt</c> — the moment of
///    booking; a start time would put next month's visits in this month), and
///    not declined or cancelled unless asked for;
///  - <b>earned</b>: completed, at the price recorded on the row (vets and
///    caretakers are settled offline; completed counts as paid — the owner's
///    payment rule, as the provider dashboards count it);
///  - <b>spent through Leash</b>: payments created in the window in a settled
///    status (<see cref="PaymentStatuses.Settled"/>), less what was refunded;
///  - <b>spent offline</b>: the owner's completed care, as earned above.
/// Every list is the top N, ties broken by name and then id, so it is stable.
/// </summary>
public sealed class BusinessRepository(NpgsqlDataSource db) : IBusinessRepository
{
    private const string ReadTimeout = "SET LOCAL statement_timeout = '5s'";

    private static string Window(string alias) => $"{alias}.\"createdAt\" >= @from AND {alias}.\"createdAt\" < @to";

    /// <summary>Booked: everything, or everything but declined and cancelled.</summary>
    private static string Booked(string alias) => $"(@all OR {alias}.status <> ALL(@excluded))";

    private static string Completed(string alias) => $"{alias}.status = 'completed'";

    private static readonly string[] Excluded = [BookingStatuses.Declined, BookingStatuses.Cancelled];

    private static string TilesSql => $"""
        SELECT
          (SELECT count(*)::int FROM bookings b WHERE {Window("b")} AND {Booked("b")}) AS "Bookings",
          (SELECT count(*)::int FROM vet_appointments a WHERE {Window("a")} AND {Booked("a")}) AS "Visits",
          (SELECT COALESCE(sum(b."priceTotalCents"), 0) FROM bookings b WHERE {Window("b")} AND {Completed("b")})
            + (SELECT COALESCE(sum(a."feeCents"), 0) FROM vet_appointments a WHERE {Window("a")} AND {Completed("a")})
            AS "CompletedCareCents",
          (SELECT COALESCE(sum(p."amountCents" - p."amountRefundedCents"), 0)
           FROM payments p WHERE {Window("p")} AND p.status = ANY(@settled)) AS "LeashTakingsCents"
        """;

    private const string Order = "ORDER BY \"Value\" DESC, u.name, u.id LIMIT @take";

    /// <summary>
    /// Ranking people is processing on legitimate interest (P14). Someone who
    /// asked for it to be restricted (Art. 18), or whose objection to it was
    /// upheld (Art. 21), is left out (GDPR_PLAN.md Phase 4). The tiles are
    /// totals of everyone and name nobody, so they are unchanged.
    /// </summary>
    private const string Rankable = """ AND u."restrictedAt" IS NULL AND NOT ('P14' = ANY(u."objectedTo"))""";

    private static string OwnersBookingSql => $"""
        SELECT u.id AS "UserId", u.name AS "Name", NULL::text AS "ProfileId", count(*) AS "Value"
        FROM (SELECT b."ownerId" AS uid FROM bookings b WHERE {Window("b")} AND {Booked("b")}
              UNION ALL
              SELECT a."ownerId" FROM vet_appointments a WHERE {Window("a")} AND {Booked("a")}) t
        JOIN users u ON u.id = t.uid{Rankable}
        GROUP BY u.id, u.name
        {Order}
        """;

    private static string VetsSql(string measure, string filter) => $"""
        SELECT u.id AS "UserId", u.name AS "Name", v.id AS "ProfileId", {measure} AS "Value"
        FROM vet_appointments a
        JOIN vet_profiles v ON v.id = a."vetId"
        JOIN users u ON u.id = v."userId"{Rankable}
        WHERE {Window("a")} AND {filter}
        GROUP BY u.id, u.name, v.id
        {Order}
        """;

    private static string CaretakersSql(string measure, string filter) => $"""
        SELECT u.id AS "UserId", u.name AS "Name", c.id AS "ProfileId", {measure} AS "Value"
        FROM bookings b
        JOIN caretaker_profiles c ON c.id = b."caretakerId"
        JOIN users u ON u.id = c."userId"{Rankable}
        WHERE {Window("b")} AND {filter}
        GROUP BY u.id, u.name, c.id
        {Order}
        """;

    private static string SpendersSql => $"""
        WITH leash AS (
          SELECT p."userId" AS uid, sum(p."amountCents" - p."amountRefundedCents") AS cents
          FROM payments p WHERE {Window("p")} AND p.status = ANY(@settled)
          GROUP BY p."userId"),
        offline AS (
          SELECT uid, sum(cents) AS cents FROM (
            SELECT b."ownerId" AS uid, b."priceTotalCents" AS cents FROM bookings b WHERE {Window("b")} AND {Completed("b")}
            UNION ALL
            SELECT a."ownerId", a."feeCents" FROM vet_appointments a WHERE {Window("a")} AND {Completed("a")}) x
          GROUP BY uid),
        spend AS (
          SELECT COALESCE(l.uid, o.uid) AS uid, COALESCE(l.cents, 0) AS leash, COALESCE(o.cents, 0) AS offline
          FROM leash l FULL JOIN offline o ON o.uid = l.uid)
        SELECT u.id AS "UserId", u.name AS "Name", s.leash AS "ThroughLeashCents", s.offline AS "SettledOfflineCents",
               s.leash + s.offline AS "TotalCents"
        FROM spend s JOIN users u ON u.id = s.uid{Rankable}
        WHERE s.leash + s.offline > 0
        ORDER BY "TotalCents" DESC, u.name, u.id
        LIMIT @take
        """;

    public async Task<BusinessRows> ReadAsync(
        DateTimeOffset from, DateTimeOffset to, bool includeCancelled, int take, CancellationToken ct = default)
    {
        var span = to - from;
        var args = new { from, to, all = includeCancelled, excluded = Excluded, settled = PaymentStatuses.Settled, take };
        var previousArgs = new { from = from - span, to = from, all = includeCancelled, excluded = Excluded, settled = PaymentStatuses.Settled, take };

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(ReadTimeout, transaction: tx, cancellationToken: ct));

        async Task<List<T>> List<T>(string sql)
            => [.. await conn.QueryAsync<T>(new CommandDefinition(sql, args, tx, cancellationToken: ct))];

        // One connection, so one statement at a time.
        var tiles = await conn.QuerySingleAsync<TilesRow>(new CommandDefinition(TilesSql, args, tx, cancellationToken: ct));
        var previous = await conn.QuerySingleAsync<TilesRow>(new CommandDefinition(TilesSql, previousArgs, tx, cancellationToken: ct));
        var owners = await List<LeaderRow>(OwnersBookingSql);
        var vetsBooked = await List<LeaderRow>(VetsSql("count(*)", Booked("a")));
        var caretakersBooked = await List<LeaderRow>(CaretakersSql("count(*)", Booked("b")));
        var vetsEarning = await List<LeaderRow>(VetsSql("sum(a.\"feeCents\")", Completed("a")));
        var caretakersEarning = await List<LeaderRow>(CaretakersSql("sum(b.\"priceTotalCents\")", Completed("b")));
        var spenders = await List<SpenderRow>(SpendersSql);

        await tx.CommitAsync(ct);
        return new BusinessRows(tiles, previous, owners, vetsBooked, caretakersBooked, vetsEarning, caretakersEarning, spenders);
    }
}
