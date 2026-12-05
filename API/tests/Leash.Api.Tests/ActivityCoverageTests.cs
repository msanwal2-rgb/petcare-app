using System.Reflection;
using Leash.Api.Controllers;
using Leash.Core.Models.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using A = Leash.Core.Models.Enums.ActivityActions;

namespace Leash.Api.Tests;

/// <summary>
/// The guarantee the client asked for (STATUS §3-MON, Phase 3): <b>every
/// endpoint that changes something records what it did</b>. Each
/// <c>POST</c>, <c>PATCH</c>, <c>PUT</c> and <c>DELETE</c> on every controller
/// is found by reflection and must be either in <see cref="Recorded"/> — with
/// the actions it may write — or in <see cref="Exceptions"/>, with the reason.
/// A new endpoint in neither fails this test, so it cannot go unrecorded by
/// accident. The journeys in <c>ActivityEndpointTests</c> check that the rows
/// are really written.
/// </summary>
public sealed class ActivityCoverageTests
{
    /// <summary>Mutating endpoint → the activity it may record (one of them per successful call, or a few for a compound one).</summary>
    private static readonly Dictionary<string, ActivityAction[]> Recorded = new()
    {
        // auth
        ["POST /api/v1/auth/signup"] = [A.SignedUp],
        ["POST /api/v1/auth/login"] = [A.SignedIn],
        ["POST /api/v1/auth/logout"] = [A.SignedOut],
        ["POST /api/v1/auth/verify-email"] = [A.EmailVerified],
        ["POST /api/v1/auth/reset-password"] = [A.PasswordReset],
        ["POST /api/v1/auth/set-password"] = [A.GuestClaimed],

        // deleting one's own account (GDPR_PLAN.md Phase 3); "now" runs the job before answering
        ["POST /api/v1/me/erasure"] = [A.ErasureRequested, A.Erased],
        ["POST /api/v1/auth/erasure/cancel"] = [A.ErasureCancelled],

        // the privacy rights (GDPR_PLAN.md Phase 4)
        ["POST /api/v1/me/privacy-requests"] = [A.PrivacyRequested],
        // notices, acceptances and consents (GDPR_PLAN.md Phase 2)
        ["POST /api/v1/me/legal"] = [A.TermsAccepted, A.NoticeAcknowledged],
        ["PUT /api/v1/me/consents/{purpose}"] = [A.ConsentGranted, A.ConsentWithdrawn],
        ["POST /api/v1/me/email"] = [A.EmailChangeRequested],
        ["POST /api/v1/auth/email/confirm"] = [A.EmailChanged],

        // bookings, messages, reviews
        ["POST /api/v1/bookings"] = [A.BookingRequested],
        ["PATCH /api/v1/bookings/{id}/status"] =
            [A.BookingAccepted, A.BookingDeclined, A.BookingStarted, A.BookingCompleted, A.BookingCancelled],
        ["POST /api/v1/bookings/{id}/messages"] = [A.MessageSent],
        ["POST /api/v1/bookings/{id}/reviews"] = [A.ReviewPosted],
        ["POST /api/v1/guest/bookings"] = [A.GuestBookingRequested],

        // appointments
        ["POST /api/v1/appointments"] = [A.AppointmentRequested],
        ["PATCH /api/v1/appointments/{id}/status"] =
            [A.AppointmentConfirmed, A.AppointmentDeclined, A.AppointmentStarted, A.AppointmentCompleted, A.AppointmentCancelled],
        ["POST /api/v1/appointments/{id}/reschedule"] = [A.AppointmentRescheduled],
        ["POST /api/v1/appointments/{id}/visit-summary"] = [A.AppointmentCompleted],
        ["POST /api/v1/appointments/{id}/reviews"] = [A.ReviewPosted],
        ["POST /api/v1/guest/appointments"] = [A.GuestAppointmentRequested],

        // profiles and the calendars they carry
        ["PATCH /api/v1/users/{id}"] = [A.UserUpdated],
        ["PATCH /api/v1/users/{id}/caretaker-profile"] = [A.CaretakerProfileUpdated, A.CaretakerAvailabilitySaved],
        ["PATCH /api/v1/users/{id}/vet-profile"] = [A.VetProfileUpdated, A.VetAvailabilitySaved],
        ["PATCH /api/v1/users/{id}/shelter-profile"] = [A.ShelterProfileUpdated],

        // pets and their health records
        ["POST /api/v1/pets"] = [A.PetCreated],
        ["PATCH /api/v1/pets/{id}"] = [A.PetUpdated],
        ["DELETE /api/v1/pets/{id}"] = [A.PetDeleted],
        ["POST /api/v1/pets/{id}/medical-records"] = [A.MedicalRecordAdded],
        ["DELETE /api/v1/medical-records/{id}"] = [A.MedicalRecordDeleted],

        // the store (checkout also sweeps other customers' expired checkouts, as system)
        ["POST /api/v1/orders"] = [A.OrderPlaced, A.OrderPaid, A.OrderCancelled],
        ["POST /api/v1/orders/{id}/cancel"] = [A.OrderCancelled],
        ["PATCH /api/v1/orders/{id}/status"] = [A.OrderStatusMoved, A.OrderCancelled, A.OrderRefunded, A.OrderPaid],
        ["POST /api/v1/orders/{id}/payment/sync"] = [A.OrderPaid],

        // membership (start/ended/past-due are the reconciler's, as system)
        ["POST /api/v1/membership/checkout"] = [A.MembershipStarted, A.MembershipInvoicePaid],
        ["POST /api/v1/membership/cancel"] = [A.MembershipCancelled],
        ["POST /api/v1/membership/resume"] = [A.MembershipResumed],
        ["POST /api/v1/membership/sync"] = [A.MembershipStarted, A.MembershipPastDue, A.MembershipEnded],

        // adoption
        ["POST /api/v1/adoptions/listings"] = [A.ListingCreated],
        ["PATCH /api/v1/adoptions/listings/{id}"] = [A.ListingUpdated],
        ["PATCH /api/v1/adoptions/listings/{id}/status"] = [A.ListingStatusChanged],
        ["POST /api/v1/adoptions/applications"] = [A.ApplicationSubmitted],
        ["PATCH /api/v1/adoptions/applications/{id}/status"] =
            [A.ApplicationUnderReview, A.ApplicationApproved, A.ApplicationRejected, A.ApplicationWithdrawn],
        ["POST /api/v1/adoptions/applications/{id}/payment"] = [A.AdoptionFeePaid],
        ["POST /api/v1/adoptions/applications/{id}/complete"] =
            [A.AdoptionCompleted, A.BookingCancelled, A.AppointmentCancelled],

        // the console: every audited action, mirrored by IAuditLog
        ["PATCH /api/v1/admin/users/{id}"] =
            [A.AdminUserVerify, A.AdminUserUnverify, A.AdminUserSuspend, A.AdminUserReactivate,
             A.AdminUserSignOut, A.AdminUserRolesChange, A.AdminUserStaffRolesChange],
        ["DELETE /api/v1/admin/users/{id}"] = [A.AdminUserDelete, A.Erased],
        ["POST /api/v1/admin/users/{id}/erasure/cancel"] = [A.AdminUserErasureCancel],
        ["POST /api/v1/admin/privacy-requests"] = [A.AdminPrivacyRecord],
        // completing an erasure request runs the erasure job, as DELETE /admin/users/{id} does
        ["PATCH /api/v1/admin/privacy-requests/{id}"] = [A.AdminPrivacyUpdate, A.AdminUserDelete, A.Erased],
        ["PATCH /api/v1/admin/professionals/{id}"] = [A.AdminBackgroundCheck],
        ["POST /api/v1/admin/adoptions/{id}/reverse"] = [A.AdminAdoptionReverse],
        ["POST /api/v1/admin/payments/{id}/refund"] = [A.AdminPaymentRefund],
        ["PATCH /api/v1/admin/subscriptions/{id}"] =
            [A.AdminSubscriptionCancel, A.AdminSubscriptionResume, A.AdminSubscriptionGraceExtend],
        ["PATCH /api/v1/admin/settings"] = [A.AdminSettingUpdate],
        ["PATCH /api/v1/admin/monitoring/errors/{fingerprint}"] = [A.AdminErrorResolve, A.AdminErrorIgnore, A.AdminErrorReopen],
        ["POST /api/v1/admin/legal"] = [A.AdminLegalDraft],
        ["PATCH /api/v1/admin/legal/{id}"] = [A.AdminLegalDraft],
        ["DELETE /api/v1/admin/legal/{id}"] = [A.AdminLegalDraft],
        ["POST /api/v1/admin/legal/{id}/publish"] = [A.AdminLegalPublish],
    };

