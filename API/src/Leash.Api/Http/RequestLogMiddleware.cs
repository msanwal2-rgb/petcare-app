using System.Diagnostics;
using Leash.Api.Auth;
using Leash.Core.Models.Dtos;
using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;
using Microsoft.AspNetCore.Routing;

namespace Leash.Api.Http;

/// <summary>
/// Records every API call into the request log (STATUS §3-MON, Phase 1).
///
/// Runs straight after <c>UseForwardedHeaders</c>, so it times the whole
/// pipeline and sees the resolved caller address. It hands the record to
/// <see cref="IApiRequestLog"/>'s queue and returns — it never waits on the
/// database; <c>Jobs/RequestLogWriter</c> writes in batches.
///
/// ── What it records ──
///
/// Only <c>/api/*</c>, never <c>OPTIONS</c> (browser preflights) — so not
/// <c>/health</c>, Swagger or static files. The route <b>template</b>
/// (<c>/api/v1/pets/{id}</c>) beside the path, so calls group by endpoint. The
/// user from the session the pipeline resolved.
///
/// ── What it never records ──
///
/// Request or response bodies, cookies, the <c>Authorization</c> header, and
/// the value of any query parameter whose name looks secret or personal
/// (<see cref="QueryRedaction"/>). Long fields are cut short.
/// </summary>
public sealed class RequestLogMiddleware(RequestDelegate next, IApiRequestLog log, IConfiguration config)
{
    private const int MaxPath = 512;
    private const int MaxUserAgent = 512;

    private readonly bool _enabled = config.GetValue("Telemetry:Requests:Enabled", true);

    public async Task InvokeAsync(HttpContext http)
    {
        if (!_enabled
            || !http.Request.Path.StartsWithSegments("/api")
            || HttpMethods.IsOptions(http.Request.Method))
        {
            await next(http);
            return;
        }

        var occurredAt = Ids.Now();
        var started = Stopwatch.GetTimestamp();
        var threw = false;

        try
        {
            await next(http);
        }
        catch
        {
            threw = true;
            throw;
        }
        finally
        {
            try
            {
                log.TryEnqueue(Capture(http, occurredAt, Stopwatch.GetElapsedTime(started), threw));
            }
            catch
            {
                // Logging a request must never be the thing that fails it.
            }
        }
    }

    private static ApiRequestRecord Capture(HttpContext http, DateTimeOffset occurredAt, TimeSpan elapsed, bool threw)
    {
        var request = http.Request;
        var response = http.Response;

        // A caller that hung up first gets nginx's 499, "client closed" — checked
        // before the exception, because hanging up surfaces as one (the request's
        // cancellation) and is not a server fault: the browser navigating away
        // mid-request would otherwise read as a 500. Anything else that escaped
        // before the response began is the 500 the client was sent.
        var status = http.RequestAborted.IsCancellationRequested && !response.HasStarted ? 499
            : threw && !response.HasStarted ? StatusCodes.Status500InternalServerError
            : response.StatusCode;

        var route = http.GetEndpoint() is RouteEndpoint endpoint && endpoint.RoutePattern.RawText is { } raw
            ? "/" + raw.TrimStart('/')
            : "";

        var path = request.Path.Value ?? "";
        var agent = request.Headers.UserAgent.FirstOrDefault() ?? "";

        return new ApiRequestRecord(
            occurredAt,
            request.Method.ToUpperInvariant(),
            route,
            path.Length > MaxPath ? path[..MaxPath] : path,
            QueryRedaction.Redact(request.QueryString.Value),
            status,
            (int)Math.Min(int.MaxValue, Math.Round(elapsed.TotalMilliseconds)),
            request.ContentLength,
            response.ContentLength,
            http.User.UserId(),
            ClientIp.Of(http),
            agent.Length > MaxUserAgent ? agent[..MaxUserAgent] : agent,
            ClientSource.Detect(request.Headers),
            ClientSource.AppVersion(request.Headers),
            http.TraceIdentifier);
    }
}

/// <summary>
/// The query string as the request log stores it: the value of any parameter
/// whose name looks like a secret or personal data replaced by
/// <c>[redacted]</c>, long values cut short, the whole capped at 1,024
/// characters. A denylist by name, matched anywhere in it (<c>apiKey</c>,
/// <c>resetToken</c>, <c>ownerEmail</c>) — a name we did not think of stays
/// visible, so the list errs wide.
/// </summary>
public static class QueryRedaction
{
    public const string Redacted = "[redacted]";
    private const int MaxValue = 200;
    private const int MaxQuery = 1_024;

    private static readonly string[] SensitiveNameParts =
    [
        "token", "pass", "secret", "code", "state", "key", "sig", "auth", "session",
        "cookie", "jwt", "otp", "email", "phone",
    ];

    public static string Redact(string? query)
    {
        if (string.IsNullOrEmpty(query) || query == "?") return "";

        var parts = query.TrimStart('?').Split('&');
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            var equals = part.IndexOf('=');
            var name = equals < 0 ? part : part[..equals];
            var decoded = Uri.UnescapeDataString(name.Replace('+', ' ')).ToLowerInvariant();

            if (SensitiveNameParts.Any(decoded.Contains))
                parts[i] = name + "=" + Redacted;
            else if (equals >= 0 && part.Length - equals - 1 > MaxValue)
                parts[i] = part[..(equals + 1 + MaxValue)] + "…";
        }

        var joined = string.Join('&', parts);
        return joined.Length > MaxQuery ? joined[..MaxQuery] : joined;
    }
}
