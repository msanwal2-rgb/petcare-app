namespace Leash.Core.Privacy;

/// <summary>Which of a data-subject request's two answers is being made (GDPR_PLAN.md B4).</summary>
public enum ExportKind
{
    /// <summary>Art. 15: a copy of everything held about the person, with why, who sees it and for how long.</summary>
    Access,

    /// <summary>Art. 20: only what the person provided, on contract or consent, machine-readable.</summary>
    Portability,
}

/// <summary>
/// One part of a person's data: the rows of one table that are theirs, in
/// one capacity (the bookings they made, the bookings they took as a
/// caretaker…).
/// </summary>
/// <param name="Key">Stable name, used as the JSON key.</param>
/// <param name="Table">The table, as the personal data map names it.</param>
/// <param name="Title">The heading the person reads.</param>
/// <param name="Where">Which rows: SQL over the alias <c>t</c>, with <c>@userId</c>.</param>
/// <param name="OrderBy">SQL over <c>t</c>.</param>
/// <param name="Provided">
/// The person wrote or caused these rows themselves, so they may go into a
/// portability file (Art. 20) — if the map also says the column is portable.
/// </param>
/// <param name="Only">
/// For rows that are about the person but written by someone else (a review
/// of them, a booking they received): the columns that are the person's to
/// see. Without it, every column the map says access returns. The other
/// party's own words, contact details and addresses are left out (Art. 15(4)).
/// </param>
/// <param name="Expressions">A column computed in SQL instead of read as stored.</param>
public sealed record ExportSection(
    string Key,
    string Table,
    string Title,
    string Where,
    string OrderBy,
    bool Provided,
    IReadOnlyList<string>? Only = null,
    IReadOnlyDictionary<string, string>? Expressions = null);

/// <summary>
/// What an access or portability request returns (GDPR_PLAN.md Phase 4), as
/// a list of <see cref="ExportSection"/>s. The columns come from
/// <see cref="PersonalDataMap"/>: a section returns the columns whose rule
/// says <see cref="ExportRule.Access"/> or
/// <see cref="ExportRule.AccessAndPortability"/>, and never a credential.
/// This list only says which rows are the person's.
///
/// <c>ExportPlanCoverageTests</c> holds it to the map: every column the map
/// says access returns is returned by some section, and every section names
/// real, exportable columns. A new table or column with an export rule fails
/// the build until a section returns it.
/// </summary>
public static class ExportPlan
{
    // A person has at most one profile of each kind (unique "userId"), so these
    // are scalar: compared with =, Postgres works each out once and can use the
    // index on the other side even inside an OR. As IN (…) inside an OR it
    // scanned the whole table (Phase 7 load run).
    private const string OwnCaretaker = """(SELECT c.id FROM caretaker_profiles c WHERE c."userId" = @userId)""";
    private const string OwnVet = """(SELECT v.id FROM vet_profiles v WHERE v."userId" = @userId)""";
    private const string OwnShelter = """(SELECT s.id FROM shelter_profiles s WHERE s."userId" = @userId)""";
    private const string OwnOrders = """(SELECT o.id FROM orders o WHERE o."userId" = @userId)""";

    /// <summary>
    /// An activity line reads "{actor} accepted {subject}'s booking"; the
    /// names are filled in when it is shown. Here they become "You" and
    /// "another person", so nobody else's name is in the file.
    /// </summary>
    private const string ActivitySummary = """
        replace(replace(replace(replace(t.summary,
          '{actor}''s', CASE WHEN t."actorUserId" = @userId THEN 'Your' WHEN t."actorRole" = 'staff' THEN 'Leash staff''s'
                             WHEN t."actorRole" = 'system' THEN 'Leash''s' ELSE 'Another person''s' END),
          '{actor}', CASE WHEN t."actorUserId" = @userId THEN 'You' WHEN t."actorRole" = 'staff' THEN 'Leash staff'
                          WHEN t."actorRole" = 'system' THEN 'Leash' ELSE 'Another person' END),
          '{subject}''s', CASE WHEN t."subjectUserId" = @userId THEN 'your' ELSE 'another person''s' END),
          '{subject}', CASE WHEN t."subjectUserId" = @userId THEN 'you' ELSE 'another person' END)
        """;

