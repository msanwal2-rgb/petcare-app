namespace Leash.Core.Models.Enums;

/// <summary>
/// The legal documents Leash versions (GDPR_PLAN.md Phase 2). The terms are
/// <b>accepted</b>, the privacy notice is <b>acknowledged</b> (it is
/// information: acknowledging it agrees to nothing and is not consent), and
/// the cookie policy is only shown.
/// </summary>
public static class LegalDocumentKinds
{
    public const string Terms = "terms";
    public const string PrivacyNotice = "privacy_notice";
    public const string CookiePolicy = "cookie_policy";

    public static readonly string[] All = [Terms, PrivacyNotice, CookiePolicy];

    public static bool IsValid(string? kind) => kind is Terms or PrivacyNotice or CookiePolicy;

    /// <summary>What a person does with a new version of this kind, if anything.</summary>
    public static string? ActionFor(string kind) => kind switch
    {
        Terms => LegalActions.Accept,
        PrivacyNotice => LegalActions.Acknowledge,
        _ => null,
    };

    public static string Label(string kind) => kind switch
    {
        Terms => "Terms of service",
        PrivacyNotice => "Privacy notice",
        CookiePolicy => "Cookie policy",
        _ => kind,
    };
}

public static class LegalActions
{
    public const string Accept = "accept";
    public const string Acknowledge = "acknowledge";
}

/// <summary>
/// Stored: <c>draft</c> or <c>published</c>. The rest are derived from the
/// dates when read: a published version not yet in effect is
/// <c>scheduled</c>; the newest in effect is <c>current</c>; older ones are
/// <c>superseded</c>.
/// </summary>
public static class LegalDocumentStatuses
{
    public const string Draft = "draft";
    public const string Published = "published";

    public const string Scheduled = "scheduled";
    public const string Current = "current";
    public const string Superseded = "superseded";
}

/// <summary>
/// Whether a lawyer approved the text. <c>pending</c> versions can be
/// published — the app needs something to show — but are shown to everyone
/// as <see cref="LegalReview.PendingBanner"/>. <c>approved</c> needs the
/// approval's reference, and is chosen explicitly at publication; nothing
/// defaults to it.
/// </summary>
public static class LegalReview
{
    public const string Pending = "pending";
    public const string Approved = "approved";

    public const string PendingBanner = "DRAFT — PENDING LEGAL REVIEW";

    public static bool IsValid(string? value) => value is Pending or Approved;
}

/// <summary>Where an acceptance, acknowledgement or consent was given.</summary>
public static class LegalSources
{
    public const string Signup = "signup";
    public const string GuestBooking = "guest_booking";
    public const string GoogleSignup = "google_signup";
    public const string UpdatePrompt = "update_prompt";
    public const string YourData = "your_data";
}
