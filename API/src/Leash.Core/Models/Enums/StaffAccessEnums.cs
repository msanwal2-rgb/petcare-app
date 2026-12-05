namespace Leash.Core.Models.Enums;

/// <summary>
/// The screens a staff access record names (<c>staff_access_log.what</c>,
/// GDPR_PLAN.md Phase 6, G13): every admin read that shows identifiable
/// people. A screen added to the console that shows a person's data adds its
/// entry here and records itself through <c>IStaffAccessLog</c>.
/// </summary>
public static class StaffAccessKinds
{
    public const string User = "user";
    public const string UserErasure = "user_erasure";
    public const string UserLegal = "user_legal";
    public const string Users = "users";
    public const string Professionals = "professionals";
    public const string Payments = "payments";
    public const string Subscriptions = "subscriptions";
    public const string PrivacyRequests = "privacy_requests";
    public const string PrivacyRequest = "privacy_request";
    public const string PrivacyExport = "privacy_export";
    public const string LegalOutstanding = "legal_outstanding";
    public const string Activity = "activity";
    public const string Requests = "requests";
    public const string ErrorEvents = "error_events";
    public const string Business = "business";
    public const string Fulfilment = "fulfilment";
    public const string Order = "order";

    /// <summary>What the admin view shows for each.</summary>
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [User] = "Account page",
        [UserErasure] = "Account deletion status",
        [UserLegal] = "Terms and consents",
        [Users] = "User search",
        [Professionals] = "Professionals list",
        [Payments] = "Payments",
        [Subscriptions] = "Memberships",
        [PrivacyRequests] = "Privacy request register",
        [PrivacyRequest] = "A privacy request",
        [PrivacyExport] = "Downloaded a copy of their data",
        [LegalOutstanding] = "Who has not accepted the terms",
        [Activity] = "Activity log",
        [Requests] = "API request log",
        [ErrorEvents] = "Error details",
        [Business] = "Business leaderboards",
        [Fulfilment] = "Orders to fulfil",
        [Order] = "An order",
    };

    public static readonly IReadOnlyList<string> All = [.. Labels.Keys];
}