    private static readonly Dictionary<string, string> RenderedActivity = new() { ["summary"] = ActivitySummary };

    public static readonly IReadOnlyList<ExportSection> Sections =
    [
        new("account", "users", "Your account",
            """t.id = @userId""", "t.id", Provided: true),

        new("pets", "pets", "Your pets",
            """t."ownerId" = @userId""", "t.id", Provided: true),
        new("health-records", "medical_records", "Your pets' health records",
            """t."petId" IN (SELECT p.id FROM pets p WHERE p."ownerId" = @userId)""", """t."occurredAt", t.id""", Provided: false),

        new("caretaker-profile", "caretaker_profiles", "Your caretaker profile",
            """t."userId" = @userId""", "t.id", Provided: true),
        new("caretaker-rates", "pricing_entries", "Your rates",
            $"""t."caretakerId" = {OwnCaretaker}""", "t.id", Provided: true),
        new("caretaker-availability", "availability_days", "Your availability as a caretaker",
            $"""t."caretakerId" = {OwnCaretaker}""", "t.date, t.id", Provided: true),

        new("bookings-made", "bookings", "Bookings you made",
            """t."ownerId" = @userId""", """t."startDateTime", t.id""", Provided: true),
        new("bookings-received", "bookings", "Bookings you took as a caretaker",
            $"""t."caretakerId" = {OwnCaretaker} AND t."ownerId" <> @userId""", """t."startDateTime", t.id""", Provided: false,
            Only: ["serviceType", "startDateTime", "endDateTime", "status", "createdAt", "priceTotalCents"]),

        new("messages-sent", "messages", "Messages you sent",
            """t."fromUserId" = @userId""", """t."createdAt", t.id""", Provided: true),
        new("messages-received", "messages", "Messages sent to you",
            $"""
            t."fromUserId" <> @userId
            AND t."bookingId" IN (SELECT b.id FROM bookings b WHERE b."ownerId" = @userId OR b."caretakerId" = {OwnCaretaker})
            """, """t."createdAt", t.id""", Provided: false,
            Only: ["body", "createdAt", "readAt"]),

        new("reviews-written", "reviews", "Reviews you wrote",
            """t."fromUserId" = @userId""", """t."createdAt", t.id""", Provided: true),
        new("reviews-received", "reviews", "Reviews of you",
            """t."toUserId" = @userId AND t."fromUserId" <> @userId""", """t."createdAt", t.id""", Provided: false,
            Only: ["kind", "rating", "comment", "createdAt"]),

        new("vet-profile", "vet_profiles", "Your vet profile",
            """t."userId" = @userId""", "t.id", Provided: true),
        new("vet-availability", "vet_availability_days", "Your availability as a vet",
            $"""t."vetId" = {OwnVet}""", "t.date, t.id", Provided: true),

        new("appointments-made", "vet_appointments", "Vet visits you booked",
            """t."ownerId" = @userId""", """t."startDateTime", t.id""", Provided: true),
        new("appointments-received", "vet_appointments", "Visits booked with you as a vet",
            $"""t."vetId" = {OwnVet} AND t."ownerId" <> @userId""", """t."startDateTime", t.id""", Provided: false,
            Only: ["mode", "startDateTime", "endDateTime", "status", "priority", "createdAt", "discountPct", "baseFeeCents", "feeCents"]),

        new("shelter-profile", "shelter_profiles", "Your shelter profile",
            """t."userId" = @userId""", "t.id", Provided: true),
        new("listings", "adoption_listings", "Your adoption listings",
            $"""t."shelterId" = {OwnShelter}""", """t."createdAt", t.id""", Provided: true),

        new("applications-made", "adoption_applications", "Adoption applications you made",
            """t."applicantId" = @userId""", """t."createdAt", t.id""", Provided: true),
        new("applications-received", "adoption_applications", "Adoption applications to your shelter",
            $"""t."shelterId" = {OwnShelter} AND t."applicantId" <> @userId""", """t."createdAt", t.id""", Provided: false,
            Only: ["petName", "status", "decisionNote", "decidedAt", "completedAt", "createdAt", "updatedAt"]),

        new("orders", "orders", "Your orders",
            """t."userId" = @userId""", """t."placedAt", t.id""", Provided: true),
        new("order-items", "order_items", "What you ordered",
            $"""t."orderId" IN {OwnOrders}""", """t."orderId", t.id""", Provided: true),
        new("order-events", "order_events", "Your orders' delivery history",
            $"""t."orderId" IN {OwnOrders}""", """t."occurredAt", t.id""", Provided: false),

        new("payments", "payments", "Your payments",
            """t."userId" = @userId""", """t."createdAt", t.id""", Provided: false),
        new("refunds", "refunds", "Your refunds",
            """t."paymentId" IN (SELECT p.id FROM payments p WHERE p."userId" = @userId)""", """t."createdAt", t.id""", Provided: false),
        new("memberships", "subscriptions", "Your Leash Plus memberships",
            """t."userId" = @userId""", """t."createdAt", t.id""", Provided: false),

        new("notifications", "notifications", "Your notifications",
            """t."userId" = @userId""", """t."createdAt", t.id""", Provided: false),

        new("activity-yours", "activity_events", "What you did on Leash",
            """t."actorUserId" = @userId""", """t."occurredAt", t.id""", Provided: false,
            Expressions: RenderedActivity),
        new("activity-about-you", "activity_events", "What others did that concerned you",
            """t."subjectUserId" = @userId AND t."actorUserId" IS DISTINCT FROM @userId""", """t."occurredAt", t.id""", Provided: false,
            Only: ["occurredAt", "category", "action", "targetType", "summary"],
            Expressions: RenderedActivity),

        new("requests", "api_requests", "Requests your devices made to Leash",
            """t."userId" = @userId""", """t."occurredAt", t.id""", Provided: false),
        new("errors", "error_events", "Errors you ran into",
            """t."userId" = @userId""", """t."occurredAt", t.id""", Provided: false),

        new("terms-accepted", "terms_acceptances", "The terms of service you accepted",
            """t."userId" = @userId""", """t."acceptedAt", t.id""", Provided: false),
        new("notices-acknowledged", "notice_acknowledgements", "The privacy notices you were shown",
            """t."userId" = @userId""", """t."acknowledgedAt", t.id""", Provided: false),
        new("consents", "consents", "Your consents, given and withdrawn",
            """t."userId" = @userId""", """t."grantedAt", t.id""", Provided: false),

        new("privacy-requests", "privacy_requests", "Your privacy requests",
            """t."userId" = @userId""", """t."receivedAt", t.id""", Provided: false),
        new("deletions", "erasure_jobs", "Account deletions you asked for",
            """t."userId" = @userId""", """t."requestedAt", t.id""", Provided: false),
    ];

