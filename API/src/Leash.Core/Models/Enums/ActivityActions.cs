namespace Leash.Core.Models.Enums;

/// <summary>
/// One kind of business action the activity log records (STATUS §3-MON,
/// Phase 3). The category travels with the name, so a row can never be filed
/// under the wrong one, and <see cref="ActivityActions.All"/> is the dropdown
/// the Activity tab offers.
/// </summary>
public sealed record ActivityAction(string Name, string Category, string Label);

/// <summary>The categories, in the order the filter lists them.</summary>
public static class ActivityCategories
{
    public const string Auth = "auth";
    public const string Booking = "booking";
    public const string Appointment = "appointment";
    public const string Availability = "availability";
    public const string Profile = "profile";
    public const string Pet = "pet";
    public const string Order = "order";
    public const string Membership = "membership";
    public const string Adoption = "adoption";
    public const string Message = "message";
    public const string Review = "review";
    public const string Admin = "admin";

    public static readonly string[] All =
        [Auth, Booking, Appointment, Availability, Profile, Pet, Order, Membership, Adoption, Message, Review, Admin];
}

/// <summary>
/// The capacity an actor acted in. <c>staff</c> is every console role;
/// <c>guest</c> is someone booking without an account; <c>system</c> is a
/// job, a provider's webhook, or a rule the server applied by itself.
/// </summary>
public static class ActorRoles
{
    public const string Owner = "owner";
    public const string Caretaker = "caretaker";
    public const string Vet = "vet";
    public const string Shelter = "shelter";
    public const string Staff = "staff";
    public const string Guest = "guest";
    public const string System = "system";

    public static readonly string[] All = [Owner, Caretaker, Vet, Shelter, Staff, Guest, System];
}

/// <summary>
/// Every action, by name. <b>Add new ones here</b>; the coverage test
/// (<c>ActivityCoverageTests</c>) fails if a mutating endpoint records none of
/// them, if one is never recorded, or if one is recorded that is not here.
/// </summary>
public static class ActivityActions
{
    private static ActivityAction A(string name, string category, string label) => new(name, category, label);

    // ── auth ──
    public static readonly ActivityAction SignedUp = A("user.signed_up", ActivityCategories.Auth, "Signed up");
    public static readonly ActivityAction SignedIn = A("user.signed_in", ActivityCategories.Auth, "Signed in");
    public static readonly ActivityAction SignedOut = A("user.signed_out", ActivityCategories.Auth, "Signed out");
    public static readonly ActivityAction EmailVerified = A("user.email_verified", ActivityCategories.Auth, "Verified their email");
    public static readonly ActivityAction PasswordReset = A("user.password_reset", ActivityCategories.Auth, "Reset their password");
    public static readonly ActivityAction GoogleLinked = A("user.google_linked", ActivityCategories.Auth, "Linked Google");
    public static readonly ActivityAction GuestClaimed = A("guest.claimed", ActivityCategories.Auth, "Guest set a password");
    public static readonly ActivityAction ErasureRequested = A("user.erasure_requested", ActivityCategories.Auth, "Asked for their account to be deleted");
    public static readonly ActivityAction ErasureCancelled = A("user.erasure_cancelled", ActivityCategories.Auth, "Cancelled their account deletion");
    public static readonly ActivityAction Erased = A("user.erased", ActivityCategories.Auth, "Account deleted");
    public static readonly ActivityAction EmailChangeRequested = A("user.email_change_requested", ActivityCategories.Auth, "Asked to change their email");
    public static readonly ActivityAction EmailChanged = A("user.email_changed", ActivityCategories.Auth, "Changed their email");
    public static readonly ActivityAction PrivacyRequested = A("user.privacy_requested", ActivityCategories.Auth, "Made a privacy request");
    public static readonly ActivityAction DataDownloaded = A("user.data_downloaded", ActivityCategories.Auth, "Downloaded their data");
    public static readonly ActivityAction TermsAccepted = A("user.terms_accepted", ActivityCategories.Auth, "Accepted the terms");
    public static readonly ActivityAction NoticeAcknowledged = A("user.notice_acknowledged", ActivityCategories.Auth, "Acknowledged the privacy notice");
    public static readonly ActivityAction ConsentGranted = A("user.consent_granted", ActivityCategories.Auth, "Gave a consent");
    public static readonly ActivityAction ConsentWithdrawn = A("user.consent_withdrawn", ActivityCategories.Auth, "Withdrew a consent");

    // ── booking ──
    public static readonly ActivityAction BookingRequested = A("booking.requested", ActivityCategories.Booking, "Booking requested");
    public static readonly ActivityAction GuestBookingRequested = A("guest_booking.requested", ActivityCategories.Booking, "Guest booking requested");
    public static readonly ActivityAction BookingAccepted = A("booking.accepted", ActivityCategories.Booking, "Booking accepted");
    public static readonly ActivityAction BookingDeclined = A("booking.declined", ActivityCategories.Booking, "Booking declined");
    public static readonly ActivityAction BookingStarted = A("booking.started", ActivityCategories.Booking, "Booking started");
    public static readonly ActivityAction BookingCompleted = A("booking.completed", ActivityCategories.Booking, "Booking completed");
    public static readonly ActivityAction BookingCancelled = A("booking.cancelled", ActivityCategories.Booking, "Booking cancelled");

