namespace Leash.Core.Privacy;

/// <summary>What kind of work a step does, which decides how the runner treats a failure.</summary>
public enum ErasureStepKind
{
    /// <summary>Changes rows in batches of at most <see cref="ErasurePlan.BatchSize"/>, one transaction each, until none are left.</summary>
    Database,

    /// <summary>Calls a processor. A failure leaves the job <c>pending_external</c> and retries with backoff.</summary>
    External,

    /// <summary>Checks that every earlier step left nothing behind. A failure fails the job.</summary>
    Verify,

    /// <summary>
    /// Writes the account to the deleted-accounts register (Phase 5), outside
    /// the main database. Retried like a Database step: an unreachable register
    /// stops the job before anything is erased, never after.
    /// </summary>
    Register,
}

/// <summary>
/// One step of an erasure. <see cref="Covers"/> names the map locations it
/// carries out: <c>table.column</c>, a whole <c>table</c> (every column whose
/// rule erases it) or an external <c>system</c>. The coverage test holds the
/// plan to the map: every rule that says Delete, Scrub, Blank or Pseudonymize
/// is covered by a step, and no step claims a location the map says to keep.
/// </summary>
public sealed record ErasureStep(string Name, ErasureStepKind Kind, string What, IReadOnlyList<string> Covers);

/// <summary>
/// <b>The erasure plan</b> (GDPR_PLAN.md Phase 3): every step, in the order the
/// runner does them. The SQL of each Database step is in
/// <c>ErasureRepository</c>, keyed by <see cref="ErasureStep.Name"/>.
///
/// <para>The order matters in four places. The account goes on the
/// deleted-accounts register before anything is erased, so no restore can
/// bring back a half-erased person unnoticed. Words the person typed are removed
/// from shared logs <b>before</b> the rows that tell us those words (their
/// pets) are deleted. The <c>users</c> row is scrubbed after everything that
/// finds rows through it. And the payment provider is asked to forget the
/// customer only once everything in Leash is done, so an outage there leaves
/// a job that is honest about what is still owed.</para>
///
/// <para>Every Database step is idempotent by its predicate: it only touches
/// rows that still hold the data (<c>WHERE body &lt;&gt; 'Message deleted'</c>). A
/// re-run after a crash finds less to do, and a finished step finds nothing.</para>
/// </summary>
public static class ErasurePlan
{
    /// <summary>Rows per transaction. Small enough that no lock is held for long on a person with years of history.</summary>
    public const int BatchSize = 1000;

    public const string DeletionRegister = "deletion-register";
    public const string StripeCustomer = "stripe-customer";
    public const string Verify = "verify";
    public const string ConfirmationEmail = "confirmation-email";

