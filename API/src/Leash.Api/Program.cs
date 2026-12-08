using Leash.Api.Auth;
using Leash.Api.Filters;
using Leash.Api.Http;
using Leash.Api.Json;
using Leash.Core;
using Leash.Core.Services.Interfaces;
using MicroElements.Swashbuckle.FluentValidation.AspNetCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

var builder = WebApplication.CreateBuilder(args);

// ── Leash.Core ───────────────────────────────────────────────────────────
// Models, repositories and services, with their interfaces, registered in one
// call. The data source, the Dapper type handlers and the unit of work come
// with it. See Leash.Core/DependencyInjection.cs.
builder.Services.AddLeashCore(builder.Configuration, builder.Environment.EnvironmentName);

// ── Who is calling ───────────────────────────────────────────────────────
// The caller's address through the trusted proxies only (Network:TrustedProxies,
// loopback always), and the request context Leash.Core reads it through —
// replacing Core's "system" one. See Http/NetworkSetup.cs and Http/ClientSource.cs.
builder.Services.AddLeashForwardedHeaders(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.Replace(ServiceDescriptor.Singleton<IRequestContext, HttpRequestContext>());

// ── Authentication ───────────────────────────────────────────────────────
// Cookie for the browser, rotating JWT pair for native clients, one policy
// scheme choosing between them per request. See Auth/AuthSetup.cs.
builder.Services.AddLeashAuth(builder.Configuration);

// ── Controllers ──────────────────────────────────────────────────────────
builder.Services.AddControllers(options =>
{
    // Validation runs before every action body, globally rather than per
    // attribute — see Filters/ValidationActionFilter.cs for why.
    options.Filters.Add<ValidationActionFilter>();
})
.AddJsonOptions(options =>
{
    // camelCase to match the TypeScript contract, and timestamps formatted
    // exactly as JavaScript's toISOString() produces them. See
    // IsoDateTimeConverter for why that second one is load-bearing rather than
    // cosmetic.
    options.JsonSerializerOptions.PropertyNamingPolicy =
        System.Text.Json.JsonNamingPolicy.CamelCase;
    options.JsonSerializerOptions.Converters.Add(new IsoDateTimeConverter());
    options.JsonSerializerOptions.Converters.Add(new NullableIsoDateTimeConverter());
})
.ConfigureApiBehaviorOptions(options =>
{
    // Off, because the default writes a ProblemDetails body on a binding
    // failure — a different shape from the error envelope every other failure
    // in this API uses, and one the frontend's fetch layer does not parse.
    // ValidationActionFilter answers those instead.
    options.SuppressModelStateInvalidFilter = true;
});

// ── Background jobs ──────────────────────────────────────────────────────
// Advances paid orders through fulfilment on an interval and closes out
// abandoned checkouts. Idempotent at any cadence; off under the integration
// tests. See Jobs/FulfilmentWorker.cs, including the note about running it on
// one instance.
builder.Services.AddHostedService<Leash.Api.Jobs.FulfilmentWorker>();

// The restore gate (GDPR_PLAN.md Phase 5): before anything starts, the web
// server included, checks that no erased account is back in the database.
// Refuses to start if one is — see Jobs/RestoreGateCheck.cs.
builder.Services.AddHostedService<Leash.Api.Jobs.RestoreGateCheck>();

// Applies the retention rules every 6 hours (GDPR_PLAN.md Phase 5). Safe on
// every instance — see Jobs/PrivacyRetentionWorker.cs.
builder.Services.AddHostedService<Leash.Api.Jobs.PrivacyRetentionWorker>();

// Delivers the email half of every notification from the outbox (N6). Safe
// on every instance — see Jobs/NotificationOutboxWorker.cs.
builder.Services.AddHostedService<Leash.Api.Jobs.NotificationOutboxWorker>();

// Works the account erasures that are due (GDPR_PLAN.md Phase 3). Safe on
// every instance — see Jobs/ErasureWorker.cs.
builder.Services.AddHostedService<Leash.Api.Jobs.ErasureWorker>();

// Keeps the monitoring tables' partitions ahead and their retention behind
// (STATUS §3-MON). Safe on every instance — see Jobs/TelemetryMaintenanceWorker.cs.
builder.Services.AddHostedService<Leash.Api.Jobs.TelemetryMaintenanceWorker>();

// Writes the request log's queue to the database in batches (STATUS §3-MON).
// Safe on every instance — see Jobs/RequestLogWriter.cs.
builder.Services.AddHostedService<Leash.Api.Jobs.RequestLogWriter>();

// The error log (STATUS §3-MON, Phase 2): what is logged at Error or above is
// captured (the jobs, the outbox, webhooks), and its writer drains the queue.
// See Http/ErrorCapture.cs and Jobs/ErrorLogWriter.cs.
builder.Services.AddSingleton<ILoggerProvider, ErrorLogLoggerProvider>();
builder.Services.AddHostedService<Leash.Api.Jobs.ErrorLogWriter>();

// ── CORS ─────────────────────────────────────────────────────────────────
// Only for a deployment where the SPA is a separate site from this API (e.g.
// the frontend on :8081, this on :8080). List the SPA's address(es):
//   "Cors": { "Origins": [ "http://localhost:8081" ] }
// Unset, nothing is allowed cross-origin — the single-site default.
var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
if (corsOrigins.Length > 0)
{
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
        .WithOrigins(corsOrigins.Select(o => o.TrimEnd('/')).ToArray())
        .AllowAnyHeader()
        .AllowAnyMethod()
        // The session is a cookie, so the browser must be allowed to send it.
        .AllowCredentials()));
}

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// The validators' rules — required, lengths, ranges, patterns — written into
// the OpenAPI schemas, so a client generated from the document (the mobile
// app) knows "name: required, at most 80" without copying the rule
// (VALIDATION_PLAN.md V5). Reads the same validators the filter runs.
builder.Services.AddFluentValidationRulesToSwagger();