    // ── appointment ──
    public static readonly ActivityAction AppointmentRequested = A("appointment.requested", ActivityCategories.Appointment, "Visit requested");
    public static readonly ActivityAction GuestAppointmentRequested = A("guest_appointment.requested", ActivityCategories.Appointment, "Guest visit requested");
    public static readonly ActivityAction AppointmentConfirmed = A("appointment.confirmed", ActivityCategories.Appointment, "Visit confirmed");
    public static readonly ActivityAction AppointmentDeclined = A("appointment.declined", ActivityCategories.Appointment, "Visit declined");
    public static readonly ActivityAction AppointmentStarted = A("appointment.started", ActivityCategories.Appointment, "Visit started");
    public static readonly ActivityAction AppointmentCompleted = A("appointment.completed", ActivityCategories.Appointment, "Visit completed");
    public static readonly ActivityAction AppointmentCancelled = A("appointment.cancelled", ActivityCategories.Appointment, "Visit cancelled");
    public static readonly ActivityAction AppointmentRescheduled = A("appointment.rescheduled", ActivityCategories.Appointment, "Visit rescheduled");

    // ── availability ──
    public static readonly ActivityAction VetAvailabilitySaved = A("availability.vet_saved", ActivityCategories.Availability, "Vet saved availability");
    public static readonly ActivityAction CaretakerAvailabilitySaved = A("availability.caretaker_saved", ActivityCategories.Availability, "Caretaker saved availability");

    // ── profile ──
    public static readonly ActivityAction CaretakerProfileUpdated = A("caretaker_profile.updated", ActivityCategories.Profile, "Caretaker profile updated");
    public static readonly ActivityAction VetProfileUpdated = A("vet_profile.updated", ActivityCategories.Profile, "Vet profile updated");
    public static readonly ActivityAction ShelterProfileUpdated = A("shelter_profile.updated", ActivityCategories.Profile, "Shelter profile updated");
    public static readonly ActivityAction UserUpdated = A("user.updated", ActivityCategories.Profile, "Account details updated");

    // ── pet ──
    public static readonly ActivityAction PetCreated = A("pet.created", ActivityCategories.Pet, "Pet added");
    public static readonly ActivityAction PetUpdated = A("pet.updated", ActivityCategories.Pet, "Pet updated");
    public static readonly ActivityAction PetDeleted = A("pet.deleted", ActivityCategories.Pet, "Pet deleted");
    public static readonly ActivityAction MedicalRecordAdded = A("medical_record.added", ActivityCategories.Pet, "Health record added");
    public static readonly ActivityAction MedicalRecordDeleted = A("medical_record.deleted", ActivityCategories.Pet, "Health record deleted");

    // ── order ──
    public static readonly ActivityAction OrderPlaced = A("order.placed", ActivityCategories.Order, "Order placed");
    public static readonly ActivityAction OrderPaid = A("order.paid", ActivityCategories.Order, "Order paid");
    public static readonly ActivityAction OrderCancelled = A("order.cancelled", ActivityCategories.Order, "Order cancelled");
    public static readonly ActivityAction OrderStatusMoved = A("order.status_moved", ActivityCategories.Order, "Order moved on");
    public static readonly ActivityAction OrderRefunded = A("order.refunded", ActivityCategories.Order, "Order refunded");

    // ── membership ──
    public static readonly ActivityAction MembershipStarted = A("membership.started", ActivityCategories.Membership, "Membership started");
    public static readonly ActivityAction MembershipCancelled = A("membership.cancelled", ActivityCategories.Membership, "Membership cancelled");
    public static readonly ActivityAction MembershipResumed = A("membership.resumed", ActivityCategories.Membership, "Membership resumed");
    public static readonly ActivityAction MembershipPastDue = A("membership.past_due", ActivityCategories.Membership, "Membership payment failed");
    public static readonly ActivityAction MembershipEnded = A("membership.ended", ActivityCategories.Membership, "Membership ended");
    public static readonly ActivityAction MembershipInvoicePaid = A("membership.invoice_paid", ActivityCategories.Membership, "Membership invoice paid");

