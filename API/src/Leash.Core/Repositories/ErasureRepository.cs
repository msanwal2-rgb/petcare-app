using Dapper;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Models.Enums;
using Leash.Core.Payments;
using Leash.Core.Persistence;
using Leash.Core.Privacy;
using Leash.Core.Repositories.Interfaces;
using Npgsql;

namespace Leash.Core.Repositories;

/// <summary>
/// Dapper over <c>erasure_jobs</c> and <c>erasure_steps</c>, and the SQL of
/// every Database step of <see cref="ErasurePlan"/>.
///
/// <para>Each step is a table, a predicate and a change. The predicate selects
/// only rows of this person that <b>still hold the data</b>, which makes three
/// things one: the batch (<c>… WHERE id IN (SELECT id … WHERE predicate
/// LIMIT n)</c>), idempotency (a finished step's predicate matches nothing),
/// and verification (<c>count(*) … WHERE predicate</c> must be 0).</para>
/// </summary>
public sealed class ErasureRepository(NpgsqlDataSource db) : IErasureRepository
{
    /// <param name="Set">The change; null deletes the rows.</param>
    /// <param name="Key">What identifies a row for the batch (a partitioned table's key includes its partition column).</param>
    private sealed record StepSql(string Table, string Predicate, string? Set, string Key = "id");

    /// <summary>The placeholder the users row's email becomes (unique, and never deliverable).</summary>
    private const string ScrubbedEmail = "'deleted+' || id || '@removed.invalid'";

    /// <summary>
    /// What an activity summary that quoted a word the person typed (a pet's
    /// name, through <c>ActivityText.Literal</c>) becomes. Keyed by action; the
    /// coverage test holds every <c>Literal</c> call site to an entry here.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> LiteralFreeSummaries = new Dictionary<string, string>
    {
        [ActivityActions.PetCreated.Name] = "{actor} added a pet",
        [ActivityActions.PetUpdated.Name] = "{actor} updated a pet",
        [ActivityActions.PetDeleted.Name] = "{actor} deleted a pet",
        [ActivityActions.MedicalRecordAdded.Name] = "{actor} added a health record",
        [ActivityActions.MedicalRecordDeleted.Name] = "{actor} deleted a health record",
        [ActivityActions.AppointmentRequested.Name] = "{actor} requested an appointment with {subject}",
        [ActivityActions.GuestAppointmentRequested.Name] = "{actor} requested an appointment with {subject}",
        [ActivityActions.ListingCreated.Name] = "{actor} drafted a listing",
        [ActivityActions.ApplicationSubmitted.Name] = "{actor} applied to {subject} to adopt a pet",
        [ActivityActions.ApplicationUnderReview.Name] = "{actor} started reviewing {subject}'s application",
        [ActivityActions.ApplicationApproved.Name] = "{actor} approved {subject}'s application",
        [ActivityActions.ApplicationRejected.Name] = "{actor} turned down {subject}'s application",
        [ActivityActions.ApplicationWithdrawn.Name] = "{actor} withdrew their application to {subject}",
        [ActivityActions.AdoptionCompleted.Name] = "{actor} completed {subject}'s adoption",
        [ActivityActions.AdminAdoptionReverse.Name] = "{actor} returned a pet from {subject} to the shelter",
    };

    /// <summary>The audit summary of an adoption reversal names the pet; this is what it becomes.</summary>
    public const string ReversalSummary = "Returned a pet to the shelter";