    /// <summary>
    /// The columns a section returns for this kind of export, in the map's
    /// order. Access: every column the map exports (or the section's
    /// <see cref="ExportSection.Only"/>). Portability: only portable columns,
    /// and only in sections the person provided.
    /// </summary>
    public static IReadOnlyList<PersonalDataRule> Columns(ExportSection section, ExportKind kind)
    {
        if (kind == ExportKind.Portability && !section.Provided) return [];

        var table = PersonalDataMap.Tables.Single(t => t.Table == section.Table);
        return [.. table.Rules.Where(r =>
            r.Class != DataClass.Credential
            && (kind == ExportKind.Access ? r.Export != ExportRule.None : r.Export == ExportRule.AccessAndPortability)
            && (section.Only is null || section.Only.Contains(r.Location.Column)))];
    }

    /// <summary>What the map says about the table: the purposes of the columns returned, how long it is kept, who else holds it.</summary>
    public static (IReadOnlyList<Purpose> Purposes, string Retention, IReadOnlyList<string> HeldBy) About(ExportSection section)
    {
        var table = PersonalDataMap.Tables.Single(t => t.Table == section.Table);
        var columns = Columns(section, ExportKind.Access);
        var purposes = columns.SelectMany(r => r.Purposes).Distinct().OrderBy(p => p.Id.Length).ThenBy(p => p.Id).ToList();
        var heldBy = table.Rules.Select(r => r.Processor).OfType<string>().Distinct().ToList();
        return (purposes, table.Rules[0].Retention, heldBy);
    }
}
