using Leash.Api.Auth;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Services.Interfaces;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Routing;

namespace Leash.Api.Http;

/// <summary>
/// Where errors are caught for the error log (STATUS §3-MON, Phase 2). Three
/// ways in, one queue (<see cref="IErrorLog"/>), and everything scrubbed and
/// fingerprinted at flush, off the request path:
///
/// <list type="bullet">
/// <item><see cref="ApiExceptionHandler"/> — an exception that escapes a request.</item>
/// <item><see cref="ErrorLogLoggerProvider"/> — anything logged at Error or Critical,
/// chiefly the background jobs, which have no request to escape from.</item>
/// <item><c>ClientErrorsController</c> — the browser's own crashes.</item>
/// </list>
/// </summary>
public static class ErrorCapture
{
    private const int MaxUserAgent = 512;

    /// <summary>An error inside the current request, with everything the request knows about the caller.</summary>
    public static ErrorRecord FromRequest(
        HttpContext http, string level, string exceptionType, string message, string stackTrace,
        int? status, Endpoint? endpoint = null)
    {
        var request = http.Request;
        var route = (endpoint ?? http.GetEndpoint()) is RouteEndpoint re && re.RoutePattern.RawText is { } raw
            ? "/" + raw.TrimStart('/')
            : "";
        var agent = request.Headers.UserAgent.FirstOrDefault() ?? "";
        var query = QueryRedaction.Redact(request.QueryString.Value);

        return new ErrorRecord(
            Ids.Now(), ErrorOrigins.Server, level, exceptionType, message, stackTrace,
            request.Method, route,
            (request.Path.Value ?? "") + (query.Length > 0 ? "?" + query : ""),
            status, http.User.UserId(), ClientIp.Of(http),
            agent.Length > MaxUserAgent ? agent[..MaxUserAgent] : agent,
            ClientSource.Detect(request.Headers), ClientSource.AppVersion(request.Headers),
            http.TraceIdentifier, null);
    }

    /// <summary>
    /// A page's path as a template: any segment with a digit in it becomes
    /// <c>{id}</c>, so <c>/booking/b12</c> and <c>/booking/b13</c> are one page
    /// — and one problem — not two.
    /// </summary>
    public static string PageTemplate(string path)
        => string.Join('/', path.Split('/').Select(s => s.Any(char.IsDigit) ? "{id}" : s));

    /// <summary>
    /// Inside this scope nothing logged is captured. The error log's own
    /// writer runs its flushes in one, so a database outage cannot feed the
    /// error log errors about writing the error log.
    /// </summary>
    public static IDisposable Suppress()
    {
        var before = Suppressed.Value;
        Suppressed.Value = true;
        return new Restore(before);
    }

    internal static readonly AsyncLocal<bool> Suppressed = new();

    private sealed class Restore(bool before) : IDisposable
    {
        public void Dispose() => Suppressed.Value = before;
    }
}

/// <summary>
/// <c>UseExceptionHandler</c>'s handler: an exception that escaped a request
/// is recorded, and the caller gets a 500 <b>in the error envelope</b> — which
/// before Phase 2 they did not — with the request id to quote. Nothing about
/// the exception itself goes back to the caller.
///
/// A caller that hung up is not an error: ASP.NET answers those with 499
/// before this runs, and the check here is the belt to that (the Phase 1
/// walk recorded two aborted requests as 500s; HANDOFF §0).
/// </summary>
public static class ApiExceptionHandler
{
    public const string Message = "Something went wrong on our side. It has been recorded; if it keeps happening, quote the reference.";

    public static async Task HandleAsync(HttpContext http)
    {
        var feature = http.Features.Get<IExceptionHandlerFeature>();

        if (http.RequestAborted.IsCancellationRequested)
        {
            if (!http.Response.HasStarted) http.Response.StatusCode = 499;
            return;
        }

        if (feature is not null)
        {
            try
            {
                var e = feature.Error;
                http.RequestServices.GetRequiredService<IErrorLog>().TryEnqueue(ErrorCapture.FromRequest(
                    http, "error", e.GetType().FullName ?? e.GetType().Name, e.Message, e.ToString(),
                    StatusCodes.Status500InternalServerError, feature.Endpoint));
            }
            catch
            {
                // Recording the error must never be what stops the answer.
            }
        }

        http.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await http.Response.WriteAsJsonAsync(new Dictionary<string, object?>
        {
            ["error"] = Message,
            ["requestId"] = http.TraceIdentifier,
        });
    }
}

/// <summary>
/// Captures what is logged at Error or Critical into the error log — the jobs,
/// the outbox, webhook handling, anything that fails with no request to throw
/// through. Inside a request it is an error of that request (origin
/// <c>server</c>, the route); outside one it is a <c>job</c>, filed under its
/// logger category.
///
/// Skipped: the exception handler's own "unhandled exception" line (the
/// handler has already recorded it — no duplicates), the developer page's,
/// and anything logged inside <see cref="ErrorCapture.Suppress"/>.
/// <c>Telemetry:Errors:Enabled=false</c> turns capture off.
/// </summary>
public sealed class ErrorLogLoggerProvider(IServiceProvider services, IConfiguration config) : ILoggerProvider
{
    private static readonly string[] SkippedCategories =
    [
        "Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware",
        "Microsoft.AspNetCore.Diagnostics.DeveloperExceptionPageMiddleware",
    ];

    private readonly bool _enabled = config.GetValue("Telemetry:Errors:Enabled", true);

    [ThreadStatic] private static bool _capturing;

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, this);

    public void Dispose() { }

    private bool Wants(string category, LogLevel level)
        => _enabled && level >= LogLevel.Error && !SkippedCategories.Contains(category);

    private void Capture(string category, LogLevel level, string message, Exception? exception)
    {
        // Resolving the log or the accessor can itself log; never recurse.
        if (_capturing || ErrorCapture.Suppressed.Value) return;
        _capturing = true;
        try
        {
            var errors = services.GetService<IErrorLog>();
            if (errors is null) return;

            var type = exception?.GetType().FullName ?? "";
            var text = exception is null ? message : $"{message}\n{exception.Message}";
            var stack = exception?.ToString() ?? "";
            var levelName = level == LogLevel.Critical ? "critical" : "error";

            var http = services.GetService<IHttpContextAccessor>()?.HttpContext;
            var record = http is not null
                ? ErrorCapture.FromRequest(http, levelName, type, text, stack, status: null)
                : new ErrorRecord(
                    Ids.Now(), ErrorOrigins.Job, levelName, type, text, stack, "", category, "", null,
                    null, null, "", ClientSources.System, "", "", null);

            errors.TryEnqueue(record);
        }
        catch
        {
            // A logger that throws takes the caller down with it.
        }
        finally
        {
            _capturing = false;
        }
    }

    private sealed class CapturingLogger(string category, ErrorLogLoggerProvider provider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => provider.Wants(category, logLevel);

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            provider.Capture(category, logLevel, formatter(state, exception), exception);
        }
    }
}