    public static readonly IReadOnlyList<ErasureStep> Steps =
    [
        // First: once anything is erased, a restored backup must know to erase it again.
        new(DeletionRegister, ErasureStepKind.Register,
            "The account's id goes on the deleted-accounts register, outside the main database, so a restored backup cannot bring it back",
            []),
        Db("activity-literals",
            "Pet names in the activity log replaced with \"a pet\" on every row the person is in",
            "activity_events.summary"),
        Db("audit-notes",
            "Staff notes and reasons removed from the audit rows about the person, written before the request",
            "admin_audit_log.summary", "admin_audit_log.metadata"),
        Db("messages",
            "Messages the person sent become \"Message deleted\" (D4)",
            "messages.body"),
        Db("reviews-written",
            "The text of reviews the person wrote is removed; the stars stay in the average without an author (D5)",
            "reviews.comment"),
        Db("reviews-received",
            "Reviews about the person as a provider are deleted with their profile",
            "reviews.toUserId"),
        Db("booking-notes",
            "Notes on the person's bookings are emptied; the caretaker keeps the booking",
            "bookings.notes"),
        Db("appointment-notes",
            "Reason, symptoms and notes on the person's appointments are emptied; the vet keeps the appointment",
            "vet_appointments.reason", "vet_appointments.symptoms", "vet_appointments.notes"),
        Db("adoption-answers",
            "The person's adoption answers are erased; the shelter keeps the outcome (D6, U7)",
            "adoption_applications.householdAdults", "adoption_applications.householdChildren",
            "adoption_applications.hasOtherPets", "adoption_applications.otherPetsNotes",
            "adoption_applications.homeType", "adoption_applications.fencedYard", "adoption_applications.ownsHome",
            "adoption_applications.hoursAlonePerDay", "adoption_applications.experience",
            "adoption_applications.message", "adoption_applications.decisionNote"),
        Db("shelter-listings",
            "A shelter's adoption listings are deleted",
            "adoption_listings"),
        Db("medical-records",
            "Health records of the person's pets are deleted (B1: vets keep their legal record in their own systems)",
            "medical_records"),
        Db("pets",
            "The person's pets are deleted",
            "pets"),
        Db("pets-kept-for-appointments",
            "A pet a vet appointment still points at is kept as an empty \"A pet\", so the vet's history keeps its shape",
            "pets"),
        Db("order-instructions",
            "Delivery instructions on the person's orders are emptied; the rest of the order is kept by law (D3)",
            "orders.deliveryInstructions"),
        Db("notifications",
            "The person's notifications, and any email of theirs still queued, are deleted",
            "notifications", "notification_outbox"),
        Db("refresh-tokens",
            "Every session the person had is deleted",
            "refresh_tokens"),
        Db("verification-tokens",
            "Every emailed link the person had is deleted",
            "verification_tokens"),
        Db("caretaker-pricing",
            "A caretaker's prices are deleted",
            "pricing_entries"),
        Db("caretaker-availability",
            "A caretaker's calendar is deleted",
            "availability_days"),
        Db("caretaker-profile",
            "A caretaker's profile is emptied; the row stays because their bookings point at it",
            "caretaker_profiles"),
        Db("vet-availability",
            "A vet's calendar is deleted",
            "vet_availability_days"),
        Db("vet-profile",
            "A vet's profile is emptied; the row stays because their appointments point at it",
            "vet_profiles"),
        Db("shelter-profile",
            "A shelter's profile is emptied; the row stays because applications point at it",
            "shelter_profiles"),
        Db("activity-addresses",
            "The address on every activity row the person is in is cleared",
            "activity_events.ip"),
        Db("privacy-requests",
            "The person's own words on their privacy requests, and the address they wrote from, are emptied; the record of what was asked and how it was answered is kept (D15)",
            "privacy_requests.contactEmail", "privacy_requests.details"),
        Db("terms-acceptances",
            "The record of which terms the person accepted is deleted (D18)",
            "terms_acceptances"),
        Db("notice-acknowledgements",
            "The record of which privacy notices the person was shown is deleted (D18)",
            "notice_acknowledgements"),
        Db("consents",
            "The person's consents, given and withdrawn, are deleted (D18)",
            "consents"),
        Db("account",
            "The account itself is scrubbed and marked deleted. Every reference to it elsewhere now reads \"Deleted account\"",
            "users", "activity_events.actorUserId", "activity_events.subjectUserId", "bookings.ownerId",
            "messages.fromUserId", "reviews.fromUserId", "vet_appointments.ownerId", "adoption_applications.applicantId"),
        new(StripeCustomer, ErasureStepKind.External,
            "The customer at the payment provider is deleted; charges and invoices stay with it under its own legal duties (D3)",
            ["stripe"]),
        new(Verify, ErasureStepKind.Verify,
            "Every step above is checked to have left nothing behind, and the email address is searched for", []),
        new(ConfirmationEmail, ErasureStepKind.External,
            "A confirmation goes to the address captured at the request; then the address is dropped",
            ["erasure_jobs.notifyEmail"]),
    ];

    public static ErasureStep Get(string name) => Steps.First(s => s.Name == name);

    private static ErasureStep Db(string name, string what, params string[] covers)
        => new(name, ErasureStepKind.Database, what, covers);
}
