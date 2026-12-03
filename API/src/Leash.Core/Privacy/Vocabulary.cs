namespace Leash.Core.Privacy;

// The words the personal data map is written in (GDPR_PLAN.md Part C).
// Plain enums, no behaviour: the map (PersonalDataMap) says what applies to
// each column and external location, the checks (PersonalDataChecks) hold it
// to account, and the generated records-of-processing document
// (PersonalDataDocument) reads it back in plain language.

/// <summary>What kind of data a location holds, by design (GDPR_PLAN.md C3, C4).</summary>
/// <remarks>
/// Kept distinct on purpose: health data about a person (Art. 9), criminal
/// offence data (Art. 10), credentials and confidential business data each
/// need different handling, and folding any two together loses that.
/// Free text that only <i>might</i> hold Art. 9 or Art. 10 data is
/// <see cref="Personal"/> with <see cref="MayContain"/> flags, not
/// <see cref="SpecialCategory"/>: nothing in Leash asks for it.
/// </remarks>
public enum DataClass
{
    /// <summary>Catalogue, plans, aggregates, schema bookkeeping. About no one.</summary>
    NotPersonal,

    /// <summary>Ordinary personal data: relates to an identified or identifiable person.</summary>
    Personal,

    /// <summary>GDPR Art. 9 by design (a person's health, etc.). Nothing in Leash today; animal health is not Art. 9.</summary>
    SpecialCategory,

    /// <summary>GDPR Art. 10: criminal convictions and offences, or the result of a check on them.</summary>
    CriminalOffence,

    /// <summary>Password hashes, token hashes. Never exported, never shown.</summary>
    Credential,

    /// <summary>Not personal, but restricted: provider product/price ids, stack traces, settings.</summary>
    ConfidentialBusiness,
}

/// <summary>Whose record it is, which decides what erasure does (GDPR_PLAN.md C1).</summary>
public enum RecordKind
{
    /// <summary>Only about the person (their profile, pets, notifications). Deleted or scrubbed.</summary>
    AccountOwner,

    /// <summary>A booking, a visit, a thread: the other party needs it. Kept, the erased person pseudonymized.</summary>
    SharedOperational,

    /// <summary>Orders, payments, refunds: kept for the statutory period (D3), finance only.</summary>
    LegalFinancial,

    /// <summary>Reviews, a vet's clinical notes, a shelter's decision: decided per record type.</summary>
    OthersRights,

    /// <summary>Not about a person: catalogue, aggregates, bookkeeping.</summary>
    NotApplicable,
}

/// <summary>What a data-subject request returns (GDPR_PLAN.md B4).</summary>
public enum ExportRule
{
    /// <summary>Not returned (credentials, internal keys, data that is not about the requester).</summary>
    None,

    /// <summary>Art. 15 access only: a copy, but not data the person "provided" for Art. 20.</summary>
    Access,

    /// <summary>Art. 15 access and Art. 20 portability: data the person provided, on contract or consent.</summary>
    AccessAndPortability,
}

/// <summary>What erasure does to a location (GDPR_PLAN.md C3). Phase 3 implements these; Phase 0 only declares them.</summary>
public enum ErasureRule
{
    /// <summary>The row goes.</summary>
    Delete,

    /// <summary>The value is overwritten with a neutral one on a row that stays (the <c>users</c> row today).</summary>
    Scrub,

    /// <summary>The person's own free text is emptied on a row that stays.</summary>
    Blank,

    /// <summary>The link to the person is kept but shown as "Deleted account".</summary>
    Pseudonymize,

    /// <summary>Kept for a legal retention period (D3), then erased.</summary>
    RetainLegal,

    /// <summary>Left to its own short expiry (logs, rate-limit windows).</summary>
    ExpireOnly,

    /// <summary>Kept with the row: it carries no personal data, or the row's own rule covers it.</summary>
    Keep,

    /// <summary>Not personal data.</summary>
    NotApplicable,
}

/// <summary>
/// What a value looks like — the reason <see cref="PersonalDataRule.FreeText"/>
/// can be checked rather than trusted. Every column must declare one that fits
/// its database type (PersonalDataChecks).
/// </summary>
public enum Shape
{
    /// <summary>A row key, a foreign key, or an id at a provider.</summary>
    Id,

    /// <summary>One of a fixed set of values, chosen by code (or a list of them).</summary>
    Enum,

    /// <summary>A number: money, counts, ratings, coordinates.</summary>
    Number,

    /// <summary>A yes/no.</summary>
    Flag,

    /// <summary>A timestamp or a calendar date.</summary>
    Time,

    /// <summary>A short structured value a person enters or the system derives: a name, email, phone, city, postcode, licence number, IP address.</summary>
    Value,

    /// <summary>A web address.</summary>
    Url,

    /// <summary>A hash or token: a credential or a pseudonymous key.</summary>
    Secret,

    /// <summary>Prose. May name other people or reveal health; never treated as anonymous.</summary>
    FreeText,

    /// <summary>A JSON document. Treated as free text: it can carry anything.</summary>
    Json,
}

/// <summary>What free text or a document might hold that was never asked for.</summary>
[Flags]
public enum MayContain
{
    Nothing = 0,

    /// <summary>Names, contact details or circumstances of people other than the subject.</summary>
    OtherPeople = 1,

    /// <summary>The health of a person (Art. 9), entered incidentally — "my back is bad, please walk her slowly".</summary>
    HealthOfAPerson = 2,

    /// <summary>Criminal offence data (Art. 10), e.g. a staff note on a background check (U4).</summary>
    CriminalOffence = 4,
}

/// <summary>Whose data it is (GDPR_PLAN.md B2 "Subjects").</summary>
public enum Subject
{
    Owner,
    Guest,
    Caretaker,
    Vet,
    Shelter,
    Applicant,
    Staff,
    Visitor,

    /// <summary>Someone who is not a user: a pet's vet named by its owner, a household member, a delivery recipient.</summary>
    ThirdParty,
}
