namespace Leash.Core.Privacy;

/// <summary>Who has to settle a decision or an open question.</summary>
public enum DecidedBy { Client, Lawyer, Accountant, Investigation }

/// <summary>
/// A decision the map depends on (GDPR_PLAN.md B1, B3) or an assumption still
/// to be investigated (A4). A rule that depends on an open one is provisional;
/// it records the recommended default meanwhile, so nothing blocks on it.
/// </summary>
public sealed record Decision(string Id, string Title, string RecommendedDefault, DecidedBy By, bool Open = true)
{
    public override string ToString() => Id;
}

/// <summary>The decisions and assumptions of GDPR_PLAN.md, by the ids the plan uses.</summary>
public static class Decisions
{
    // B1 — roles [Lawyer]
    public static readonly Decision B1Vets = new("B1-vets", "Vets: independent controllers of clinical records with Leash as processor, or Leash controller",
        "recommended: Leash is the controller of the pet's health record and deletes it with the owner's pets; a vet keeps the record the law requires in their own system, and the terms say Leash is not it", DecidedBy.Lawyer);
    public static readonly Decision B1Shelters = new("B1-shelters", "Shelters: independent controllers of adoption decisions, or Leash processor",
        "recommended: independent controllers of their own records; Leash controls the application while it is on the platform", DecidedBy.Lawyer);

    // B3 — client decisions
    public static readonly Decision D1 = new("D1", "Deletion timing", "the person chooses now or 7 days; restricted at once; finished within one month", DecidedBy.Client, Open: false);
    public static readonly Decision D2 = new("D2", "What blocks self-service deletion", "live bookings, undelivered orders, active Leash Plus, open applications, refunds in progress", DecidedBy.Client, Open: false);
    public static readonly Decision D3 = new("D3", "Financial records of a deleted account", "recommended: invoice and payment data only, finance staff only, for each country's minimum, set per country and document type (Germany 8 years for invoices, 10 for ledgers)", DecidedBy.Accountant);
    public static readonly Decision D4 = new("D4", "A deleted account's messages", "bodies become \"Message deleted\"; the other party keeps the thread", DecidedBy.Client, Open: false);
    public static readonly Decision D5 = new("D5", "A deleted account's reviews", "comment deleted, star rating kept without author", DecidedBy.Client, Open: false);
    public static readonly Decision D6 = new("D6", "Adoption applications", "answers erased 6 months after the decision and at deletion; outcome kept per U7", DecidedBy.Client, Open: false);
    public static readonly Decision D7 = new("D7", "Activity log retention", "per-category periods (B6) instead of forever", DecidedBy.Client, Open: false);
    public static readonly Decision D8 = new("D8", "Inactive accounts", "warning after 3 years without sign-in, erased 30 days later", DecidedBy.Client, Open: false);
    public static readonly Decision D9 = new("D9", "Unclaimed guest accounts", "erased 90 days after their last booking or visit ends", DecidedBy.Client, Open: false);
    public static readonly Decision D10 = new("D10", "Notifications", "deleted after 12 months", DecidedBy.Client, Open: false);
    public static readonly Decision D11 = new("D11", "Export format", "access: HTML + JSON; portability: JSON", DecidedBy.Client);
    public static readonly Decision D12 = new("D12", "Processors and regions", "all in the EU/EEA where available", DecidedBy.Client);
    public static readonly Decision D13 = new("D13", "Marketing email", "none for now", DecidedBy.Client);
    public static readonly Decision D14 = new("D14", "Backups", "encrypted, EU/EEA, 35 days, deletions replayed on restore", DecidedBy.Client, Open: false);
    public static readonly Decision D15 = new("D15", "Privacy request records", "kept 3 years after closing", DecidedBy.Lawyer);
    public static readonly Decision D16 = new("D16", "Minimum age", "18, confirmed by a checkbox", DecidedBy.Lawyer);
    public static readonly Decision D18 = new("D18", "Acceptance and consent records after an account is deleted",
        "recommended: deleted with the account; the lawyer may keep terms acceptances as evidence for the limitation period", DecidedBy.Lawyer);
    public static readonly Decision D17 = new("D17", "Owner coordinates", "rounded to about 1 km", DecidedBy.Client, Open: false);

    // B6 — log retention [Client + Lawyer]
    public static readonly Decision B6 = new("B6", "Retention by log category", "security 12 months, activity 24 months, admin 6 years, requests 30 days, errors 90 days, webhooks 30 days", DecidedBy.Client);

    // A4 — assumptions to investigate
    public static readonly Decision U1 = new("U1", "Production host, database, backups and their regions", "not chosen yet", DecidedBy.Investigation);
    public static readonly Decision U2 = new("U2", "Resend sending region and subprocessors", "EU region to be set (Phase 1)", DecidedBy.Investigation);
    public static readonly Decision U3 = new("U3", "Stripe contracting entity and role per purpose", "processor for payments, controller for its own fraud and legal duties", DecidedBy.Investigation);
    public static readonly Decision U4 = new("U4", "Who performs caretaker background checks and what is kept", "unknown; the app stores only a status and a staff note", DecidedBy.Investigation);
    public static readonly Decision U5 = new("U5", "Where the team accesses production from", "unknown", DecidedBy.Investigation);
    public static readonly Decision U6 = new("U6", "Vets' duty to keep clinical records, per country", "recommended: the duty is the vet's, in their own records; Leash keeps only the pseudonymized appointment", DecidedBy.Investigation);
    public static readonly Decision U7 = new("U7", "Shelters' duty to keep adopter identity, per country", "recommended: the duty is the shelter's, in their own records; Leash keeps only the pseudonymized outcome", DecidedBy.Investigation);
    public static readonly Decision U8 = new("U8", "Infrastructure logs and their retention", "IIS W3C logs on by default and never deleted; tunnel logs unknown", DecidedBy.Investigation);
    public static readonly Decision U9 = new("U9", "Staff exports of personal data outside the app", "unknown; the app has no export feature", DecidedBy.Investigation);

    public static readonly IReadOnlyList<Decision> All =
    [
        B1Vets, B1Shelters,
        D1, D2, D3, D4, D5, D6, D7, D8, D9, D10, D11, D12, D13, D14, D15, D16, D17, D18, B6,
        U1, U2, U3, U4, U5, U6, U7, U8, U9,
    ];
}