    /// <summary>Mutating endpoints that deliberately record no activity, and why.</summary>
    private static readonly Dictionary<string, string> Exceptions = new()
    {
        ["POST /api/v1/auth/refresh"] =
            "Token rotation: every 15 minutes per device. Not a business action; the request log has it.",
        ["POST /api/v1/auth/forgot-password"] =
            "Sends an email and changes nothing a user can see. Anonymous, so recording it would let anyone fill a table kept forever.",
        ["POST /api/v1/auth/resend-verification"] =
            "Sends an email and changes nothing a user can see; rate-limited and in the request log.",
        ["POST /api/v1/client-errors"] = "The error log's own intake (Phase 2).",
        ["POST /api/v1/notifications"] = "Marks notifications read.",
        ["POST /api/v1/bookings/{id}/messages/read"] = "Marks messages read.",
        ["POST /api/v1/orders/quote"] = "A read by POST: prices a basket, writes nothing.",
        ["POST /api/v1/membership/portal"] = "Opens the provider's billing page; nothing changes here.",
        ["POST /api/v1/webhooks/stripe"] =
            "Not an action itself: the reconcilers it calls record what they apply, as system (membership.*, order.paid, adoption.fee_paid).",
        ["POST /api/v1/me/privacy-requests/{id}/withdraw"] =
            "The request row is the record: it says withdrawn, and when. Staff see it in the register.",
        ["DELETE /api/v1/me/email/pending"] =
            "Drops an address that was never confirmed; the account's email is unchanged.",
    };

