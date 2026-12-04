using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;

namespace Leash.Core.Models.Entities;

/// <summary>A row of <c>privacy_requests</c>, with the names the register shows joined in.</summary>
public sealed class PrivacyRequestEntity
{
    public string Id { get; set; } = "";
    public string? UserId { get; set; }
    public string ContactEmail { get; set; } = "";
    public string Type { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTimeOffset ReceivedAt { get; set; }
    public string IdentityStatus { get; set; } = IdentityStatuses.Unverified;
    public DateTimeOffset DueAt { get; set; }
    public DateTimeOffset? ExtendedAt { get; set; }
    public string ExtensionReason { get; set; } = "";
    public string? AssignedTo { get; set; }
    public string Status { get; set; } = PrivacyRequestStatuses.Open;
    public DateTimeOffset? RespondedAt { get; set; }
    public string Outcome { get; set; } = "";
    public DateTimeOffset? AvailableUntil { get; set; }
    public DateTimeOffset? DownloadedAt { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }

    // Joined, read-only.
    public string? UserName { get; set; }
    public string? UserEmail { get; set; }
    public string? AssignedName { get; set; }
    public DateTimeOffset? UserRestrictedAt { get; set; }
    public string[]? UserObjectedTo { get; set; }

    public bool Downloadable(DateTimeOffset now)
        => PrivacyRequestTypes.IsExport(Type) && Status == PrivacyRequestStatuses.Completed
           && AvailableUntil is { } until && until > now;

    public PrivacyRequestDto ToDto(DateTimeOffset now) => new(
        Id, Type, Channel, Details, ReceivedAt, DueAt, ExtendedAt, ExtensionReason, Status, RespondedAt, Outcome,
        AvailableUntil, DownloadedAt, Downloadable(now));

    public AdminPrivacyRequestDto ToAdminDto(DateTimeOffset now) => new(
        Id, UserId, UserName, UserEmail, ContactEmail, Type, Channel, Details, ReceivedAt, IdentityStatus, DueAt,
        ExtendedAt, ExtensionReason, AssignedTo, AssignedName, Status, RespondedAt, Outcome, AvailableUntil,
        DownloadedAt, CreatedBy, Status == PrivacyRequestStatuses.Open && DueAt < now,
        UserRestrictedAt, UserObjectedTo ?? []);
}

/// <summary>What the privacy pages need from the users row.</summary>
public sealed class PrivacySubjectEntity
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Status { get; set; } = "";
    public string? PasswordHash { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public string? PendingEmail { get; set; }
    public DateTimeOffset? RestrictedAt { get; set; }
    public string[] ObjectedTo { get; set; } = [];
}
