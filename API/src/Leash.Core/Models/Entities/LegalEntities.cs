namespace Leash.Core.Models.Entities;

/// <summary>A <c>legal_documents</c> row. <see cref="Body"/> is empty when a list query leaves it out.</summary>
public sealed class LegalDocumentEntity
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Language { get; set; } = "en";
    public int? Version { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Status { get; set; } = "";
    public string LegalReview { get; set; } = "";
    public string ApprovalReference { get; set; } = "";
    public bool MaterialChange { get; set; }
    public string ChangeSummary { get; set; } = "";
    public DateTimeOffset? EffectiveAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public string? CreatedByName { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string? PublishedBy { get; set; }
    public string? PublishedByName { get; set; }

    /// <summary>Acceptances (terms) or acknowledgements (notice) of this version; filled by the admin list.</summary>
    public int Recorded { get; set; }
}

public sealed class TermsAcceptanceEntity
{
    public string DocumentId { get; set; } = "";
    public string Kind { get; set; } = "";
    public int Version { get; set; }
    public string Title { get; set; } = "";
    public DateTimeOffset AcceptedAt { get; set; }
    public string Source { get; set; } = "";
    public int? ConfirmedMinimumAge { get; set; }
}

public sealed class NoticeAcknowledgementEntity
{
    public string DocumentId { get; set; } = "";
    public int Version { get; set; }
    public string Title { get; set; } = "";
    public DateTimeOffset ShownAt { get; set; }
    public DateTimeOffset AcknowledgedAt { get; set; }
    public string Source { get; set; } = "";
}

public sealed class ConsentEntity
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Purpose { get; set; } = "";
    public string? NoticeDocumentId { get; set; }
    public int? NoticeVersion { get; set; }
    public DateTimeOffset GrantedAt { get; set; }
    public string Source { get; set; } = "";
    public DateTimeOffset? WithdrawnAt { get; set; }
    public string? WithdrawalSource { get; set; }
}

public sealed class LegalOutstandingUserEntity
{
    public string UserId { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
}