var app = builder.Build();

// The operator's half of the restore gate: erase again whatever a restored
// backup brought back, then exit without serving (deploy/README.md).
if (args.Contains(Leash.Api.Jobs.RestoreReconcileCommand.Flag))
{
    Environment.ExitCode = await Leash.Api.Jobs.RestoreReconcileCommand.RunAsync(app.Services);
    return;
}

// First, so everything after it — the rate limits, the audit log, the
// monitoring logs — sees the caller's real address. See Http/NetworkSetup.cs.
app.UseForwardedHeaders();

// Next, so it times the whole pipeline and sees that real address. Queues the
// record and returns; never waits on the database. See Http/RequestLogMiddleware.cs.
app.UseMiddleware<RequestLogMiddleware>();

// Inside the request log, so it records the 500 this answers. An exception
// that escapes is recorded in the error log and answered in the envelope, with
// the request id to quote — never ASP.NET's default body. See Http/ErrorCapture.cs.
app.UseExceptionHandler(new ExceptionHandlerOptions { ExceptionHandler = ApiExceptionHandler.HandleAsync });

// Always in Development; elsewhere only while Swagger:Enabled is true
// (appsettings.json ships it on so a review deployment can be checked from the
// browser — turn it off before real users arrive).
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// ── Static files + SPA fallback ──────────────────────────────────────────
// In production the Vite build lands in wwwroot and this process serves both
// the app and the API — one deployable, no Node. In development Vite runs on
// :5173 and proxies /api here instead, so these are harmless no-ops.
app.UseDefaultFiles();
app.UseStaticFiles();

if (corsOrigins.Length > 0) app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

// Every route is versioned from the first endpoint, via [Route("api/v1/...")]
// on the controllers. An app-store binary cannot be force-updated, so v1 will
// still be serving old mobile clients long after the web app has moved on.
app.MapControllers();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Any unmatched non-API path is a client route — hand it the SPA shell and let
// React Router resolve it. This is what makes /caretaker/{id} work for an id
// the server has never heard of, which is exactly what Next.js static export
// could not do and why the SPA was the right call.
app.MapFallbackToFile("index.html");

app.Run();

/// <summary>Exposed so WebApplicationFactory can boot the app in integration tests.</summary>
public partial class Program;
