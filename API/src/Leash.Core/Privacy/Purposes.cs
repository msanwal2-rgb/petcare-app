namespace Leash.Core.Privacy;

/// <summary>
/// A processing purpose and its legal basis (GDPR_PLAN.md B2). Every basis is
/// <b>provisional</b> until the client's lawyer approves it; flip
/// <see cref="Approved"/> only on their written approval, and say where it is
/// recorded in <see cref="Basis"/>.
/// </summary>
public sealed record Purpose(
    string Id, string Name, string Basis, string Retention, string Recipients, bool Active = true, bool Approved = false)
{
    public override string ToString() => Id;
}

/// <summary>The purposes of GDPR_PLAN.md B2, by the ids the plan uses. A rule names them through these fields, so a typo does not compile.</summary>
public static class Purposes
{
    public static readonly Purpose P1 = new("P1", "Account, sign-in and sessions",
        "Art. 6(1)(b) contract", "account life, then erasure", "host; Google if the person signs in with Google");
    public static readonly Purpose P2 = new("P2", "Bookings and vet visits",
        "Art. 6(1)(b) contract", "GDPR_PLAN.md C3", "the provider booked");
    public static readonly Purpose P3 = new("P3", "Messaging between owner and provider",
        "Art. 6(1)(b) contract", "GDPR_PLAN.md C3", "the other party");
    public static readonly Purpose P4 = new("P4", "Pet profiles and health records",
        "Art. 6(1)(b) contract", "account life; vet-authored records per U6", "vets the owner books");
    public static readonly Purpose P5 = new("P5", "Store orders and delivery",
        "Art. 6(1)(b) contract; Art. 6(1)(c) legal obligation for invoices", "D3 (accountant, per document)", "host; carrier (not integrated)");
    public static readonly Purpose P6 = new("P6", "Payments, refunds and Leash Plus",
        "Art. 6(1)(b) contract, 6(1)(c) legal obligation; fraud prevention 6(1)(f)", "D3 (accountant)", "Stripe");
    public static readonly Purpose P7 = new("P7", "Adoption applications",
        "Art. 6(1)(b) steps before a contract, or 6(1)(f) (lawyer to choose)", "D6", "the shelter");
    public static readonly Purpose P8 = new("P8", "Reviews and ratings",
        "Art. 6(1)(f) legitimate interest; balancing test required", "D5", "public");
    public static readonly Purpose P9 = new("P9", "Provider verification",
        "Art. 6(1)(f) or 6(1)(c); an Art. 10 basis is needed if criminal-record data is processed (G15, U4)", "while a provider; lawyer after", "check vendor, if any (U4)");
    public static readonly Purpose P10 = new("P10", "Notifications and service email",
        "Art. 6(1)(b) contract", "D10", "Resend");
    public static readonly Purpose P11 = new("P11", "Security, abuse prevention and rate limits",
        "Art. 6(1)(f) legitimate interest", "GDPR_PLAN.md B6", "host");
    public static readonly Purpose P12 = new("P12", "Error monitoring and reliability",
        "Art. 6(1)(f) legitimate interest", "90 days (B6)", "host");
    public static readonly Purpose P13 = new("P13", "Business activity log and staff audit",
        "Art. 6(1)(f) legitimate interest; accountability (Art. 5(2))", "GDPR_PLAN.md B6", "host");
    public static readonly Purpose P14 = new("P14", "Admin business overview (leaderboards)",
        "Art. 6(1)(f) internal analysis; the right to object applies", "computed, not stored", "staff (admin)");
    public static readonly Purpose P15 = new("P15", "Location search",
        "Art. 6(1)(b) contract", "account life", "none");
    public static readonly Purpose P16 = new("P16", "Privacy requests and support",
        "Art. 6(1)(c) legal obligation", "D15", "host");
    public static readonly Purpose P19 = new("P19", "Terms, notice and consent records",
        "Art. 6(1)(b) contract (the terms accepted); Art. 6(1)(c) with Art. 5(2) and 7(1) accountability (the notice shown, consents)",
        "account life, then erasure (D18)", "host");
    public static readonly Purpose P17 = new("P17", "Marketing email (not active)",
        "Art. 6(1)(a) consent", "until withdrawn", "Resend", Active: false);
    public static readonly Purpose P18 = new("P18", "Optional non-essential cookies or analytics (not active)",
        "Art. 6(1)(a) consent (ePrivacy)", "per tool", "the tool", Active: false);

    /// <summary>Not personal-data processing: running the platform (catalogue, schema bookkeeping, aggregates).</summary>
    public static readonly Purpose Operations = new("OPS", "Running the platform (no personal data)",
        "not applicable", "as needed", "none", Approved: true);

    /// <summary>
    /// A disclosure no purpose needs — e.g. a third-party host learning a
    /// visitor's address because a page loads a font or picture from it. Phase 0
    /// used it for Google Fonts, Unsplash and user-typed image links (G5, G6);
    /// Phase 1 removed all three, so nothing uses it now. Kept so the next such
    /// finding is recorded honestly rather than given a purpose it does not have.
    /// </summary>
    public static readonly Purpose Unneeded = new("NONE", "No purpose needs this (to be removed)",
        "none — to be removed", "not applicable", "the third-party host");

    public static readonly IReadOnlyList<Purpose> All =
        [P1, P2, P3, P4, P5, P6, P7, P8, P9, P10, P11, P12, P13, P14, P15, P16, P17, P18, P19, Operations, Unneeded];
}
