using System.Text.RegularExpressions;
using Leash.Api.Auth;
using Leash.Core.Models.Enums;
using Leash.Core.Services.Interfaces;

namespace Leash.Api.Http;

/// <summary>
/// Which client a request came from — web, iOS, Android — for the monitoring
/// logs (STATUS §3-MON). <b>Reported, never trusted</b>: nothing is granted on
/// it, so a faked value only mislabels a chart.
///
/// ── Native apps say so ──
///
/// <c>X-Leash-Platform: ios | android | web</c> and
/// <c>X-Leash-App-Version</c>. Anything not on that list reads as
/// <c>unknown</c> rather than being stored as typed. A native client from
/// before the header still sends <c>X-Leash-Client: mobile</c>, read as
/// <c>mobile</c>.
///
/// ── The web app does not ──
///
/// On purpose. The SPA is a separate origin, and its GETs carry no custom
/// header, which makes them "simple" requests that need no CORS preflight. One
/// custom header on every call would add a preflight round trip to every new
/// URL the app fetches. A browser is recognised instead by the headers every
/// browser sends on its own: <c>Origin</c>, <c>Sec-Fetch-Mode</c>,
/// <c>Referer</c>.
/// </summary>
public static partial class ClientSource
{
    public const string PlatformHeader = "X-Leash-Platform";
    public const string AppVersionHeader = "X-Leash-App-Version";

    public static string Detect(IHeaderDictionary headers)
    {
        var platform = headers[PlatformHeader].FirstOrDefault()?.Trim();
        if (!string.IsNullOrEmpty(platform))
        {
            return platform.ToLowerInvariant() switch
            {
                ClientSources.Web => ClientSources.Web,
                ClientSources.Ios => ClientSources.Ios,
                ClientSources.Android => ClientSources.Android,
                _ => ClientSources.Unknown,
            };
        }

        if (string.Equals(headers[ClientKind.Header].FirstOrDefault(), ClientKind.Mobile,
                StringComparison.OrdinalIgnoreCase))
            return ClientSources.Mobile;

        if (headers.ContainsKey("Origin") || headers.ContainsKey("Sec-Fetch-Mode") || headers.ContainsKey("Referer"))
            return ClientSources.Web;

        return ClientSources.Unknown;
    }

    /// <summary>The app's version when it looks like one (<c>1.4.2</c>, <c>2.0.0-beta+7</c>); otherwise empty.</summary>
    public static string AppVersion(IHeaderDictionary headers)
    {
        var version = headers[AppVersionHeader].FirstOrDefault()?.Trim();
        return version is { Length: > 0 } && VersionShape().IsMatch(version) ? version : "";
    }

    [GeneratedRegex(@"^[0-9A-Za-z][0-9A-Za-z.+\-]{0,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionShape();
}

/// <summary>
/// <see cref="IRequestContext"/> for the current HTTP request. A singleton
/// over <see cref="IHttpContextAccessor"/>, so the singleton services in
/// <c>Leash.Core</c> can take it; outside a request it reads as the system.
/// </summary>
public sealed class HttpRequestContext(IHttpContextAccessor accessor) : IRequestContext
{
    private const int MaxUserAgent = 512;

    public string? Ip => accessor.HttpContext is { } http ? ClientIp.Of(http) : null;

    public string Source => accessor.HttpContext is { } http
        ? ClientSource.Detect(http.Request.Headers)
        : ClientSources.System;

    public string AppVersion => accessor.HttpContext is { } http
        ? ClientSource.AppVersion(http.Request.Headers)
        : "";

    public string RequestId => accessor.HttpContext?.TraceIdentifier ?? "";

    public string UserAgent
    {
        get
        {
            var agent = accessor.HttpContext?.Request.Headers.UserAgent.FirstOrDefault() ?? "";
            return agent.Length > MaxUserAgent ? agent[..MaxUserAgent] : agent;
        }
    }
}
