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
