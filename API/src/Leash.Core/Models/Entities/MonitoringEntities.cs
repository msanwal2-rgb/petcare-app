using Leash.Core.Models.Dtos;

namespace Leash.Core.Models.Entities;

/// <summary>An <c>api_requests</c> row, with the caller's name and email joined in.</summary>
public class ApiRequestEntity
{
    public long Id { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string Method { get; set; } = "";
    public string RouteTemplate { get; set; } = "";
    public string Path { get; set; } = "";
    public string Query { get; set; } = "";
    public int Status { get; set; }
    public int DurationMs { get; set; }
    public long? RequestBytes { get; set; }
    public long? ResponseBytes { get; set; }
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public string? UserEmail { get; set; }
    public string? Ip { get; set; }
    public string UserAgent { get; set; } = "";
    public string Source { get; set; } = "";
    public string AppVersion { get; set; } = "";
    public string RequestId { get; set; } = "";

    public ApiRequestDto ToDto() => new(
        Id, OccurredAt, Method, RouteTemplate, Path, Query, Status, DurationMs, RequestBytes, ResponseBytes,
        // No foreign key onto users (006), so an id can outlive its row.
        UserId is null ? null : new MonitoringUserDto(UserId, UserName ?? "", UserEmail ?? ""),
        Ip, UserAgent, Source, AppVersion, RequestId);
}

/// <summary>One time bucket of API traffic, from the raw requests or the hourly summaries.</summary>
public class ApiSeriesRow
{
    public DateTimeOffset At { get; set; }
    public long Ok { get; set; }
    public long ClientErrors { get; set; }
    public long ServerErrors { get; set; }
    public long DurationSum { get; set; }
    public int DurationMax { get; set; }
    public long[] Buckets { get; set; } = [];
}

/// <summary>An <c>error_groups</c> row, with whoever resolved it joined in.</summary>
public class ErrorGroupEntity
{
    public string Fingerprint { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Title { get; set; } = "";
    public string ExceptionType { get; set; } = "";
    public string RouteTemplate { get; set; } = "";
    public string Status { get; set; } = "";
    public long EventCount { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public string? ResolvedBy { get; set; }
    public string? ResolvedByName { get; set; }
    public string? ResolvedByEmail { get; set; }

    public ErrorGroupDto ToDto() => new(
        Fingerprint, Origin, Title, ExceptionType, RouteTemplate, Status, EventCount, FirstSeenAt, LastSeenAt,
        ResolvedAt,
        ResolvedBy is null ? null : new MonitoringUserDto(ResolvedBy, ResolvedByName ?? "", ResolvedByEmail ?? ""));
}

/// <summary>An <c>error_events</c> row, with the user joined in.</summary>
public class ErrorEventEntity
{
    public long Id { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string Level { get; set; } = "";
    public string ExceptionType { get; set; } = "";
    public string Message { get; set; } = "";
    public string StackTrace { get; set; } = "";
    public string Method { get; set; } = "";
    public string RouteTemplate { get; set; } = "";
    public string Path { get; set; } = "";
    public int? Status { get; set; }
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public string? UserEmail { get; set; }
    public string? Ip { get; set; }
    public string UserAgent { get; set; } = "";
    public string Source { get; set; } = "";
    public string AppVersion { get; set; } = "";
    public string RequestId { get; set; } = "";
    public string? Metadata { get; set; }

    public ErrorEventDto ToDto() => new(
        Id, OccurredAt, Level, ExceptionType, Message, StackTrace, Method, RouteTemplate, Path, Status,
        UserId is null ? null : new MonitoringUserDto(UserId, UserName ?? "", UserEmail ?? ""),
        Ip, UserAgent, Source, AppVersion, RequestId,
        Metadata is null ? null : System.Text.Json.JsonDocument.Parse(Metadata).RootElement.Clone());
}

/// <summary>One route's traffic over a window, from the hourly summaries.</summary>
public class ApiRouteRow
{
    public string Method { get; set; } = "";
    public string Route { get; set; } = "";
    public long Requests { get; set; }
    public long ClientErrors { get; set; }
    public long ServerErrors { get; set; }
    public long DurationSum { get; set; }
    public int DurationMax { get; set; }
    public long[] Buckets { get; set; } = [];
}
