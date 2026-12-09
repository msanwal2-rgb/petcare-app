using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;
using Leash.Core.Validation;

namespace Leash.Core.Services;

/// <summary>
/// Bookings. See <see cref="IBookingService"/> for the contract; the two tables
/// below are the whole of the lifecycle.
/// </summary>
public sealed class BookingService(
    IBookingRepository bookings,
    ICaretakerRepository caretakers,
    IAccessService access,
    IReputationService reputation,
    INotifier notifier,
    IEntitlementService entitlements,
    IUserRepository users,
    IActivityLog activity,
    IReviewRepository reviews,
    IUnitOfWork unitOfWork) : IBookingService
{
    /// <summary>
    /// What may follow what (REQUIREMENTS.md §11.1).
    ///
    /// <c>completed</c>, <c>declined</c> and <c>cancelled</c> are terminal —
    /// they map to empty, which is what makes "revive a declined booking"
    /// impossible without a special case for it.
    /// </summary>
    private static readonly Dictionary<string, string[]> Transitions = new()
    {
        [BookingStatuses.Requested] =
            [BookingStatuses.Accepted, BookingStatuses.Declined, BookingStatuses.Cancelled],
        [BookingStatuses.Accepted] =
            [BookingStatuses.InProgress, BookingStatuses.Cancelled],
        [BookingStatuses.InProgress] =
            [BookingStatuses.Completed, BookingStatuses.Cancelled],
        [BookingStatuses.Completed] = [],
        [BookingStatuses.Declined] = [],
        [BookingStatuses.Cancelled] = [],
    };

    /// <summary>
    /// Who may drive each transition (REQUIREMENTS.md §11.1, C8).
    ///
    /// Answering a request is the whole of what a caretaker does, so
    /// <c>accepted</c> and <c>declined</c> are theirs. So are
    /// <c>in_progress</c> and <c>completed</c>: they are the one who knows
    /// whether the dog was actually walked. Either side may cancel.
    ///
    /// <c>requested</c> maps to nobody, because it is not a transition — it is
    /// where a booking starts.
    /// </summary>
    private static readonly Dictionary<string, BookingActor[]> ActorAllowed = new()
    {
        [BookingStatuses.Requested] = [],
        [BookingStatuses.Accepted] = [BookingActor.Caretaker],
        [BookingStatuses.Declined] = [BookingActor.Caretaker],
        [BookingStatuses.InProgress] = [BookingActor.Caretaker],
        [BookingStatuses.Completed] = [BookingActor.Caretaker],
        [BookingStatuses.Cancelled] = [BookingActor.Owner, BookingActor.Caretaker],
    };

    public async Task<(BookingDto? Booking, BookingFailure? Failure)> GetAsync(
        string callerId, string bookingId, CancellationToken ct = default)
    {
        // M2's predicate, finally with a caller. It resolves the caretaker
        // profile to its user, which is the step that makes "is this my
        // booking?" answerable at all.
        if (!await access.IsBookingParticipantAsync(callerId, bookingId, ct: ct))
            return (null, BookingFailure.NotParticipant);

        var booking = await bookings.GetByIdAsync(bookingId, ct: ct);
        if (booking is null) return (null, BookingFailure.NotFound);

        // The caretaker reading a guest's booking (STATUS §3-G): a guest cannot
        // read messages, so this is how to reach them.
        // The participant check above means: the owner, or else the caretaker —
        // the same order ActorFor resolves a write in.
        var side = booking.OwnerId == callerId ? BookingActor.Owner : BookingActor.Caretaker;
        var dto = (await WithActionsAsync(callerId, side, [booking], ct: ct))[0];
        if (booking.OwnerId != callerId && await GuestContactAsync(booking.OwnerId, ct) is { } contact)
            dto = dto with { GuestContact = contact };

        return (dto, null);
    }

    /// <summary>
    /// The rule a status move answers to — used by the move itself and by
    /// <see cref="ActionsFor"/>, so a button and the write cannot disagree.
    /// Legality first, then authority (see <see cref="UpdateStatusAsync"/>).
    /// </summary>
    private static BookingFailure? CheckMove(string from, string to, BookingActor actor)
    {
        if (!Transitions.TryGetValue(from, out var allowed) || !allowed.Contains(to))
            return BookingFailure.InvalidTransition;

        return ActorAllowed[to].Contains(actor) ? null : BookingFailure.WrongActor;
    }

    /// <summary>
    /// What <paramref name="side"/> may do to <paramref name="booking"/> now
    /// (VALIDATION_PLAN.md V3), by the rules the writes use. A move to the
    /// status it already has is a harmless no-op for the write, but nothing to
    /// offer as a button, so it reads as not allowed.
    /// </summary>
    public static BookingActionsDto ActionsFor(
        BookingEntity booking, BookingActor side, DateTimeOffset now, bool reviewed)
    {
        ActionState Move(string to) =>
            booking.Status == to
                ? ActionState.No(ConflictCode.InvalidTransition)
                : CheckMove(booking.Status, to, side) switch
                {
                    null => ActionState.Yes,
                    BookingFailure.InvalidTransition => ActionState.No(ConflictCode.InvalidTransition),
                    _ => ActionState.NotPermitted,
                };

        // ReviewService.CreateAsync: completed first, then once per author.
        // Both sides review a booking.
        var review = booking.Status != BookingStatuses.Completed ? ActionState.No(ConflictCode.NotCompleted)
            : reviewed ? ActionState.No(ConflictCode.AlreadyReviewed)
            : ActionState.Yes;

        return new BookingActionsDto(
            Accept: Move(BookingStatuses.Accepted),
            Decline: Move(BookingStatuses.Declined),
            Start: Move(BookingStatuses.InProgress),
            Complete: Move(BookingStatuses.Completed),
            Cancel: ActionState.Cancel(Move(BookingStatuses.Cancelled), booking.StartDateTime, now),
            Review: review);
    }

    /// <summary>
    /// Bookings as <paramref name="side"/> sees them, each with its actions.
    /// One query for the whole page finds which ones the caller has reviewed.
    /// </summary>
    private async Task<BookingDto[]> WithActionsAsync(
        string callerId, BookingActor side, IReadOnlyList<BookingEntity> rows,
        ITransactionScope? scope = null, CancellationToken ct = default)
    {
        var completed = rows.Where(b => b.Status == BookingStatuses.Completed).Select(b => b.Id).ToArray();
        var reviewed = await reviews.ListReviewedSubjectsAsync(callerId, ReviewKinds.Booking, completed, scope, ct);
        var now = Ids.Now();

        return [.. rows.Select(b => b.ToDto() with { Actions = ActionsFor(b, side, now, reviewed.Contains(b.Id)) })];
    }

    private async Task<GuestContactDto?> GuestContactAsync(string ownerId, CancellationToken ct)
    {
        var owner = await users.GetByIdAsync(ownerId, ct: ct);
        return owner is not null && AccountStatus.IsUnclaimed(owner.Status)
            ? new GuestContactDto(owner.Name, owner.Email, owner.Phone)
            : null;
    }

    public async Task<BookingPage> ListMineAsync(
        string callerId, string? cursor, int limit, CancellationToken ct = default)
    {
        var (rows, next) = await bookings.ListByOwnerAsync(callerId, cursor, limit, ct: ct);
        return new BookingPage(await WithActionsAsync(callerId, BookingActor.Owner, rows, ct: ct), next);
    }

    public async Task<BookingPage?> ListForCaretakerAsync(
        string callerId, string caretakerId, string? cursor, int limit,
        CancellationToken ct = default)
    {
        // A caretaker's queue is theirs. Without this an owner could read every
        // booking any caretaker holds, which is the whole marketplace's
        // schedule.
        if (!await access.OwnsCaretakerProfileAsync(callerId, caretakerId, ct: ct))
            return null;

        var (rows, next) = await bookings.ListByCaretakerAsync(
            caretakerId, cursor, limit, ct: ct);

        return new BookingPage(await WithActionsAsync(callerId, BookingActor.Caretaker, rows, ct: ct), next);
    }

    public async Task<BookingPage> ListMyScheduleAsync(
        string callerId, ScheduleWindow window, string? cursor, int limit,
        CancellationToken ct = default)
    {
        var (rows, next) = await bookings.ListByOwnerInWindowAsync(
            callerId, window, cursor, limit, ct: ct);
        return new BookingPage(await WithActionsAsync(callerId, BookingActor.Owner, rows, ct: ct), next);
    }

    public async Task<BookingPage?> ListCaretakerScheduleAsync(
        string callerId, string caretakerId, ScheduleWindow window, string? cursor, int limit,
        CancellationToken ct = default)
    {
        // The same gate as the queue: this is the same schedule, by date.
        if (!await access.OwnsCaretakerProfileAsync(callerId, caretakerId, ct: ct))
            return null;

        var (rows, next) = await bookings.ListByCaretakerInWindowAsync(
            caretakerId, window, cursor, limit, ct: ct);
        return new BookingPage(await WithActionsAsync(callerId, BookingActor.Caretaker, rows, ct: ct), next);
    }

    /// <summary>
    /// Request a booking.
    ///
    /// The price is computed here, from the caretaker's own rate card, and the
    /// request body has no price field to ignore (REQUIREMENTS.md C5). The
    /// running total the booking form shows is an estimate for the customer; if
    /// the two disagree, the rate card is right.
    ///
    /// Every pet on the request is checked against the caller. A booking is how
    /// a caretaker gets to read a pet — <c>CanViewPet</c> grants on exactly this
    /// row — so an unchecked <c>petIds</c> would let anyone hand any animal's
    /// file to any caretaker by naming it in a booking.
    /// </summary>
    public async Task<(BookingDto? Booking, BookingFailure? Failure)> CreateAsync(
        string callerId, CreateBookingRequest input, CancellationToken ct = default)
    {
        await using var scope = await unitOfWork.BeginAsync(ct);

        var result = await CreateInAsync(callerId, input, scope, ct);
        if (result.Failure is null) await scope.CommitAsync(ct);
        return result;
    }

    /// <summary>
    /// Every rule of <see cref="CreateAsync"/>, inside the caller's transaction
    /// and without committing it — so a guest booking (STATUS §3-G) writes its
    /// user, its pet and this booking as one, by exactly these rules. Disposing
    /// the scope after a failure leaves nothing behind.
    /// </summary>
    public async Task<(BookingDto? Booking, BookingFailure? Failure)> CreateInAsync(
        string callerId, CreateBookingRequest input, ITransactionScope scope, CancellationToken ct = default,
        GuestOrigin? guest = null)
    {
        if (input.EndDateTime <= input.StartDateTime)
            return (null, BookingFailure.BadDates);

        // REQUIREMENTS.md C13: a Leash Plus member may ask two hours out,
        // everybody else a day. Read from the database, never the request.
        var member = await entitlements.HasEntitlementAsync(callerId, Entitlements.PriorityBooking, ct: ct);
        if (!LeadTime.IsMet(input.StartDateTime, Ids.Now(), member))
            return (null, BookingFailure.LeadTime);

        foreach (var petId in input.PetIds)
        {
            if (!await access.OwnsPetAsync(callerId, petId, scope, ct))
                return (null, BookingFailure.NotYourPet);
        }

        var (refused, caretaker, rate) = await ProviderRulesAsync(input, scope, ct);
        if (refused is not null || caretaker is null || rate is null)
            return (null, refused ?? BookingFailure.CaretakerNotFound);

        var booking = new BookingEntity
        {
            Id = Ids.New("b"),
            OwnerId = callerId,
            CaretakerId = input.CaretakerId,
            PetIds = input.PetIds,
            ServiceType = input.ServiceType,
            StartDateTime = input.StartDateTime,
            EndDateTime = input.EndDateTime,
            Notes = input.Notes ?? "",
            Status = BookingStatuses.Requested,
            CreatedAt = Ids.Now(),
            PriceTotalCents = PriceBooking(
                rate.RateCents, rate.Unit, input.StartDateTime, input.EndDateTime),
        };

        var created = await bookings.CreateAsync(booking, scope, ct);

        // A new request is one more thing left unanswered until they reply.
        await reputation.RefreshCaretakerResponseRateAsync(created.CaretakerId, scope, ct);

        // The request, as the owner's or the guest's. Never the notes: they
        // are the owner's words to the caretaker.
        await activity.RecordAsync(new ActivityEntry(
            guest is null ? ActivityActions.BookingRequested : ActivityActions.GuestBookingRequested,
            guest is null ? ActivityActor.Owner(callerId) : ActivityActor.Guest(callerId),
            "booking", created.Id,
            $"{{actor}} requested a {ActivityText.Words(created.ServiceType)} booking with {{subject}}",
            caretaker.UserId,
            new
            {
                serviceType = created.ServiceType, priceCents = created.PriceTotalCents, pets = created.PetIds.Length,
                start = created.StartDateTime, end = created.EndDateTime, newAccount = guest?.NewAccount,
            }), scope, ct);

        // A guest has no account to act from, so their confirmation carries no actions.
        return (guest is null
            ? created.ToDto() with { Actions = ActionsFor(created, BookingActor.Owner, Ids.Now(), reviewed: false) }
            : created.ToDto(), null);
    }

    /// <summary>
    /// The rules about the caretaker rather than the customer: they exist and
    /// take work, offer the service at a price, and published the hours. Shared
    /// by <see cref="CreateInAsync"/> and <see cref="CheckForGuestAsync"/>.
    /// </summary>
    private async Task<(BookingFailure? Failure, CaretakerProfileEntity? Caretaker, PricingEntryEntity? Rate)>
        ProviderRulesAsync(CreateBookingRequest input, ITransactionScope? scope, CancellationToken ct)
    {
        // A caretaker whose account is being deleted takes no new work (GDPR_PLAN.md Phase 3).
        var caretaker = await caretakers.GetByIdAsync(input.CaretakerId, scope, ct);
        if (caretaker is null
            || await users.GetByIdAsync(caretaker.UserId, scope, ct) is not { } caretakerUser
            || AccountStatus.IsGone(caretakerUser.Status))
            return (BookingFailure.CaretakerNotFound, null, null);

        var rate = await caretakers.GetPricingForServiceAsync(
            input.CaretakerId, input.ServiceType, scope, ct);

        // Both halves matter: a rate card line without the service listed is a
        // leftover, and a listed service without a rate has no honest price.
        if (rate is null || !caretaker.ServicesOffered.Contains(input.ServiceType))
            return (BookingFailure.ServiceNotOffered, null, null);

        // STATUS §3-G: the drop-off and the pick-up must fall in hours the
        // caretaker published. The form only offers those, but the form is a
        // courtesy; this is the rule.
        var calendar = await caretakers.ListAvailabilityAsync(input.CaretakerId, scope, ct);
        if (!PublishedHours.CoversStay(
                calendar.Select(d => d.ToDto()), input.StartDateTime, input.EndDateTime,
                input.UtcOffsetMinutes ?? 0))
            return (BookingFailure.NotAvailable, null, null);

        return (null, caretaker, rate);
    }

    /// <summary>
    /// Every rule of <see cref="CreateAsync"/>, saving nothing
    /// (VALIDATION_PLAN.md V4): the booking is written inside a transaction
    /// that is never committed, so the answer is the write's own.
    /// </summary>
    public async Task<BookingFailure?> CheckAsync(
        string callerId, CreateBookingRequest input, CancellationToken ct = default)
    {
        await using var scope = await unitOfWork.BeginAsync(ct);
        var (_, failure) = await CreateInAsync(callerId, input, scope, ct);
        return failure;   // disposed uncommitted: nothing is kept
    }

    /// <summary>
    /// The booking rules a guest booking would meet, before there is a guest
    /// (VALIDATION_PLAN.md V4): the dates, the standard lead time — a guest is
    /// never a member — and <see cref="ProviderRulesAsync"/>. Nothing about
    /// the account, so this cannot be used to ask whether an email is taken.
    /// </summary>
    public async Task<BookingFailure?> CheckForGuestAsync(
        CreateBookingRequest input, CancellationToken ct = default)
    {
        if (input.EndDateTime <= input.StartDateTime) return BookingFailure.BadDates;
        if (!LeadTime.IsMet(input.StartDateTime, Ids.Now(), member: false)) return BookingFailure.LeadTime;

        var (failure, _, _) = await ProviderRulesAsync(input, null, ct);
        return failure;
    }

    /// <summary>
    /// Move a booking.
    ///
    /// Legality first, then authority — and the order is deliberate. An illegal
    /// move reports as illegal even when the caller would have been entitled to
    /// a legal one, because "you cannot revive a cancelled booking" is more
    /// useful than "you are not allowed to accept", and because the alternative
    /// leaks the current status to someone probing with the wrong verb.
    ///
    /// A no-op (same status in, same status out) is allowed and changes nothing
    /// — a double-tapped Accept button is not an error.
    /// </summary>
    public async Task<(BookingDto? Booking, BookingFailure? Failure)> UpdateStatusAsync(
        string callerId, string bookingId, string status, CancellationToken ct = default)
    {
        await using var scope = await unitOfWork.BeginAsync(ct);

        var booking = await bookings.GetByIdAsync(bookingId, scope, ct);
        if (booking is null) return (null, BookingFailure.NotFound);

        var actor = await ActorFor(callerId, booking, scope, ct);
        if (actor is null) return (null, BookingFailure.NotParticipant);

        var from = booking.Status;
        if (from == status) return ((await WithActionsAsync(callerId, actor.Value, [booking], scope, ct))[0], null);

        if (CheckMove(from, status, actor.Value) is { } refused) return (null, refused);

        var updated = await bookings.UpdateStatusAsync(bookingId, status, scope, ct);
        if (updated is null) return (null, BookingFailure.NotFound);

        await RecordMoveAsync(callerId, actor.Value, updated, from, status, scope, ct);

        await reputation.RefreshCaretakerResponseRateAsync(updated.CaretakerId, scope, ct);

        // The owner is the one waiting on an answer, so they are the one told —
        // in this transaction, so the bell and the acceptance commit together.
        if (Notices.ForBooking(updated.Id, status) is { } notice)
            await notifier.NotifyAsync(updated.OwnerId, notice, scope, ct);

        await scope.CommitAsync(ct);
        return ((await WithActionsAsync(callerId, actor.Value, [updated], ct: ct))[0], null);
    }

    /// <summary>
    /// One status move, as the side that made it, done to the other side.
    /// In the move's transaction, beside the notice.
    /// </summary>
    private async Task RecordMoveAsync(
        string callerId, BookingActor side, BookingEntity booking, string from, string to,
        ITransactionScope scope, CancellationToken ct)
    {
        var (action, summary) = to switch
        {
            BookingStatuses.Accepted => (ActivityActions.BookingAccepted, "{actor} accepted {subject}'s booking"),
            BookingStatuses.Declined => (ActivityActions.BookingDeclined, "{actor} declined {subject}'s booking"),
            BookingStatuses.InProgress => (ActivityActions.BookingStarted, "{actor} started {subject}'s booking"),
            BookingStatuses.Completed => (ActivityActions.BookingCompleted, "{actor} completed {subject}'s booking"),
            _ => (ActivityActions.BookingCancelled, "{actor} cancelled the booking with {subject}"),
        };

        string? subject;
        ActivityActor actor;
        if (side == BookingActor.Owner)
        {
            actor = ActivityActor.Owner(callerId);
            subject = (await caretakers.GetByIdAsync(booking.CaretakerId, scope, ct))?.UserId;
        }
        else
        {
            actor = ActivityActor.Caretaker(callerId);
            subject = booking.OwnerId;
        }

        await activity.RecordAsync(new ActivityEntry(
            action, actor, "booking", booking.Id, summary, subject,
            new { from, to, priceCents = booking.PriceTotalCents }), scope, ct);
    }

    /// <summary>
    /// Which side of this booking the caller is on, or null if neither.
    ///
    /// The caretaker side is a profile id, so it resolves through the profile to
    /// its user — comparing <c>callerId</c> to <c>booking.CaretakerId</c>
    /// directly would answer "no" to every caretaker who ever lived.
    /// </summary>
    private async Task<BookingActor?> ActorFor(
        string callerId, BookingEntity booking, ITransactionScope scope, CancellationToken ct)
    {
        if (booking.OwnerId == callerId) return BookingActor.Owner;

        return await access.OwnsCaretakerProfileAsync(callerId, booking.CaretakerId, scope, ct)
            ? BookingActor.Caretaker
            : null;
    }

    /// <summary>
    /// What a booking costs, in integer cents, from the rate card and the
    /// duration.
    ///
    /// Hours round to the nearest, days round <b>up</b> — a stay that runs into
    /// a fourth day occupies a fourth day, whatever the clock says. Both floor
    /// at one unit, so a fifteen-minute walk is charged as the hour it takes up
    /// on a caretaker's calendar rather than as a quarter of one.
    ///
    /// All integer arithmetic. The reference multiplied a float rate by a count
    /// and rounded afterwards, which is how <c>$210.00000000000003</c> reaches a
    /// receipt; there is nothing to round here because cents times a whole
    /// number is cents.
    /// </summary>
    public static int PriceBooking(
        int rateCents, string unit, DateTimeOffset start, DateTimeOffset end)
    {
        var span = end - start;

        var units = unit == PricingUnits.Day
            ? Math.Max(1, (int)Math.Ceiling(span.TotalDays))
            : Math.Max(1, (int)Math.Round(span.TotalHours, MidpointRounding.AwayFromZero));

        return rateCents * units;
    }
}
