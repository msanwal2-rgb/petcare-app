using System.Text.Json;

namespace Leash.Core.Models.Dtos;

// ── The error log (STATUS §3-MON, Phase 2) ───────────────────────────────

/// <summary>
/// One error as it was caught — by the API's exception handler, the logger,
/// or a browser's report — on its way to <c>error_events</c>. Raw: the
/// error log scrubs it (<c>ErrorScrubber</c>) and fingerprints it
/// (<c>ErrorFingerprint</c>) off the request path before anything is stored.
/// </summary>
/// <param name="RouteTemplate">The route template inside a request; the logger category outside one; the page's template for a browser.</param>
public sealed record ErrorRecord(
    DateTimeOffset OccurredAt,
    string Origin,
    string Level,
    string ExceptionType,
    string Message,
    string StackTrace,
    string Method,
    string RouteTemplate,
    string Path,
    int? Status,
    string? UserId,
    string? Ip,
    string UserAgent,
    string Source,
    string AppVersion,
    string RequestId,
    IReadOnlyDictionary<string, string>? Metadata);

/// <summary>A batch's contribution to one <c>error_groups</c> row.</summary>
public sealed record ErrorGroupDelta(
    string Fingerprint,
    string Origin,
    string Title,
    string ExceptionType,
    string Route,
    long Count,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt);

/// <summary>An occurrence ready for <c>error_events</c>: scrubbed, cut short and fingerprinted.</summary>
public sealed record ErrorEventWrite(
    string Fingerprint,
    DateTimeOffset OccurredAt,
    string Origin,
    string Level,
    string ExceptionType,
    string Message,
    string StackTrace,
    string Method,
    string Route,
    string Path,
    int? Status,
    string? UserId,
    string? Ip,
    string UserAgent,
    string Source,
    string AppVersion,
    string RequestId,
    string? Metadata);

/// <summary>
/// <c>POST /client-errors</c> — what the web app sends when it crashes.
/// Public (a crash can happen signed out), rate-limited, and scrubbed like
/// every other error before it is kept.
/// </summary>
public sealed class ClientErrorReport
{
    public string? Message { get; set; }

    /// <summary>The error's name: TypeError, ChunkLoadError…</summary>
    public string? Name { get; set; }

    public string? Stack { get; set; }

    /// <summary>React's component stack, when an error boundary caught it.</summary>
    public string? ComponentStack { get; set; }

    /// <summary>The page it happened on: a path starting with "/", with its query.</summary>
    public string? Page { get; set; }

    public string? AppVersion { get; set; }
}

/// <summary><c>GET /admin/monitoring/errors</c> — the problems, last seen first.</summary>
public sealed class ErrorGroupQuery
{
    public string? Status { get; set; }
    public string? Origin { get; set; }

    /// <summary>Text the title contains.</summary>
    public string? Q { get; set; }

    /// <summary>Last seen at or after.</summary>
    public DateTimeOffset? From { get; set; }

    /// <summary>Last seen before.</summary>
    public DateTimeOffset? To { get; set; }

    public string? Cursor { get; set; }
    public int? Limit { get; set; }
}

/// <summary><c>GET /admin/monitoring/errors/{fingerprint}</c> — a page of its occurrences, newest first.</summary>
public sealed class ErrorEventQuery
{
    public string? Cursor { get; set; }
    public int? Limit { get; set; }
}

/// <summary><c>PATCH /admin/monitoring/errors/{fingerprint}</c>.</summary>
public sealed class ErrorStatusRequest
{
    /// <summary>open, resolved or ignored.</summary>
    public string? Status { get; set; }
}

public sealed record ErrorGroupDto(
    string Fingerprint,
    string Origin,
    string Title,
    string ExceptionType,
    string Route,
    string Status,
    long EventCount,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt,
    DateTimeOffset? ResolvedAt,
    MonitoringUserDto? ResolvedBy);

/// <summary>Last seen first; the total stops at 10,000, like the request log.</summary>
public sealed record ErrorGroupPage(ErrorGroupDto[] Items, string? NextCursor, int Total, bool TotalCapped);

public sealed record ErrorEventDto(
    long Id,
    DateTimeOffset OccurredAt,
    string Level,
    string ExceptionType,
    string Message,
    string StackTrace,
    string Method,
    string Route,
    string Path,
    int? Status,
    MonitoringUserDto? User,
    string? Ip,
    string UserAgent,
    string Source,
    string AppVersion,
    string RequestId,
    JsonElement? Metadata);

/// <param name="UsersAffected">Distinct signed-in users among every occurrence still kept.</param>
public sealed record ErrorGroupDetailDto(
    ErrorGroupDto Group, int UsersAffected, ErrorEventDto[] Events, string? NextCursor);