    /// <summary>Actions recorded somewhere no mutating endpoint reaches: a GET redirect, a job, the webhook.</summary>
    private static readonly Dictionary<ActivityAction, string> RecordedElsewhere = new()
    {
        [A.GoogleLinked] = "GET /auth/google/complete — the OAuth redirect, which links a password-less account to Google.",
        [A.DataDownloaded] = "GET /me/privacy-requests/{id}/download — the file is built and handed over by a GET.",
        [A.AdminPrivacyView] = "GET /admin/privacy-requests/{id} — opening a request is audited (GDPR_PLAN.md Phase 4).",
        [A.AdminPrivacyExport] = "GET /admin/privacy-requests/{id}/export — downloading a person's data is audited.",
    };

    private static readonly Type[] Verbs =
        [typeof(HttpPostAttribute), typeof(HttpPatchAttribute), typeof(HttpPutAttribute), typeof(HttpDeleteAttribute)];

    private static IReadOnlyList<string> MutatingEndpoints()
    {
        var found = new List<string>();
        foreach (var controller in typeof(AuthController).Assembly.GetTypes()
                     .Where(t => !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t)))
        {
            var prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template ?? "";
            foreach (var method in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (var attribute in method.GetCustomAttributes<HttpMethodAttribute>()
                             .Where(a => Verbs.Contains(a.GetType())))
                {
                    var path = "/" + string.Join('/', new[] { prefix, attribute.Template ?? "" }
                        .Where(p => p.Length > 0).Select(p => p.Trim('/')));
                    foreach (var verb in attribute.HttpMethods) found.Add($"{verb} {path}");
                }
            }
        }
        return found;
    }

    [Fact]
    public void Every_mutating_endpoint_records_activity_or_says_why_not()
    {
        var missing = MutatingEndpoints().Where(e => !Recorded.ContainsKey(e) && !Exceptions.ContainsKey(e)).ToList();

        Assert.True(missing.Count == 0,
            "These endpoints change something but record no activity and are not listed as exceptions. " +
            "Record an ActivityAction in the service (inside its transaction) and add the endpoint to Recorded, " +
            $"or add it to Exceptions with the reason:\n  {string.Join("\n  ", missing)}");
    }

    [Fact]
    public void The_lists_name_only_endpoints_that_exist_and_each_only_once()
    {
        var endpoints = MutatingEndpoints().ToHashSet();

        Assert.Empty(Recorded.Keys.Where(k => !endpoints.Contains(k)));
        Assert.Empty(Exceptions.Keys.Where(k => !endpoints.Contains(k)));
        Assert.Empty(Recorded.Keys.Intersect(Exceptions.Keys));
        Assert.All(Exceptions.Values, reason => Assert.False(string.IsNullOrWhiteSpace(reason)));
    }

    [Fact]
    public void Every_action_in_the_catalogue_is_recorded_somewhere()
    {
        var reached = Recorded.Values.SelectMany(a => a).Concat(RecordedElsewhere.Keys).ToHashSet();

        Assert.Empty(A.All.Where(a => !reached.Contains(a)).Select(a => a.Name));
    }

    [Fact]
    public void The_catalogue_is_consistent()
    {
        Assert.Equal(A.All.Count, A.All.Select(a => a.Name).Distinct().Count());
        Assert.All(A.All, a => Assert.Contains(a.Category, ActivityCategories.All));
        Assert.All(A.All, a => Assert.False(string.IsNullOrWhiteSpace(a.Label)));
        Assert.All(A.All.Where(a => a.Category == ActivityCategories.Admin), a => Assert.StartsWith("admin.", a.Name));
        Assert.All(A.All.Where(a => a.Name.StartsWith("admin.", StringComparison.Ordinal)),
            a => Assert.Equal(ActivityCategories.Admin, a.Category));
        Assert.All(ActivityCategories.All, c => Assert.Contains(A.All, a => a.Category == c));
    }
}