    private static readonly string LiteralCase =
        "CASE action " + string.Join(" ", LiteralFreeSummaries.Select(kv => $"WHEN '{kv.Key}' THEN '{kv.Value.Replace("'", "''")}'")) + " END";

    // A person has at most one profile of each kind (unique "userId"), so these
    // are scalar: compared with =, Postgres works each out once and can use the
    // index on the other side even inside an OR. As IN (…) inside an OR it
    // scanned the whole table (Phase 7 load run).
    private const string MyCaretaker = """(SELECT id FROM caretaker_profiles WHERE "userId" = @userId)""";
    private const string MyVet = """(SELECT id FROM vet_profiles WHERE "userId" = @userId)""";
    private const string MyShelter = """(SELECT id FROM shelter_profiles WHERE "userId" = @userId)""";

    private static readonly Dictionary<string, StepSql> Sql = new()
    {
        ["activity-literals"] = new("activity_events",
            $"""("actorUserId" = @userId OR "subjectUserId" = @userId) AND action = ANY(@literalActions) AND summary <> {LiteralCase}""",
            $"summary = {LiteralCase}", """id, "occurredAt" """),

        // Rows about the person — as the target, or through something of
        // theirs — written before the request. The erasure's own audit row is
        // after it, so an admin's override reason survives as accountability.
        ["audit-notes"] = new("admin_audit_log",
            $"""
            "createdAt" < @before
            AND (metadata ?| ARRAY['note', 'reason'] OR (action = 'adoption.reverse' AND summary <> '{ReversalSummary}'))
            AND (("targetType" = 'user' AND "targetId" = @userId)
              OR ("targetType" = 'subscription' AND "targetId" IN (SELECT id FROM subscriptions WHERE "userId" = @userId))
              OR ("targetType" = 'payment' AND "targetId" IN (SELECT id FROM payments WHERE "userId" = @userId))
              OR ("targetType" = 'adoption_application' AND "targetId" IN (SELECT id FROM adoption_applications WHERE "applicantId" = @userId))
              OR ("targetType" = 'caretaker_profile' AND "targetId" = {MyCaretaker})
              OR ("targetType" = 'vet_profile' AND "targetId" = {MyVet})
              OR ("targetType" = 'shelter_profile' AND "targetId" = {MyShelter}))
            """,
            $"""
            metadata = CASE WHEN metadata IS NULL THEN NULL ELSE metadata - 'note' - 'reason' END,
            summary = CASE WHEN action = 'adoption.reverse' THEN '{ReversalSummary}' ELSE summary END
            """),

        ["messages"] = new("messages",
            """ "fromUserId" = @userId AND body <> 'Message deleted' """,
            "body = 'Message deleted'"),

        ["reviews-written"] = new("reviews",
            """ "fromUserId" = @userId AND comment <> '' """,
            "comment = ''"),

        ["reviews-received"] = new("reviews",
            """ "toUserId" = @userId """,
            null),

        ["booking-notes"] = new("bookings",
            """ "ownerId" = @userId AND notes <> '' """,
            "notes = ''"),

        ["appointment-notes"] = new("vet_appointments",
            """ "ownerId" = @userId AND (reason <> '' OR COALESCE(cardinality(symptoms), 0) > 0 OR notes <> '') """,
            "reason = '', symptoms = ARRAY[]::text[], notes = ''"),

        ["adoption-answers"] = new("adoption_applications",
            """
            "applicantId" = @userId
            AND ("householdAdults" <> 0 OR "householdChildren" <> 0 OR "hasOtherPets" OR "otherPetsNotes" <> ''
              OR "homeType" <> '' OR "fencedYard" OR "ownsHome" OR "hoursAlonePerDay" <> 0
              OR experience <> '' OR message <> '' OR "decisionNote" <> '')
            """,
            """
            "householdAdults" = 0, "householdChildren" = 0, "hasOtherPets" = false, "otherPetsNotes" = '',
            "homeType" = '', "fencedYard" = false, "ownsHome" = false, "hoursAlonePerDay" = 0,
            experience = '', message = '', "decisionNote" = ''
            """),

        ["shelter-listings"] = new("adoption_listings",
            $""" "shelterId" = {MyShelter} """,
            null),

        ["medical-records"] = new("medical_records",
            """ "petId" IN (SELECT id FROM pets WHERE "ownerId" = @userId) """,
            null),

        // A vet appointment's foreign key would delete the appointment with the
        // pet, taking the vet's history with it; such a pet is emptied instead.
        ["pets"] = new("pets",
            """ "ownerId" = @userId AND NOT EXISTS (SELECT 1 FROM vet_appointments a WHERE a."petId" = pets.id) """,
            null),

        ["pets-kept-for-appointments"] = new("pets",
            """
            "ownerId" = @userId
            AND (name <> 'A pet' OR COALESCE(cardinality(allergies), 0) > 0 OR COALESCE(cardinality(medications), 0) > 0
              OR "behaviorNotes" <> '' OR "feedingInstructions" <> '' OR "vetName" <> '' OR "vetPhone" <> '')
            """,
            """
            name = 'A pet', allergies = ARRAY[]::text[], medications = ARRAY[]::text[],
            "behaviorNotes" = '', "feedingInstructions" = '', "vetName" = '', "vetPhone" = ''
            """),

        ["order-instructions"] = new("orders",
            """ "userId" = @userId AND "deliveryInstructions" <> '' """,
            "\"deliveryInstructions\" = ''"),

        // The outbox rows go with them (ON DELETE CASCADE).
        ["notifications"] = new("notifications",
            """ "userId" = @userId """,
            null),

        ["refresh-tokens"] = new("refresh_tokens",
            """ "userId" = @userId """,
            null),

        ["verification-tokens"] = new("verification_tokens",
            """ identifier = @userId """,
            null),

        ["caretaker-pricing"] = new("pricing_entries",
            $""" "caretakerId" = {MyCaretaker} """,
            null),

        ["caretaker-availability"] = new("availability_days",
            $""" "caretakerId" = {MyCaretaker} """,
            null),

        ["caretaker-profile"] = new("caretaker_profiles",
            """
            "userId" = @userId
            AND (bio <> '' OR COALESCE(cardinality("servicesOffered"), 0) > 0 OR "serviceRadiusMiles" <> 0
              OR COALESCE(cardinality("acceptedSpecies"), 0) > 0 OR "fencedYard" OR "hasOtherPets" OR "smokeFree"
              OR COALESCE(cardinality(certifications), 0) > 0 OR "backgroundCheckStatus" <> 'none'
              OR rating <> 0 OR "reviewCount" <> 0 OR "responseRatePct" <> 0)
            """,
            """
            bio = '', "servicesOffered" = ARRAY[]::text[], "serviceRadiusMiles" = 0, "acceptedSpecies" = ARRAY[]::text[],
            "fencedYard" = false, "hasOtherPets" = false, "smokeFree" = false, certifications = ARRAY[]::text[],
            "backgroundCheckStatus" = 'none', rating = 0, "reviewCount" = 0, "responseRatePct" = 0
            """),

        ["vet-availability"] = new("vet_availability_days",
            $""" "vetId" = {MyVet} """,
            null),

        ["vet-profile"] = new("vet_profiles",
            """
            "userId" = @userId
            AND ("clinicName" <> '' OR bio <> '' OR COALESCE(cardinality(specialties), 0) > 0 OR "licenseNumber" <> ''
              OR "licenseState" <> '' OR "verificationStatus" <> 'none' OR "yearsExperience" <> 0
              OR COALESCE(cardinality("acceptedSpecies"), 0) > 0 OR COALESCE(cardinality("consultModes"), 0) > 0
              OR "emergencyAvailable" OR "clinicCity" <> '' OR "clinicState" <> '' OR lat <> 0 OR lng <> 0
              OR rating <> 0 OR "reviewCount" <> 0 OR "responseRatePct" <> 0 OR "consultFeeCents" <> 0 OR "clinicPhone" <> '')
            """,
            """
            "clinicName" = '', bio = '', specialties = ARRAY[]::text[], "licenseNumber" = '', "licenseState" = '',
            "verificationStatus" = 'none', "yearsExperience" = 0, "acceptedSpecies" = ARRAY[]::text[],
            "consultModes" = ARRAY[]::text[], "emergencyAvailable" = false, "clinicCity" = '', "clinicState" = '',
            lat = 0, lng = 0, rating = 0, "reviewCount" = 0, "responseRatePct" = 0, "consultFeeCents" = 0, "clinicPhone" = ''
            """),

        ["shelter-profile"] = new("shelter_profiles",
            """
            "userId" = @userId
            AND (name <> 'Deleted account' OR bio <> '' OR "registrationNumber" <> '' OR "registrationState" <> ''
              OR "verificationStatus" <> 'none' OR COALESCE(cardinality("acceptedSpecies"), 0) > 0 OR "websiteUrl" <> ''
              OR phone <> '' OR email <> '' OR "addressLine" <> '' OR city <> '' OR state <> '' OR lat <> 0 OR lng <> 0
              OR "adoptionPolicy" <> '' OR "responseRatePct" <> 0)
            """,
            """
            name = 'Deleted account', bio = '', "registrationNumber" = '', "registrationState" = '',
            "verificationStatus" = 'none', "acceptedSpecies" = ARRAY[]::text[], "websiteUrl" = '', phone = '',
            email = '', "addressLine" = '', city = '', state = '', lat = 0, lng = 0, "adoptionPolicy" = '',
            "responseRatePct" = 0
            """),

        ["activity-addresses"] = new("activity_events",
            """ ("actorUserId" = @userId OR "subjectUserId" = @userId) AND ip IS NOT NULL """,
            "ip = NULL", """id, "occurredAt" """),

        // Last of the Database steps: the steps above find rows through the
        // account. The provider's customer id stays until the provider has
        // deleted the customer (ErasurePlan.StripeCustomer).
        // Staff may have recorded a request from the person's address before
        // linking it to the account: those are found by the address. This step
        // runs before "account" scrubs it.
        ["privacy-requests"] = new("privacy_requests",
            """
            ("userId" = @userId OR lower("contactEmail") = (SELECT lower(u.email) FROM users u WHERE u.id = @userId))
            AND ("contactEmail" <> '' OR details <> '')
            """,
            """ "contactEmail" = '', details = '' """),

        ["terms-acceptances"] = new("terms_acceptances",
            """ "userId" = @userId """,
            null),

        ["notice-acknowledgements"] = new("notice_acknowledgements",
            """ "userId" = @userId """,
            null),

        ["consents"] = new("consents",
            """ "userId" = @userId """,
            null),

        ["account"] = new("users",
            $"""
            id = @userId
            AND (status <> 'deleted' OR name <> 'Deleted account' OR email <> {ScrubbedEmail} OR phone <> ''
              OR "avatarUrl" <> '' OR "passwordHash" IS NOT NULL OR "googleId" IS NOT NULL OR "addressCity" <> ''
              OR "addressState" <> '' OR lat <> 0 OR lng <> 0 OR "suspendedReason" <> ''
              OR COALESCE(cardinality(roles), 0) > 0 OR COALESCE(cardinality("staffRoles"), 0) > 0 OR "isOps"
              OR "pendingEmail" IS NOT NULL)
            """,
            $"""
            status = 'deleted', "deletedAt" = COALESCE("deletedAt", @now), "sessionsValidFrom" = @now,
            name = 'Deleted account', email = {ScrubbedEmail}, phone = '', "avatarUrl" = '',
            "passwordHash" = NULL, "googleId" = NULL, "addressCity" = '', "addressState" = '', lat = 0, lng = 0,
            "suspendedReason" = '', roles = ARRAY[]::text[], "staffRoles" = ARRAY[]::text[], "isOps" = false,
            "pendingEmail" = NULL
            """),
    };

    /// <summary>The Database steps this repository can run — the coverage test compares them with the plan.</summary>
    public static IReadOnlyCollection<string> DatabaseSteps => Sql.Keys;

    // ── Requests ─────────────────────────────────────────────────────────

    public async Task<ErasureSubjectEntity?> LockSubjectAsync(string userId, ITransactionScope scope, CancellationToken ct = default)
        => await scope.Connection.QuerySingleOrDefaultAsync<ErasureSubjectEntity>(new CommandDefinition(
            """
            SELECT id, email, name, status, "passwordHash", "lastLoginAt"
            FROM users WHERE id = @userId FOR UPDATE
            """, new { userId }, scope.Transaction, cancellationToken: ct));

    public async Task<IReadOnlyList<ErasureBlockerDto>> FindBlockersAsync(
        string userId, ITransactionScope? scope = null, CancellationToken ct = default)
    {
        await using var session = await DbSession.OpenAsync(db, scope, ct);
        var counts = await session.Connection.QuerySingleAsync<(int Bookings, int Appointments, int Orders, int Memberships, int Adoptions, int Refunds)>(
            new CommandDefinition(
                $"""
                SELECT
                  (SELECT count(*)::int FROM bookings
                    WHERE ("ownerId" = @userId OR "caretakerId" = {MyCaretaker}) AND status = ANY(@liveBookings)),
                  (SELECT count(*)::int FROM vet_appointments
                    WHERE ("ownerId" = @userId OR "vetId" = {MyVet}) AND status = ANY(@liveAppointments)),
                  (SELECT count(*)::int FROM orders
                    WHERE "userId" = @userId AND status = ANY(@undeliveredOrders)),
                  (SELECT count(*)::int FROM subscriptions
                    WHERE "userId" = @userId AND status = ANY(@liveMemberships) AND NOT "cancelAtPeriodEnd"),
                  (SELECT count(*)::int FROM adoption_applications
                    WHERE ("applicantId" = @userId OR "shelterId" = {MyShelter}) AND status = ANY(@openApplications)),
                  (SELECT count(*)::int FROM refunds r JOIN payments p ON p.id = r."paymentId"
                    WHERE p."userId" = @userId AND r.status = @pendingRefund)
                """,
                new
                {
                    userId,
                    liveBookings = new[] { BookingStatuses.Requested, BookingStatuses.Accepted, BookingStatuses.InProgress },
                    liveAppointments = new[] { AppointmentStatuses.Requested, AppointmentStatuses.Confirmed, AppointmentStatuses.InProgress },
                    undeliveredOrders = new[]
                    {
                        OrderStatuses.Paid, OrderStatuses.Processing, OrderStatuses.Packed,
                        OrderStatuses.Shipped, OrderStatuses.OutForDelivery,
                    },
                    liveMemberships = new[] { SubscriptionStatuses.Trialing, SubscriptionStatuses.Active, SubscriptionStatuses.PastDue },
                    openApplications = new[] { ApplicationStatuses.Submitted, ApplicationStatuses.UnderReview, ApplicationStatuses.Approved },
                    pendingRefund = RefundStatuses.Pending,
                },
                session.Transaction, cancellationToken: ct));

        var blockers = new List<ErasureBlockerDto>();
        void Add(string kind, int n, string message) { if (n > 0) blockers.Add(new ErasureBlockerDto(kind, n, message)); }

        Add("booking", counts.Bookings, "Bookings that are requested, accepted or under way. Cancel them, or wait until they finish.");
        Add("appointment", counts.Appointments, "Vet appointments that are requested, confirmed or under way. Cancel them, or wait until they finish.");
        Add("order", counts.Orders, "Orders that haven't been delivered yet. Wait until they arrive.");
        Add("membership", counts.Memberships, "Leash Plus is still renewing. Cancel it first; it can run to the end of the period you paid for.");
        Add("adoption", counts.Adoptions, "Adoption applications that are still open. Withdraw them, or wait for a decision.");
        Add("refund", counts.Refunds, "A refund is still on its way to you. Wait until it arrives.");
        return blockers;
    }

    public Task RestrictAsync(string userId, DateTimeOffset at, ITransactionScope scope, CancellationToken ct = default)
        => scope.Connection.ExecuteAsync(new CommandDefinition(
            """UPDATE users SET status = @restricted, "sessionsValidFrom" = @at WHERE id = @userId""",
            new { userId, at, restricted = AccountStatus.RestrictedForErasure }, scope.Transaction, cancellationToken: ct));

    public async Task CreateJobAsync(ErasureJobEntity job, IReadOnlyList<string> steps, ITransactionScope scope, CancellationToken ct = default)
    {
        await scope.Connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO erasure_jobs
              (id, "userId", source, "requestedBy", "requestedAt", "dueAt", status, "priorStatus",
               "notifyEmail", attempts, "nextAttemptAt")
            VALUES (@Id, @UserId, @Source, @RequestedBy, @RequestedAt, @DueAt, @Status, @PriorStatus,
                    @NotifyEmail, 0, @DueAt)
            """, job, scope.Transaction, cancellationToken: ct));

        await scope.Connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO erasure_steps ("jobId", step, "position", status)
            SELECT @jobId, s.step, s.pos::int, @pending
            FROM unnest(@steps) WITH ORDINALITY AS s(step, pos)
            """,
            new { jobId = job.Id, steps = steps.ToArray(), pending = ErasureStepStatuses.Pending },
            scope.Transaction, cancellationToken: ct));
    }

