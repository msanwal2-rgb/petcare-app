using System.Reflection;

namespace Leash.Core.Validation;

/// <summary>
/// The machine-readable <c>code</c> on each issue of a 400
/// (VALIDATION_PLAN.md V1). The message is for the person; the code is for the
/// client, which may translate it or react to it without matching English
/// text. Published in <c>GET /config</c> as <c>rules.issueCodes</c>.
///
/// FluentValidation's built-in rules map onto these by themselves (see
/// <c>Leash.Api/Http/ValidationIssues.cs</c>). A <c>Must(...)</c> rule
/// says which one it is with <c>.WithErrorCode(...)</c>, or it is
/// <see cref="Invalid"/>.
///
/// <b>Never rename one.</b> An app-store build cannot be force-updated, and a
/// renamed code is a field that silently stops showing its message.
/// </summary>
public static class IssueCodes
{
    /// <summary>Missing or blank.</summary>
    public const string Required = "required";

    /// <summary>Shorter than <c>params.min</c> characters.</summary>
    public const string TooShort = "too_short";

    /// <summary>Longer than <c>params.max</c> characters.</summary>
    public const string TooLong = "too_long";

    /// <summary>
    /// A number or date outside its range: <c>params.min</c> / <c>params.max</c>
    /// (inclusive) or <c>params.exclusiveMin</c> / <c>params.exclusiveMax</c>,
    /// when the bound is a fixed value.
    /// </summary>
    public const string OutOfRange = "out_of_range";

    /// <summary>An email, phone, clock time or path that is not shaped right.</summary>
    public const string InvalidFormat = "invalid_format";

    /// <summary>Not one of the allowed values (a species, a status, a role).</summary>
    public const string InvalidChoice = "invalid_choice";

    /// <summary>The JSON value is the wrong type: text where a number goes, a decimal into a whole number.</summary>
    public const string InvalidType = "invalid_type";

    /// <summary>A list longer than <c>params.max</c> items.</summary>
    public const string TooMany = "too_many";

    /// <summary>The same item twice in a list.</summary>
    public const string Duplicate = "duplicate";

    /// <summary>Anything else; the message says what.</summary>
    public const string Invalid = "invalid";

    public static IReadOnlyList<string> All { get; } =
        typeof(IssueCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToArray();
}

/// <summary>
/// The <c>code</c> on every 409 (VALIDATION_PLAN.md V1): why a well-formed
/// request cannot be done now, so a client can react — open the membership
/// screen on <see cref="LeadTime"/>, reload on <see cref="ConcurrentChange"/>
/// — without matching English text. Published in <c>GET /config</c> as
/// <c>rules.conflictCodes</c>.
///
/// A closed set: the constructor is private, and <c>ApiResults.Conflict</c>
/// takes one of these, so a refusal cannot be written without a code or with
/// one that is not published. <b>Never rename one</b> — the web reads several
/// by name, and an installed app cannot be updated to follow.
/// </summary>
public sealed class ConflictCode
{
    public string Value { get; }

    private ConflictCode(string value) => Value = value;

    public override string ToString() => Value;

    // ── Read by the web today — never rename ─────────────────────────────
    public static readonly ConflictCode TermsRequired = new("terms_required");
    public static readonly ConflictCode AccountExists = new("account_exists");
    public static readonly ConflictCode FinishSetup = new("finish_setup");
    public static readonly ConflictCode LiveEngagements = new("live_engagements");
    public static readonly ConflictCode DocumentsChanged = new("documents_changed");
    public static readonly ConflictCode Blocked = new("blocked");
    public static readonly ConflictCode NotAvailable = new("not_available");
    public static readonly ConflictCode NotOffered = new("not_offered");

