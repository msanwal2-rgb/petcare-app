using Leash.Core.Models.Enums;

namespace Leash.Core.Services.Interfaces;

/// <summary>
/// Who is calling and from where, for the monitoring logs (STATUS §3-MON):
/// the activity log stamps every action with it, and the error log every
/// failure.
///
/// <c>Leash.Core</c> never sees an <c>HttpContext</c> (ARCHITECTURE §1), so the
/// API supplies this as plain values — <c>Leash.Api/Http/HttpRequestContext</c>
/// — and everything else (the service tests, a background job) gets
/// <see cref="SystemRequestContext"/>.
///
/// <b>None of it is for authorization.</b> The address is resolved through the
/// trusted proxies (Network:TrustedProxies) and the source is whatever the
/// client reported; both are for reading a log, not for deciding anything.
/// </summary>
public interface IRequestContext
{
    /// <summary>The caller's address, or null outside a request.</summary>
    string? Ip { get; }

    /// <summary>One of <see cref="ClientSources"/>.</summary>
    string Source { get; }

    /// <summary>The native app's version, or empty.</summary>
    string AppVersion { get; }

    /// <summary>The request's trace identifier, linking a log row to its API call; empty outside a request.</summary>
    string RequestId { get; }

    /// <summary>The user agent, truncated; empty outside a request.</summary>
    string UserAgent { get; }
}

/// <summary>The context of work no request started: a job, a test.</summary>
public sealed class SystemRequestContext : IRequestContext
{
    public string? Ip => null;
    public string Source => ClientSources.System;
    public string AppVersion => "";
    public string RequestId => "";
    public string UserAgent => "";
}