    // ── adoption ──
    public static readonly ActivityAction ListingCreated = A("listing.created", ActivityCategories.Adoption, "Listing drafted");
    public static readonly ActivityAction ListingUpdated = A("listing.updated", ActivityCategories.Adoption, "Listing edited");
    public static readonly ActivityAction ListingStatusChanged = A("listing.status_changed", ActivityCategories.Adoption, "Listing status changed");
    public static readonly ActivityAction ApplicationSubmitted = A("application.submitted", ActivityCategories.Adoption, "Application submitted");
    public static readonly ActivityAction ApplicationUnderReview = A("application.under_review", ActivityCategories.Adoption, "Application under review");
    public static readonly ActivityAction ApplicationApproved = A("application.approved", ActivityCategories.Adoption, "Application approved");
    public static readonly ActivityAction ApplicationRejected = A("application.rejected", ActivityCategories.Adoption, "Application rejected");
    public static readonly ActivityAction ApplicationWithdrawn = A("application.withdrawn", ActivityCategories.Adoption, "Application withdrawn");
    public static readonly ActivityAction AdoptionFeePaid = A("adoption.fee_paid", ActivityCategories.Adoption, "Adoption fee paid");
    public static readonly ActivityAction AdoptionCompleted = A("adoption.completed", ActivityCategories.Adoption, "Adoption completed");

    // ── message / review ──
    public static readonly ActivityAction MessageSent = A("message.sent", ActivityCategories.Message, "Message sent");
    public static readonly ActivityAction ReviewPosted = A("review.posted", ActivityCategories.Review, "Review posted");

    // ── admin: every audited staff action, as admin.<audit action> ──
    public static readonly ActivityAction AdminUserVerify = Admin("user.verify", "Verified an account");
    public static readonly ActivityAction AdminUserUnverify = Admin("user.unverify", "Removed a verified mark");
    public static readonly ActivityAction AdminUserSuspend = Admin("user.suspend", "Suspended an account");
    public static readonly ActivityAction AdminUserReactivate = Admin("user.reactivate", "Reactivated an account");
    public static readonly ActivityAction AdminUserSignOut = Admin("user.sign_out", "Signed a user out everywhere");
    public static readonly ActivityAction AdminUserRolesChange = Admin("user.roles_change", "Changed a user's roles");
    public static readonly ActivityAction AdminUserStaffRolesChange = Admin("user.staff_roles_change", "Changed staff roles");
    public static readonly ActivityAction AdminUserDelete = Admin("user.delete", "Deleted an account");
    public static readonly ActivityAction AdminUserErasureCancel = Admin("user.erasure_cancel", "Cancelled an account deletion");
    public static readonly ActivityAction AdminBackgroundCheck = Admin("professional.background_check", "Set a verification status");
    public static readonly ActivityAction AdminPaymentRefund = Admin("payment.refund", "Refunded a payment");
    public static readonly ActivityAction AdminSubscriptionCancel = Admin("subscription.cancel", "Cancelled a membership");
    public static readonly ActivityAction AdminSubscriptionResume = Admin("subscription.resume", "Resumed a membership");
    public static readonly ActivityAction AdminSubscriptionGraceExtend = Admin("subscription.grace_extend", "Extended a grace period");
    public static readonly ActivityAction AdminSettingUpdate = Admin("setting.update", "Changed a setting");
    public static readonly ActivityAction AdminAdoptionReverse = Admin("adoption.reverse", "Reversed an adoption");
    public static readonly ActivityAction AdminErrorResolve = Admin("error.resolve", "Resolved an error");
    public static readonly ActivityAction AdminErrorIgnore = Admin("error.ignore", "Ignored an error");
    public static readonly ActivityAction AdminErrorReopen = Admin("error.reopen", "Reopened an error");
    public static readonly ActivityAction AdminPrivacyRecord = Admin("privacy.record", "Recorded a privacy request");
    public static readonly ActivityAction AdminPrivacyView = Admin("privacy.view", "Opened a privacy request");
    public static readonly ActivityAction AdminPrivacyUpdate = Admin("privacy.update", "Updated a privacy request");
    public static readonly ActivityAction AdminPrivacyExport = Admin("privacy.export", "Downloaded a person's data");
    public static readonly ActivityAction AdminLegalDraft = Admin("legal.draft", "Edited a legal document draft");
    public static readonly ActivityAction AdminLegalPublish = Admin("legal.publish", "Published a legal document");

    private static ActivityAction Admin(string auditAction, string label)
        => new($"admin.{auditAction}", ActivityCategories.Admin, label);

    /// <summary>Every action, in declaration order (category by category).</summary>
    public static readonly IReadOnlyList<ActivityAction> All = [.. typeof(ActivityActions)
        .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
        .Where(f => f.FieldType == typeof(ActivityAction))
        .Select(f => (ActivityAction)f.GetValue(null)!)];

    private static readonly Dictionary<string, ActivityAction> ByName = All.ToDictionary(a => a.Name);

    public static ActivityAction? Find(string name) => ByName.GetValueOrDefault(name);

    /// <summary>
    /// The activity an audited staff action is mirrored as. Throws for an
    /// audit action with no entry: an admin action that could not be recorded
    /// is rolled back, never done unrecorded.
    /// </summary>
    public static ActivityAction ForAudit(string auditAction)
        => ByName.GetValueOrDefault($"admin.{auditAction}")
           ?? throw new InvalidOperationException(
               $"The audit action \"{auditAction}\" has no activity entry; add it to ActivityActions");
}
