using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Services;
using Leash.Core.Services.Interfaces;
using Leash.Core.Validation;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// VALIDATION_PLAN.md phase 2: <c>actions</c> on bookings, appointments,
/// orders, adoption applications and pets (V3), and check-without-saving (V4).
///
/// The tables are the point. For every status and both sides, each action's
/// <c>allowed</c> must equal "the write succeeds and changes something", and a
/// refusal's <c>reason.code</c> must be the code the write gives — so an app
/// that shows exactly the allowed buttons never meets a refusal it could have
/// predicted. Rules about <i>other</i> records (a rival approval, the listing
/// taken) are the write's alone, so those cases set the other records up out
/// of the way.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class ActionsContractTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string Owner = "u1";          // Maya: owns p1 (dog, with history)
    private const string CaretakerUser = "u7";  // caretaker profile c1
    private const string VetUser = "u17";       // vet profile v1
    private const string Apa = "u24";           // shelter sh1: lists al1 (Marlow, p13, $50)
    private const string HillCountry = "u25";   // shelter sh2: aa3 approved for u4, $150
    private const string DemoPassword = "leashdemo123";
    private const string MayaEmail = "maya.chen@example.com";

    private CoreHost _core = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        await Calendars.OpenCaretakerAsync(db.ConnectionString, "c1");
        await Calendars.OpenVetAsync(db.ConnectionString, "v1");
        _core = new CoreHost(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _core.DisposeAsync();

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

    private static readonly HashSet<string> Published =
        [.. ConflictCode.All.Select(c => c.Value), .. ActionCodes.All];

    /// <summary>A refused action names a code the write gives, and one that /config publishes.</summary>
    private static void AssertRefused(ActionState state, string code, string because)
    {
        Assert.False(state.Allowed, because);
        Assert.Equal(code, state.Reason?.Code);
        Assert.Contains(code, Published);
    }

    public static TheoryData<string> BookingStatusData =>
    [
        BookingStatuses.Requested, BookingStatuses.Accepted, BookingStatuses.InProgress,
        BookingStatuses.Completed, BookingStatuses.Declined, BookingStatuses.Cancelled,
    ];

    public static TheoryData<string> AppointmentStatusData =>
    [
        AppointmentStatuses.Requested, AppointmentStatuses.Confirmed, AppointmentStatuses.InProgress,
        AppointmentStatuses.Completed, AppointmentStatuses.Declined, AppointmentStatuses.Cancelled,
    ];

    public static TheoryData<string> ApplicationStatusData =>
    [
        ApplicationStatuses.Submitted, ApplicationStatuses.UnderReview, ApplicationStatuses.Approved,
        ApplicationStatuses.Rejected, ApplicationStatuses.Withdrawn, ApplicationStatuses.Completed,
    ];

    // ── Bookings ─────────────────────────────────────────────────────────

    private async Task<string> NewBookingAsync(string status, double startsInHours = 72)
    {
        var start = DateTimeOffset.UtcNow.AddDays(3);
        var (booking, failure) = await _core.Get<IBookingService>().CreateAsync(Owner, new CreateBookingRequest(
            "c1", ["p1"], ServiceTypes.Walking, start, start.AddHours(1), "Actions test"));
        Assert.Null(failure);

        await Exec("""
            UPDATE bookings SET status = @status,
                "startDateTime" = now() + make_interval(secs => @secs),
                "endDateTime" = now() + make_interval(secs => @secs + 3600)
            WHERE id = @id
            """, new { id = booking!.Id, status, secs = startsInHours * 3600 });
        return booking.Id;
    }

    private static readonly (string Name, string To, Func<BookingActionsDto, ActionState> Pick)[] BookingMoves =
    [
        ("accept", BookingStatuses.Accepted, a => a.Accept),
        ("decline", BookingStatuses.Declined, a => a.Decline),
        ("start", BookingStatuses.InProgress, a => a.Start),
        ("complete", BookingStatuses.Completed, a => a.Complete),
        ("cancel", BookingStatuses.Cancelled, a => a.Cancel),
    ];

    [Theory]
    [MemberData(nameof(BookingStatusData))]
    public async Task A_booking_action_is_allowed_exactly_when_the_move_succeeds(string status)
    {
        var bookings = _core.Get<IBookingService>();

        foreach (var caller in new[] { Owner, CaretakerUser })
        foreach (var (name, to, pick) in BookingMoves)
        {
            var id = await NewBookingAsync(status);
            var (read, _) = await bookings.GetAsync(caller, id);
            var state = pick(read!.Actions!);

            var (_, failure) = await bookings.UpdateStatusAsync(caller, id, to);
            var because = $"{caller} {name} from {status}";

            if (failure is null && status != to) { Assert.True(state.Allowed, because); continue; }

            AssertRefused(state, failure == BookingFailure.WrongActor ? ActionCodes.NotPermitted
                : ConflictCode.InvalidTransition.Value, because);
        }
    }

    [Fact]
    public async Task A_booking_is_reviewable_both_ways_once_completed_and_once_each()
    {
        var bookings = _core.Get<IBookingService>();
        var reviews = _core.Get<IReviewService>();

        var open = await NewBookingAsync(BookingStatuses.Accepted);
        AssertRefused((await bookings.GetAsync(Owner, open)).Booking!.Actions!.Review, "not_completed", "accepted");
        Assert.Equal(ReviewFailure.NotCompleted,
            (await reviews.CreateAsync(Owner, open, new CreateReviewRequest(CaretakerUser, 5, null))).Failure);

        var done = await NewBookingAsync(BookingStatuses.Completed);
        Assert.True((await bookings.GetAsync(Owner, done)).Booking!.Actions!.Review.Allowed);
        Assert.True((await bookings.GetAsync(CaretakerUser, done)).Booking!.Actions!.Review.Allowed);

        Assert.Null((await reviews.CreateAsync(Owner, done, new CreateReviewRequest(CaretakerUser, 5, null))).Failure);

        AssertRefused((await bookings.GetAsync(Owner, done)).Booking!.Actions!.Review, "already_reviewed", "reviewed");
        Assert.True((await bookings.GetAsync(CaretakerUser, done)).Booking!.Actions!.Review.Allowed);

        // The lists say the same, from one query for the page.
        var mine = await bookings.ListMineAsync(Owner, null, 100);
        AssertRefused(mine.Items.Single(b => b.Id == done).Actions!.Review, "already_reviewed", "listed");
        var queue = await bookings.ListForCaretakerAsync(CaretakerUser, "c1", null, 100);
        Assert.True(queue!.Items.Single(b => b.Id == done).Actions!.Review.Allowed);
    }

    [Fact]
    public async Task Cancelling_inside_twelve_hours_carries_the_late_warning_and_stays_allowed()
    {
        var bookings = _core.Get<IBookingService>();

        var early = await NewBookingAsync(BookingStatuses.Accepted, startsInHours: 13);
        var cancel = (await bookings.GetAsync(Owner, early)).Booking!.Actions!.Cancel;
        Assert.True(cancel.Allowed);
        Assert.Null(cancel.Warning);

        var late = await NewBookingAsync(BookingStatuses.Accepted, startsInHours: 11);
        foreach (var caller in new[] { Owner, CaretakerUser })
        {
            cancel = (await bookings.GetAsync(caller, late)).Booking!.Actions!.Cancel;
            Assert.True(cancel.Allowed);
            Assert.Equal(new ActionWarning(ActionCodes.LateCancellation, LateCancellation.WarningHours), cancel.Warning);
        }

        // Started already is later still.
        var started = await NewBookingAsync(BookingStatuses.InProgress, startsInHours: -1);
        Assert.NotNull((await bookings.GetAsync(Owner, started)).Booking!.Actions!.Cancel.Warning);

        // Nothing to warn about when there is nothing to cancel.
        var finished = await NewBookingAsync(BookingStatuses.Completed, startsInHours: -1);
        Assert.Null((await bookings.GetAsync(Owner, finished)).Booking!.Actions!.Cancel.Warning);

        // A warning, not a rule: the cancellation goes through.
        Assert.Null((await bookings.UpdateStatusAsync(Owner, late, BookingStatuses.Cancelled)).Failure);
    }

    [Fact]
    public async Task A_status_move_answers_with_the_actions_that_follow_it()
    {
        var bookings = _core.Get<IBookingService>();
        var id = await NewBookingAsync(BookingStatuses.Requested);

        var (accepted, _) = await bookings.UpdateStatusAsync(CaretakerUser, id, BookingStatuses.Accepted);

        Assert.False(accepted!.Actions!.Accept.Allowed);
        Assert.True(accepted.Actions.Start.Allowed);
        Assert.True(accepted.Actions.Cancel.Allowed);
    }

    // ── Appointments ─────────────────────────────────────────────────────

    private async Task<string> NewAppointmentAsync(string status, double startsInHours = 72)
    {
        var start = Calendars.DaysAhead(3, hour: 10);
        var (appointment, failure) = await _core.Get<IAppointmentService>().CreateAsync(Owner, new CreateAppointmentRequest(
            "v1", "p1", ConsultModes.InClinic, "Actions test", [], start, start.AddMinutes(30), ""));
        Assert.Null(failure);

        await Exec("""
            UPDATE vet_appointments SET status = @status,
                "startDateTime" = now() + make_interval(secs => @secs),
                "endDateTime" = now() + make_interval(secs => @secs + 1800)
            WHERE id = @id
            """, new { id = appointment!.Id, status, secs = startsInHours * 3600 });
        return appointment.Id;
    }

    private static readonly (string Name, string To, Func<AppointmentActionsDto, ActionState> Pick)[] AppointmentMoves =
    [
        ("confirm", AppointmentStatuses.Confirmed, a => a.Confirm),
        ("decline", AppointmentStatuses.Declined, a => a.Decline),
        ("start", AppointmentStatuses.InProgress, a => a.Start),
        ("complete", AppointmentStatuses.Completed, a => a.Complete),
        ("cancel", AppointmentStatuses.Cancelled, a => a.Cancel),
    ];

    [Theory]
    [MemberData(nameof(AppointmentStatusData))]
    public async Task An_appointment_action_is_allowed_exactly_when_the_write_succeeds(string status)
    {
        var appointments = _core.Get<IAppointmentService>();

        foreach (var caller in new[] { Owner, VetUser })
        {
            foreach (var (name, to, pick) in AppointmentMoves)
            {
                var id = await NewAppointmentAsync(status);
                var state = pick((await appointments.GetAsync(caller, id)).Appointment!.Actions!);

                var (_, failure) = await appointments.UpdateStatusAsync(caller, id, to);
                var because = $"{caller} {name} from {status}";

                if (failure is null && status != to) { Assert.True(state.Allowed, because); continue; }

                AssertRefused(state, failure == AppointmentFailure.WrongActor ? ActionCodes.NotPermitted
                    : ConflictCode.InvalidTransition.Value, because);
            }

            // Reschedule: requested or confirmed, and the clinic's to do.
            var moving = await NewAppointmentAsync(status);
            var reschedule = (await appointments.GetAsync(caller, moving)).Appointment!.Actions!.Reschedule;
            var later = Calendars.DaysAhead(5, hour: 11);
            var (_, refused) = await appointments.RescheduleAsync(caller, moving,
                new RescheduleAppointmentRequest(later, later.AddMinutes(30)));

            if (refused is null) Assert.True(reschedule.Allowed, $"{caller} reschedule from {status}");
            else AssertRefused(reschedule, refused == AppointmentFailure.WrongActor ? ActionCodes.NotPermitted
                : ConflictCode.NotReschedulable.Value, $"{caller} reschedule from {status}");
        }
    }

    [Fact]
    public async Task An_appointment_is_reviewed_by_its_owner_only_and_once()
    {
        var appointments = _core.Get<IAppointmentService>();
        var reviews = _core.Get<IReviewService>();
        var done = await NewAppointmentAsync(AppointmentStatuses.Completed);

        AssertRefused((await appointments.GetAsync(VetUser, done)).Appointment!.Actions!.Review, "not_permitted", "vet");
        Assert.Equal(ReviewFailure.OneDirectionOnly,
            (await reviews.CreateForAppointmentAsync(VetUser, done, new CreateReviewRequest(Owner, 5, null))).Failure);

        Assert.True((await appointments.GetAsync(Owner, done)).Appointment!.Actions!.Review.Allowed);
        Assert.Null((await reviews.CreateForAppointmentAsync(Owner, done, new CreateReviewRequest(VetUser, 5, null))).Failure);
        AssertRefused((await appointments.GetAsync(Owner, done)).Appointment!.Actions!.Review, "already_reviewed", "reviewed");

        var late = await NewAppointmentAsync(AppointmentStatuses.Confirmed, startsInHours: 2);
        Assert.Equal(ActionCodes.LateCancellation,
            (await appointments.GetAsync(VetUser, late)).Appointment!.Actions!.Cancel.Warning?.Code);
    }

    // ── Orders ───────────────────────────────────────────────────────────

    public static TheoryData<string> OrderStatusData =>
    [
        OrderStatuses.PendingPayment, OrderStatuses.Paid, OrderStatuses.Processing, OrderStatuses.Packed,
        OrderStatuses.Shipped, OrderStatuses.OutForDelivery, OrderStatuses.Delivered,
        OrderStatuses.Cancelled, OrderStatuses.Refunded,
    ];

    [Theory]
    [MemberData(nameof(OrderStatusData))]
    public async Task An_order_can_be_cancelled_exactly_when_the_customer_cancel_succeeds(string status)
    {
        var orders = _core.Get<IOrderService>();
        var placed = await orders.CreateAsync(Owner, new CreateOrderRequest(
            [new CartLineInput("prod13", 1)],
            new ShippingAddressDto("Maya Chen", "1204 Grove Street", "Apt 3B", "Austin", "TX", "78704", "US", "(512) 555-0142"),
            null, null));
        var id = placed.Placed!.Order.Id;
        await Exec("UPDATE orders SET status = @status WHERE id = @id", new { id, status });

        var actions = (await orders.GetAsync(Owner, id)).Order!.Actions!;
        var (_, failure) = await orders.CancelAsync(Owner, id);

        if (failure is null) Assert.True(actions.Cancel.Allowed, status);
        else AssertRefused(actions.Cancel, ConflictCode.NotCancellable.Value, status);

        Assert.Equal(status == OrderStatuses.PendingPayment, actions.Pay.Allowed);
    }

    [Fact]
    public async Task Store_operations_read_an_order_without_the_customers_buttons()
    {
        var orders = _core.Get<IOrderService>();
        var mine = (await orders.ListMineAsync(Owner, null, 1)).Items.First();
        Assert.NotNull(mine.Actions);

        var (asOps, _) = await orders.GetAsync("u21", mine.Id);   // u21 is store operations
        Assert.Null(asOps!.Actions);
    }

    // ── Adoption applications ────────────────────────────────────────────

    private static int _application;

    private async Task<string> NewApplicationAsync(string status)
    {
        var id = $"aa_actions_{Interlocked.Increment(ref _application)}";
        await Exec("""
            INSERT INTO adoption_applications (id, "listingId", "shelterId", "petId", "petName",
                "petPhotoUrl", "applicantId", status, "feeCents", "homeType", "createdAt", "updatedAt")
            VALUES (@id, 'al1', 'sh1', 'p13', 'Marlow', '', @applicant, @status, 5000, 'house', now(), now())
            """, new { id, applicant = Owner, status });

        // Approving checks other records — no rival approved, the listing
        // still open. Those are the write's rules, not the action's, so keep
        // them out of the way of this one.
        await Exec("""
            UPDATE adoption_applications SET status = 'rejected'
            WHERE "listingId" = 'al1' AND status = 'approved' AND id <> @id;
            UPDATE adoption_listings SET status = 'available' WHERE id = 'al1';
            """, new { id });
        return id;
    }

    private static readonly (string Name, string To, Func<ApplicationActionsDto, ActionState> Pick)[] ApplicationMoves =
    [
        ("review", ApplicationStatuses.UnderReview, a => a.Review),
        ("approve", ApplicationStatuses.Approved, a => a.Approve),
        ("reject", ApplicationStatuses.Rejected, a => a.Reject),
        ("withdraw", ApplicationStatuses.Withdrawn, a => a.Withdraw),
    ];

    [Theory]
    [MemberData(nameof(ApplicationStatusData))]
    public async Task An_application_action_is_allowed_exactly_when_the_move_succeeds(string status)
    {
        var applications = _core.Get<IAdoptionApplicationService>();

        foreach (var caller in new[] { Owner, Apa })
        foreach (var (name, to, pick) in ApplicationMoves)
        {
            var id = await NewApplicationAsync(status);
            var state = pick((await applications.GetAsync(caller, id)).Application!.Actions!);

            var (_, refusal) = await applications.UpdateStatusAsync(caller, id, to, null);
            var because = $"{caller} {name} from {status}";

            if (refusal is null && status != to) { Assert.True(state.Allowed, because); continue; }

            AssertRefused(state, refusal?.Kind == AdoptionFailure.WrongActor ? ActionCodes.NotPermitted
                : ConflictCode.InvalidTransition.Value, because);
        }
    }

    [Fact]
    public async Task The_fee_is_the_applicants_to_pay_and_completing_waits_for_it()
    {
        var applications = _core.Get<IAdoptionApplicationService>();
        var transfers = _core.Get<IAdoptionTransferService>();

        // aa3: approved, $150, unpaid.
        var asApplicant = (await applications.GetAsync("u4", "aa3")).Application!.Actions!;
        Assert.True(asApplicant.Pay.Allowed);
        AssertRefused(asApplicant.Complete, ActionCodes.NotPermitted, "applicant completes");

        var asShelter = (await applications.GetAsync(HillCountry, "aa3")).Application!.Actions!;
        AssertRefused(asShelter.Pay, ActionCodes.NotPermitted, "shelter pays");
        AssertRefused(asShelter.Complete, ConflictCode.FeeUnpaid.Value, "unpaid");
        Assert.Equal(AdoptionFailure.FeeUnpaid, (await transfers.CompleteAsync(HillCountry, "aa3", force: true)).Refusal!.Kind);

        Assert.Null((await applications.StartPaymentAsync("u4", "aa3")).Refusal);

        AssertRefused((await applications.GetAsync("u4", "aa3")).Application!.Actions!.Pay,
            ConflictCode.AlreadyPaid.Value, "paid");
        Assert.Equal(AdoptionFailure.AlreadyPaid, (await applications.StartPaymentAsync("u4", "aa3")).Refusal!.Kind);

        var (queue, _) = await applications.ListForShelterAsync(HillCountry, null, null, 50);
        Assert.True(queue!.Items.Single(i => i.Application.Id == "aa3").Application.Actions!.Complete.Allowed);
        Assert.True((await applications.GetAsync(HillCountry, "aa3")).Application!.Actions!.Complete.Allowed);
        Assert.Null((await transfers.CompleteAsync(HillCountry, "aa3", force: true)).Refusal);

        // Before approval there is nothing to pay.
        AssertRefused((await applications.GetAsync("u3", "aa1")).Application!.Actions!.Pay,
            ConflictCode.NotApproved.Value, "submitted");
    }

    // ── Pets ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_pet_can_be_deleted_exactly_when_it_has_no_history()
    {
        var pets = _core.Get<IPetService>();

        AssertRefused((await pets.GetAsync(Owner, "p1"))!.Actions!.Delete, ConflictCode.HasHistory.Value, "p1");
        Assert.Equal(PetFailure.HasHistory, await pets.DeleteAsync(Owner, "p1"));

        var created = await pets.CreateAsync(Owner, new PetInputRequest(
            "Pip", "dog", "Beagle", "female", new DateOnly(2024, 1, 1), 20,
            "/photos/photo-1517849845537-4d257902454a.jpg", true, [], [], "", "", new VetContactDto("", "")));
        Assert.True(created.Actions!.Delete.Allowed);
        Assert.True((await pets.ListMineAsync(Owner)).Single(p => p.Id == created.Id).Actions!.Delete.Allowed);
        Assert.Null(await pets.DeleteAsync(Owner, created.Id));

        // A caretaker reading the pet on a booking has nothing to do to it.
        Assert.Null((await pets.GetAsync(CaretakerUser, "p1"))!.Actions);
    }

    // ── Over HTTP: the JSON a client reads, and validate-only ────────────

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static async Task<HttpClient> MayaAsync(LeashApp app)
    {
        var client = app.CreateSessionClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email = MayaEmail, password = DemoPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static HttpRequestMessage ValidateOnly(string url, object body) => new(HttpMethod.Post, url)
    {
        Content = JsonContent.Create(body),
        Headers = { { "X-Leash-Validate-Only", "true" } },
    };

    [Fact]
    public async Task Actions_are_camelCase_objects_with_a_reason_or_warning_only_when_there_is_one()
    {
        await using var app = new LeashApp(db.ConnectionString);
        var maya = await MayaAsync(app);
        var id = await NewBookingAsync(BookingStatuses.Requested, startsInHours: 5);

        var actions = (await JsonOf(await maya.GetAsync($"/api/v1/bookings/{id}"))).GetProperty("actions");

        var accept = actions.GetProperty("accept");
        Assert.False(accept.GetProperty("allowed").GetBoolean());
        Assert.Equal("not_permitted", accept.GetProperty("reason").GetProperty("code").GetString());
        Assert.False(accept.TryGetProperty("warning", out _));

        var cancel = actions.GetProperty("cancel");
        Assert.True(cancel.GetProperty("allowed").GetBoolean());
        Assert.False(cancel.TryGetProperty("reason", out _));
        Assert.Equal("late_cancellation", cancel.GetProperty("warning").GetProperty("code").GetString());
        Assert.Equal(12, cancel.GetProperty("warning").GetProperty("hours").GetInt32());

        // On the list too.
        var listed = (await JsonOf(await maya.GetAsync("/api/v1/bookings?limit=100"))).GetProperty("items")
            .EnumerateArray().Single(b => b.GetProperty("id").GetString() == id);
        Assert.True(listed.GetProperty("actions").GetProperty("cancel").GetProperty("allowed").GetBoolean());
    }

    [Fact]
    public async Task Config_publishes_the_action_codes()
    {
        await using var app = new LeashApp(db.ConnectionString);
        var rules = (await JsonOf(await app.CreateClient().GetAsync("/api/v1/config"))).GetProperty("rules");

        Assert.Equal(["not_permitted", "late_cancellation"],
            rules.GetProperty("actionCodes").EnumerateArray().Select(c => c.GetString()));
    }

    [Fact]
    public async Task Validate_only_checks_a_bodys_shape_and_saves_nothing()
    {
        await using var app = new LeashApp(db.ConnectionString);
        var maya = await MayaAsync(app);
        var before = await One<int>("""SELECT count(*)::int FROM pets WHERE "ownerId" = 'u1'""");

        var pet = new
        {
            name = "Pip", species = "dog", breed = "Beagle", sex = "female", dob = "2024-01-01", weightLbs = 20,
            photoUrl = "/photos/photo-1517849845537-4d257902454a.jpg", vaccinated = true,
            allergies = Array.Empty<string>(), medications = Array.Empty<string>(),
            behaviorNotes = "", feedingInstructions = "", vetContact = new { name = "Dr. Vet", phone = "(555) 000-0000" },
        };

        var ok = await maya.SendAsync(ValidateOnly("/api/v1/pets", pet));
        Assert.True(ok.StatusCode == HttpStatusCode.NoContent, await ok.Content.ReadAsStringAsync());

        var bad = await maya.SendAsync(ValidateOnly("/api/v1/pets", pet with { weightLbs = 900 }));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal("out_of_range", (await JsonOf(bad)).GetProperty("issues")[0].GetProperty("code").GetString());

        Assert.Equal(before, await One<int>("""SELECT count(*)::int FROM pets WHERE "ownerId" = 'u1'"""));

        // A read ignores the header.
        var read = new HttpRequestMessage(HttpMethod.Get, "/api/v1/pets") { Headers = { { "X-Leash-Validate-Only", "true" } } };
        Assert.Equal(HttpStatusCode.OK, (await maya.SendAsync(read)).StatusCode);
    }

    [Fact]
    public async Task Validate_only_runs_a_bookings_database_rules_and_saves_nothing()
    {
        await using var app = new LeashApp(db.ConnectionString);
        var maya = await MayaAsync(app);
        var before = await One<int>("SELECT count(*)::int FROM bookings");

        object Walk(DateTimeOffset start) => new
        {
            caretakerId = "c1", petIds = new[] { "p1" }, serviceType = "walking",
            startDateTime = start, endDateTime = start.AddHours(1), notes = "", utcOffsetMinutes = 0,
        };

        Assert.Equal(HttpStatusCode.NoContent,
            (await maya.SendAsync(ValidateOnly("/api/v1/bookings", Walk(Calendars.DaysAhead(3, 10))))).StatusCode);

        var soon = await maya.SendAsync(ValidateOnly("/api/v1/bookings", Walk(DateTimeOffset.UtcNow.AddHours(3))));
        Assert.Equal(HttpStatusCode.Conflict, soon.StatusCode);
        var body = await JsonOf(soon);
        Assert.Equal("lead_time", body.GetProperty("code").GetString());
        Assert.True(body.TryGetProperty("earliestAt", out _));

        await Calendars.CloseCaretakerAsync(db.ConnectionString, "c1");
        var closed = await maya.SendAsync(ValidateOnly("/api/v1/bookings", Walk(Calendars.DaysAhead(3, 10))));
        Assert.Equal("not_available", (await JsonOf(closed)).GetProperty("code").GetString());

        Assert.Equal(before, await One<int>("SELECT count(*)::int FROM bookings"));
    }

    [Fact]
    public async Task Validate_only_runs_an_appointments_database_rules_and_saves_nothing()
    {
        await using var app = new LeashApp(db.ConnectionString);
        var maya = await MayaAsync(app);
        var before = await One<int>("SELECT count(*)::int FROM vet_appointments");
        var start = Calendars.DaysAhead(3, 10);

        object Visit(string mode) => new
        {
            vetId = "v1", petId = "p1", mode, reason = "Check-up", symptoms = Array.Empty<string>(),
            startDateTime = start, endDateTime = start.AddMinutes(30), notes = "", utcOffsetMinutes = 0,
        };

        Assert.Equal(HttpStatusCode.NoContent,
            (await maya.SendAsync(ValidateOnly("/api/v1/appointments", Visit(ConsultModes.InClinic)))).StatusCode);

        await Exec("""UPDATE vet_profiles SET "consultModes" = '{in_clinic}' WHERE id = 'v1'""");
        var video = await maya.SendAsync(ValidateOnly("/api/v1/appointments", Visit(ConsultModes.Video)));
        Assert.Equal("mode_not_offered", (await JsonOf(video)).GetProperty("code").GetString());

        Assert.Equal(before, await One<int>("SELECT count(*)::int FROM vet_appointments"));
    }

    [Fact]
    public async Task A_guest_check_runs_the_booking_rules_but_never_looks_at_the_account()
    {
        await using var app = new LeashApp(db.ConnectionString);
        var anonymous = app.CreateSessionClient();
        var users = await One<int>("SELECT count(*)::int FROM users");
        var start = Calendars.DaysAhead(3, 10);

        object Body(string email, DateTimeOffset at) => new
        {
            guest = new { name = "Sam Lee", email, phone = "+1 512 555 0100" },
            pet = new { name = "Biscuit", species = "dog", breed = "Beagle", sex = "male", dob = "2021-04-02", weightLbs = 24 },
            booking = new
            {
                caretakerId = "c1", serviceType = "walking",
                startDateTime = at, endDateTime = at.AddHours(1), notes = "", utcOffsetMinutes = 0,
            },
        };

        // Maya has an account. The write would say so; the check does not,
        // or it would answer "is this email registered?" to anyone.
        Assert.Equal(HttpStatusCode.NoContent,
            (await anonymous.SendAsync(ValidateOnly("/api/v1/guest/bookings", Body(MayaEmail, start)))).StatusCode);

        var soon = await anonymous.SendAsync(ValidateOnly("/api/v1/guest/bookings", Body("new@example.com", DateTimeOffset.UtcNow.AddHours(3))));
        Assert.Equal("lead_time", (await JsonOf(soon)).GetProperty("code").GetString());

        var shape = await anonymous.SendAsync(ValidateOnly("/api/v1/guest/bookings", Body("not-an-email", start)));
        Assert.Equal(HttpStatusCode.BadRequest, shape.StatusCode);

        Assert.Equal(users, await One<int>("SELECT count(*)::int FROM users"));
    }
}