    private const string JobColumns = """
        id, "userId", source, "requestedBy", "requestedAt", "dueAt", status, "priorStatus", "notifyEmail",
        attempts, "nextAttemptAt", "lockedAt", "lastError", "completedAt", "cancelledAt"
        """;

    public async Task<ErasureJobEntity?> GetOpenJobAsync(
        string userId, ITransactionScope? scope = null, bool forUpdate = false, CancellationToken ct = default)
    {
        await using var session = await DbSession.OpenAsync(db, scope, ct);
        return await session.Connection.QuerySingleOrDefaultAsync<ErasureJobEntity>(new CommandDefinition(
            $"""
            SELECT {JobColumns} FROM erasure_jobs
            WHERE "userId" = @userId AND status = ANY(@open)
            {(forUpdate ? "FOR UPDATE" : "")}
            """,
            new { userId, open = ErasureJobStatuses.Open }, session.Transaction, cancellationToken: ct));
    }

    public async Task<ErasureJobEntity?> GetLatestJobAsync(string userId, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.QueryFirstOrDefaultAsync<ErasureJobEntity>(new CommandDefinition(
            $"""SELECT {JobColumns} FROM erasure_jobs WHERE "userId" = @userId ORDER BY "requestedAt" DESC, id DESC LIMIT 1""",
            new { userId }, cancellationToken: ct));
    }