    // ── Anywhere ─────────────────────────────────────────────────────────
    /// <summary>A status change not allowed from where the thing is now.</summary>
    public static readonly ConflictCode InvalidTransition = new("invalid_transition");
    /// <summary>The thing is in a state that does not allow this (already open, already answered, being deleted).</summary>
    public static readonly ConflictCode InvalidState = new("invalid_state");
    /// <summary>It changed while the caller was looking at it: reload and try again.</summary>
    public static readonly ConflictCode ConcurrentChange = new("concurrent_change");
    /// <summary>Not enough notice: <c>leadTimeHours</c>, <c>earliestAt</c> and <c>memberEarliestAt</c> beside it.</summary>
    public static readonly ConflictCode LeadTime = new("lead_time");
    public static readonly ConflictCode EmailTaken = new("email_taken");

    // ── Bookings, appointments, reviews ──────────────────────────────────
    public static readonly ConflictCode ServiceNotOffered = new("service_not_offered");
    public static readonly ConflictCode SpeciesNotAccepted = new("species_not_accepted");
    public static readonly ConflictCode ModeNotOffered = new("mode_not_offered");
    public static readonly ConflictCode NotInProgress = new("not_in_progress");
    public static readonly ConflictCode NotReschedulable = new("not_reschedulable");
    public static readonly ConflictCode NotCompleted = new("not_completed");
    public static readonly ConflictCode AlreadyReviewed = new("already_reviewed");

    // ── Store ────────────────────────────────────────────────────────────
    /// <summary>Some lines cannot be bought as they are: the re-priced <c>quote</c> beside it.</summary>
    public static readonly ConflictCode ItemsUnavailable = new("items_unavailable");
    /// <summary>The last unit went to somebody else: <c>productId</c> beside it.</summary>
    public static readonly ConflictCode SoldOut = new("sold_out");
    public static readonly ConflictCode NotCancellable = new("not_cancellable");

    // ── Pets, adoption ───────────────────────────────────────────────────
    public static readonly ConflictCode HasHistory = new("has_history");
    public static readonly ConflictCode AlreadyListed = new("already_listed");
    public static readonly ConflictCode NotShelterOwned = new("not_shelter_owned");
    public static readonly ConflictCode ListingUnavailable = new("listing_unavailable");
    public static readonly ConflictCode DuplicateApplication = new("duplicate_application");
    public static readonly ConflictCode AlreadyApproved = new("already_approved");
    public static readonly ConflictCode NotApproved = new("not_approved");
    public static readonly ConflictCode NoFee = new("no_fee");
    public static readonly ConflictCode AlreadyPaid = new("already_paid");
    public static readonly ConflictCode FeeUnpaid = new("fee_unpaid");

    // ── Membership ───────────────────────────────────────────────────────
    public static readonly ConflictCode AlreadyMember = new("already_member");
    public static readonly ConflictCode NoMembership = new("no_membership");
    public static readonly ConflictCode NothingToResume = new("nothing_to_resume");
    public static readonly ConflictCode NoBillingHistory = new("no_billing_history");

    // ── Accounts, privacy ────────────────────────────────────────────────
    public static readonly ConflictCode LastAdmin = new("last_admin");
    public static readonly ConflictCode AlreadyRequested = new("already_requested");
    public static readonly ConflictCode TooLate = new("too_late");

    public static IReadOnlyList<ConflictCode> All { get; } =
        typeof(ConflictCode).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(ConflictCode))
            .Select(f => (ConflictCode)f.GetValue(null)!)
            .ToArray();
}

/// <summary>
/// The codes on an <c>actions</c> entry that are not conflict codes
/// (VALIDATION_PLAN.md V3). A refused action's <c>reason.code</c> is otherwise
/// the <see cref="ConflictCode"/> the write would answer with. Published in
/// <c>GET /config</c> as <c>rules.actionCodes</c>. <b>Never rename one.</b>
/// </summary>
public static class ActionCodes
{
    /// <summary><c>reason</c>: the move is the other party's to make; the write would be a 403.</summary>
    public const string NotPermitted = "not_permitted";

    /// <summary><c>warning</c> on a cancel: it starts within <c>hours</c>. Cancelling stays free.</summary>
    public const string LateCancellation = "late_cancellation";

    public static IReadOnlyList<string> All { get; } =
        typeof(ActionCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToArray();
}
