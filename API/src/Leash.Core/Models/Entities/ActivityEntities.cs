using System.Text.Json;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Services.Interfaces;

namespace Leash.Core.Models.Entities;

/// <summary>One <c>activity_events</c> row on its way in.</summary>
public sealed record ActivityRow(
    DateTimeOffset OccurredAt,
    string? ActorUserId,
    string? ActorRole,
    string Action,
    string Category,
    string TargetType,
    string TargetId,
    string? SubjectUserId,
    string Summary,
    string? MetadataJson,
    string? Ip,
    string Source,
    string RequestId);

/// <summary>An <c>activity_events</c> row with both people's current names and emails joined in.</summary>
public class ActivityEventEntity
{
    public long Id { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string? ActorUserId { get; set; }
    public string? ActorName { get; set; }
    public string? ActorEmail { get; set; }
    public string ActorRole { get; set; } = "";
    public string Action { get; set; } = "";
    public string Category { get; set; } = "";
    public string TargetType { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string? SubjectUserId { get; set; }
    public string? SubjectName { get; set; }
    public string? SubjectEmail { get; set; }
    public string Summary { get; set; } = "";
    public string? Metadata { get; set; }
    public string? Ip { get; set; }
    public string Source { get; set; } = "";
    public string RequestId { get; set; } = "";

    public ActivityEventDto ToDto() => new(
        Id, OccurredAt,
        // No foreign key onto users (006): an id can outlive its row.
        ActorUserId is null ? null : new MonitoringUserDto(ActorUserId, ActorName ?? "", ActorEmail ?? ""),
        ActorRole, Action, Category,
        ActivityActions.Find(Action)?.Label ?? Action,
        TargetType, TargetId,
        SubjectUserId is null ? null : new MonitoringUserDto(SubjectUserId, SubjectName ?? "", SubjectEmail ?? ""),
        ActivityText.Render(Summary, ActorName, SubjectName, ActorUserId is null),
        Metadata is null ? null : JsonDocument.Parse(Metadata).RootElement.Clone(),
        Ip, Source, RequestId);
}