    public async Task<ErasureJobEntity?> GetJobAsync(string jobId, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<ErasureJobEntity>(new CommandDefinition(
            $"""SELECT {JobColumns} FROM erasure_jobs WHERE id = @jobId""", new { jobId }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<ErasureStepEntity>> ListStepsAsync(string jobId, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        return [.. await conn.QueryAsync<ErasureStepEntity>(new CommandDefinition(
            """
            SELECT "jobId", step, "position", status, "rowsDone", attempts, "lastError", "doneAt"
            FROM erasure_steps WHERE "jobId" = @jobId ORDER BY "position"
            """, new { jobId }, cancellationToken: ct))];
    }

    public Task BringForwardAsync(string jobId, DateTimeOffset now, ITransactionScope scope, CancellationToken ct = default)
        => scope.Connection.ExecuteAsync(new CommandDefinition(
            """UPDATE erasure_jobs SET "dueAt" = LEAST("dueAt", @now), "nextAttemptAt" = LEAST("nextAttemptAt", @now) WHERE id = @jobId""",
            new { jobId, now }, scope.Transaction, cancellationToken: ct));

    public async Task<bool> CancelAsync(ErasureJobEntity job, DateTimeOffset at, ITransactionScope scope, CancellationToken ct = default)
    {
        // Only a job nothing has touched: once a step has run, the person's data
        // is partly gone and "cancel" could not give it back.
        var cancelled = await scope.Connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE erasure_jobs SET status = @cancelledStatus, "cancelledAt" = @at, "notifyEmail" = NULL, "lockedAt" = NULL
            WHERE id = @id AND status = @scheduled AND "lockedAt" IS NULL
              AND NOT EXISTS (SELECT 1 FROM erasure_steps WHERE "jobId" = @id AND (status <> @pending OR attempts > 0))
            """,
            new
            {
                id = job.Id, at, cancelledStatus = ErasureJobStatuses.Cancelled, scheduled = ErasureJobStatuses.Scheduled,
                pending = ErasureStepStatuses.Pending,
            }, scope.Transaction, cancellationToken: ct));
        if (cancelled == 0) return false;

        await scope.Connection.ExecuteAsync(new CommandDefinition(
            """UPDATE users SET status = @prior WHERE id = @userId AND status = @restricted""",
            new { prior = job.PriorStatus, userId = job.UserId, restricted = AccountStatus.RestrictedForErasure },
            scope.Transaction, cancellationToken: ct));
        return true;
    }

    // ── Running ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ErasureJobEntity>> ClaimAsync(
        DateTimeOffset now, DateTimeOffset leaseExpiredBefore, int limit, string? jobId = null, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        return [.. await conn.QueryAsync<ErasureJobEntity>(new CommandDefinition(
            $"""
            WITH due AS (
              SELECT id FROM erasure_jobs
              WHERE status = ANY(@open)
                AND "nextAttemptAt" <= @now
                AND ("lockedAt" IS NULL OR "lockedAt" < @leaseExpiredBefore)
                AND (@jobId::text IS NULL OR id = @jobId)
              ORDER BY "nextAttemptAt", id
              LIMIT @limit
              FOR UPDATE SKIP LOCKED
            )
            UPDATE erasure_jobs j
            SET "lockedAt" = @now, attempts = j.attempts + 1,
                status = CASE WHEN j.status = @scheduled THEN @running ELSE j.status END
            FROM due WHERE j.id = due.id
            RETURNING {string.Join(", ", JobColumns.Split(',').Select(c => "j." + c.Trim()))}
            """,
            new
            {
                now, leaseExpiredBefore, limit, jobId, open = ErasureJobStatuses.Open,
                scheduled = ErasureJobStatuses.Scheduled, running = ErasureJobStatuses.Running,
            },
            cancellationToken: ct))];
    }

    public async Task<int> RunBatchAsync(
        ErasureJobEntity job, string step, DateTimeOffset lease, DateTimeOffset now, int limit, CancellationToken ct = default)
    {
        var sql = Sql[step];
        await using var scope = await new UnitOfWork(db).BeginAsync(ct);

        // The lease first, so a worker that lost the job changes nothing.
        var held = await scope.Connection.ExecuteAsync(new CommandDefinition(
            """UPDATE erasure_jobs SET "lockedAt" = @now WHERE id = @id AND "lockedAt" = @lease""",
            new { id = job.Id, lease, now }, scope.Transaction, cancellationToken: ct));
        if (held == 0) throw new ErasureLeaseLostException(job.Id);

        // A partitioned table (its key includes the partition column) takes
        // the batch's ids as one array, worked out first: each partition is
        // then probed through its primary key. Matched as a row-value IN, the
        // planner hashed the batch and read every row of every partition for
        // a person with many rows, so each batch cost a scan of the whole
        // activity log (Phase 7 load run, 700,000 rows: 365 ms a batch → 56 ms,
        // and no longer growing with everybody else's rows). The predicate is
        // repeated so only this person's rows are touched.
        var rows = sql.Key == "id"
            ? $"id IN (SELECT id FROM {sql.Table} WHERE {sql.Predicate} LIMIT @limit)"
            : $"id = ANY(ARRAY(SELECT id FROM {sql.Table} WHERE {sql.Predicate} LIMIT @limit)) AND {sql.Predicate}";
        var batch = sql.Set is null
            ? $"DELETE FROM {sql.Table} WHERE {rows}"
            : $"UPDATE {sql.Table} SET {sql.Set} WHERE {rows}";

        var changed = await scope.Connection.ExecuteAsync(new CommandDefinition(
            batch, Parameters(job, now, limit), scope.Transaction, cancellationToken: ct));

        if (changed > 0)
        {
            await scope.Connection.ExecuteAsync(new CommandDefinition(
                """UPDATE erasure_steps SET "rowsDone" = "rowsDone" + @changed WHERE "jobId" = @id AND step = @step""",
                new { id = job.Id, step, changed }, scope.Transaction, cancellationToken: ct));
        }

        await scope.CommitAsync(ct);
        return changed;
    }

    public async Task<int> CountRemainingAsync(ErasureJobEntity job, string step, CancellationToken ct = default)
    {
        var sql = Sql[step];
        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT count(*)::int FROM {sql.Table} WHERE {sql.Predicate}",
            Parameters(job, Ids.Now(), 0), cancellationToken: ct));
    }

    private static DynamicParameters Parameters(ErasureJobEntity job, DateTimeOffset now, int limit)
    {
        var p = new DynamicParameters();
        p.Add("userId", job.UserId);
        p.Add("before", job.RequestedAt);
        p.Add("now", now);
        p.Add("limit", limit);
        p.Add("literalActions", LiteralFreeSummaries.Keys.ToArray());
        return p;
    }

    public async Task<IReadOnlyList<string>> FindEmailAsync(string userId, string email, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var found = await conn.QuerySingleAsync<(bool Users, bool Audit, bool Activity, bool Tokens, bool Shelter, bool Requests)>(new CommandDefinition(
            """
            SELECT
              EXISTS (SELECT 1 FROM users WHERE id = @userId AND lower(email) = lower(@email)),
              EXISTS (SELECT 1 FROM admin_audit_log WHERE strpos(lower(summary), lower(@email)) > 0),
              EXISTS (SELECT 1 FROM activity_events
                      WHERE ("actorUserId" = @userId OR "subjectUserId" = @userId)
                        AND (strpos(lower(summary), lower(@email)) > 0 OR strpos(lower(metadata::text), lower(@email)) > 0)),
              EXISTS (SELECT 1 FROM verification_tokens WHERE lower(identifier) = lower(@email)),
              EXISTS (SELECT 1 FROM shelter_profiles WHERE "userId" = @userId AND lower(email) = lower(@email)),
              EXISTS (SELECT 1 FROM privacy_requests WHERE lower("contactEmail") = lower(@email))
            """, new { userId, email }, cancellationToken: ct));

        var places = new List<string>();
        if (found.Users) places.Add("users.email");
        if (found.Audit) places.Add("admin_audit_log.summary");
        if (found.Activity) places.Add("activity_events");
        if (found.Tokens) places.Add("verification_tokens.identifier");
        if (found.Shelter) places.Add("shelter_profiles.email");
        if (found.Requests) places.Add("privacy_requests.contactEmail");
        return places;
    }

    public async Task MarkStepDoneAsync(string jobId, string step, DateTimeOffset at, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """UPDATE erasure_steps SET status = @done, "doneAt" = @at, "lastError" = NULL WHERE "jobId" = @jobId AND step = @step""",
            new { jobId, step, at, done = ErasureStepStatuses.Done }, cancellationToken: ct));
    }

    public async Task RecordStepFailureAsync(string jobId, string step, string error, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """UPDATE erasure_steps SET attempts = attempts + 1, "lastError" = @error WHERE "jobId" = @jobId AND step = @step""",
            new { jobId, step, error }, cancellationToken: ct));
    }

    public async Task FinishAttemptAsync(
        string jobId, string status, DateTimeOffset nextAttemptAt, string? error, DateTimeOffset? completedAt,
        ITransactionScope? scope = null, CancellationToken ct = default)
    {
        await using var session = await DbSession.OpenAsync(db, scope, ct);
        await session.Connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE erasure_jobs
            SET status = @status, "nextAttemptAt" = @nextAttemptAt, "lastError" = @error,
                "completedAt" = @completedAt, "lockedAt" = NULL
            WHERE id = @jobId
            """, new { jobId, status, nextAttemptAt, error, completedAt }, session.Transaction, cancellationToken: ct));
    }

    public async Task<string?> GetProviderCustomerAsync(string userId, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
            """SELECT "stripeCustomerId" FROM users WHERE id = @userId""", new { userId }, cancellationToken: ct));
    }

    public async Task ClearProviderCustomerAsync(string userId, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """UPDATE users SET "stripeCustomerId" = NULL WHERE id = @userId""", new { userId }, cancellationToken: ct));
    }

    public async Task ClearNotifyEmailAsync(string jobId, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            """UPDATE erasure_jobs SET "notifyEmail" = NULL WHERE id = @jobId""", new { jobId }, cancellationToken: ct));
    }

    public async Task<bool> HasFinanceRecordsAsync(string userId, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
            """
            SELECT EXISTS (SELECT 1 FROM orders WHERE "userId" = @userId)
                OR EXISTS (SELECT 1 FROM payments WHERE "userId" = @userId)
                OR EXISTS (SELECT 1 FROM subscriptions WHERE "userId" = @userId)
            """, new { userId }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<string>> FindReturnedAsync(IReadOnlyList<string> userIds, CancellationToken ct = default)
    {
        if (userIds.Count == 0) return [];
        await using var conn = await db.OpenConnectionAsync(ct);
        var ids = await conn.QueryAsync<string>(new CommandDefinition(
            """
            SELECT u.id FROM users u
            WHERE u.id = ANY(@userIds) AND u.status <> @deleted
              AND NOT EXISTS (SELECT 1 FROM erasure_jobs j WHERE j."userId" = u.id AND j.status = ANY(@open))
            ORDER BY u.id
            """,
            new { userIds = userIds.ToArray(), deleted = AccountStatus.Deleted, open = ErasureJobStatuses.Open },
            cancellationToken: ct));
        return ids.AsList();
    }
}
