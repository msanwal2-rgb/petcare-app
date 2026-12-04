namespace Leash.Core.Models.Enums;

/// <summary>The rights a request asks for (GDPR Art. 15–21; GDPR_PLAN.md Phase 4).</summary>
public static class PrivacyRequestTypes
{
    /// <summary>Art. 15: a copy of everything held, with why and for how long.</summary>
    public const string Access = "access";

    /// <summary>Art. 20: what the person provided, machine-readable.</summary>
    public const string Portability = "portability";

    /// <summary>Art. 16: something held about them is wrong. Most of it they can fix themselves; this is for the rest.</summary>
    public const string Rectification = "rectification";

    /// <summary>Art. 17. A person with an account deletes it themselves (Phase 3); this is the request by another channel.</summary>
    public const string Erasure = "erasure";

    /// <summary>Art. 18: stop using it, beyond keeping it, while something is settled.</summary>
    public const string Restriction = "restriction";

    /// <summary>Art. 21: object to processing on legitimate interest (P11–P14).</summary>
    public const string Objection = "objection";

    public static readonly string[] All = [Access, Portability, Rectification, Erasure, Restriction, Objection];

    /// <summary>What a person can ask for from their account. Erasure has its own page.</summary>
    public static readonly string[] SelfService = [Access, Portability, Rectification, Restriction, Objection];

    /// <summary>Answered with a download, made at once for a signed-in person.</summary>
    public static bool IsExport(string type) => type is Access or Portability;
}

public static class PrivacyChannels
{
    public const string SelfService = "self_service";
    public const string Email = "email";
    public const string Phone = "phone";
    public const string Post = "post";
    public const string InPerson = "in_person";

    /// <summary>What staff record a request as having come by.</summary>
    public static readonly string[] Staff = [Email, Phone, Post, InPerson];
}

public static class PrivacyRequestStatuses
{
    public const string Open = "open";
    public const string Completed = "completed";
    public const string Refused = "refused";
    public const string Withdrawn = "withdrawn";
}

/// <summary>Whether the requester has been shown to be the person the data is about.</summary>
public static class IdentityStatuses
{
    public const string Unverified = "unverified";
    public const string Verified = "verified";
    public const string Failed = "failed";
}

/// <summary>The purposes a person can object to: those on legitimate interest (GDPR_PLAN.md B2).</summary>
public static class ObjectablePurposes
{
    public static readonly string[] All = ["P11", "P12", "P13", "P14"];
}

/// <summary>Art. 12(3): answer within one month; extendable by two more, with reasons, told to the person.</summary>
public static class PrivacyDeadlines
{
    /// <summary>How long a prepared download stays available.</summary>
    public static readonly TimeSpan DownloadWindow = TimeSpan.FromDays(7);

    /// <summary>One calendar month after receipt.</summary>
    public static DateTimeOffset Due(DateTimeOffset receivedAt) => receivedAt.ToUniversalTime().AddMonths(1);

    /// <summary>The latest an extension can move it to: three months after receipt.</summary>
    public static DateTimeOffset Extended(DateTimeOffset receivedAt) => receivedAt.ToUniversalTime().AddMonths(3);
}
