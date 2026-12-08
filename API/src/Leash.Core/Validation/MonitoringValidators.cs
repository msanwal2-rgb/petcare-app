using System.Net;
using FluentValidation;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;

namespace Leash.Core.Validation;

/// <summary>The sources a filter may name — the values the request log records.</summary>
internal static class MonitoringFilters
{
    public static readonly string[] Sources =
        [ClientSources.Web, ClientSources.Ios, ClientSources.Android, ClientSources.Mobile, ClientSources.Unknown];

    public static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD"];

    /// <summary>
    /// The window rules both queries share: it ends after it starts, and spans
    /// no more than <paramref name="maxDays"/> — measured to now when only the
    /// start is given, since the service ends an open window at now.
    /// </summary>
    public static void Window<T>(
        AbstractValidator<T> v, Func<T, DateTimeOffset?> from, Func<T, DateTimeOffset?> to, int maxDays)
    {
        var max = TimeSpan.FromDays(maxDays);

        v.RuleFor(q => to(q))
            .Must((q, end) => from(q) is not { } start || end is not { } e || e > start)
            .WithMessage("The window must end after it starts")
            .Must((q, end) => from(q) is not { } start || end is not { } e || e - start <= max)
            .WithMessage($"The window can span at most {maxDays} days")
            .OverridePropertyName("to");

        v.RuleFor(q => from(q))
            .Must((q, start) => start is not { } s || to(q) is not null || Ids.Now() - s <= max)
            .WithMessage($"The window can span at most {maxDays} days")
            .OverridePropertyName("from");
    }
}

public sealed class ApiRequestQueryValidator : AbstractValidator<ApiRequestQuery>
{
    public ApiRequestQueryValidator()
    {
        // Requests are kept 30 days; a day either side for time zones.
        MonitoringFilters.Window(this, q => q.From, q => q.To, maxDays: 31);

        RuleFor(q => q.Limit!.Value).InclusiveBetween(1, 100).When(q => q.Limit is not null)
            .WithMessage("Limit is 1 to 100").OverridePropertyName("limit");
        RuleFor(q => q.Status!.Value).InclusiveBetween(100, 599).When(q => q.Status is not null)
            .WithMessage("A status is 100 to 599").OverridePropertyName("status");
        RuleFor(q => q.StatusClass!.Value).InclusiveBetween(1, 5).When(q => q.StatusClass is not null)
            .WithMessage("A status class is 1 to 5").OverridePropertyName("statusClass");
        RuleFor(q => q.MinDurationMs!.Value).GreaterThanOrEqualTo(0).When(q => q.MinDurationMs is not null)
            .WithMessage("A duration cannot be negative").OverridePropertyName("minDurationMs");

        RuleFor(q => q.Method!).Must(m => MonitoringFilters.Methods.Contains(m.ToUpperInvariant())).WithErrorCode(IssueCodes.InvalidChoice)
            .When(q => q.Method is not null)
            .WithMessage("Method is GET, POST, PUT, PATCH, DELETE or HEAD").OverridePropertyName("method");
        RuleFor(q => q.Source!).Must(s => MonitoringFilters.Sources.Contains(s)).WithErrorCode(IssueCodes.InvalidChoice).When(q => q.Source is not null)
            .WithMessage("Source is web, ios, android, mobile or unknown").OverridePropertyName("source");
        RuleFor(q => q.Ip!).Must(ip => IPAddress.TryParse(ip, out _)).WithErrorCode(IssueCodes.InvalidFormat).When(q => q.Ip is not null)
            .WithMessage("Not an IP address").OverridePropertyName("ip");

        RuleFor(q => q.Route!).MaximumLength(300).When(q => q.Route is not null).OverridePropertyName("route");
        RuleFor(q => q.UserId!).MaximumLength(100).When(q => q.UserId is not null).OverridePropertyName("userId");
        RuleFor(q => q.Cursor!).MaximumLength(500).When(q => q.Cursor is not null).OverridePropertyName("cursor");
    }
}

public sealed class ApiStatsQueryValidator : AbstractValidator<ApiStatsQuery>
{
    public ApiStatsQueryValidator()
    {
        // The hourly summaries are kept 13 months.
        MonitoringFilters.Window(this, q => q.From, q => q.To, maxDays: 400);

        RuleFor(q => q.Source!).Must(s => MonitoringFilters.Sources.Contains(s)).WithErrorCode(IssueCodes.InvalidChoice).When(q => q.Source is not null)
            .WithMessage("Source is web, ios, android, mobile or unknown").OverridePropertyName("source");
    }
}

// ── The business section (Phase 4) ───────────────────────────────────────

public sealed class BusinessQueryValidator : AbstractValidator<BusinessQuery>
{
    public BusinessQueryValidator()
    {
        // The same window as the API charts beside it.
        MonitoringFilters.Window(this, q => q.From, q => q.To, maxDays: 400);
    }
}

// ── Activity (Phase 3) ───────────────────────────────────────────────────

public sealed class ActivityQueryValidator : AbstractValidator<ActivityQuery>
{
    private static readonly string[] Sources = [.. MonitoringFilters.Sources, ClientSources.System];

    public ActivityQueryValidator()
    {
        // Activity is kept forever; a year (and a day) at a time keeps every
        // read to the dozen monthly partitions the window touches.
        MonitoringFilters.Window(this, q => q.From, q => q.To, maxDays: 366);

        RuleFor(q => q.Limit!.Value).InclusiveBetween(1, 100).When(q => q.Limit is not null)
            .WithMessage("Limit is 1 to 100").OverridePropertyName("limit");
        RuleFor(q => q.Role!).Must(r => ActorRoles.All.Contains(r)).WithErrorCode(IssueCodes.InvalidChoice).When(q => q.Role is not null)
            .WithMessage($"Role is {string.Join(", ", ActorRoles.All)}").OverridePropertyName("role");
        RuleFor(q => q.Category!).Must(c => ActivityCategories.All.Contains(c)).WithErrorCode(IssueCodes.InvalidChoice).When(q => q.Category is not null)
            .WithMessage("Not a category").OverridePropertyName("category");
        RuleFor(q => q.Action!).Must(a => ActivityActions.Find(a) is not null).WithErrorCode(IssueCodes.InvalidChoice).When(q => q.Action is not null)
            .WithMessage("Not an action").OverridePropertyName("action");
        RuleFor(q => q.Source!).Must(s => Sources.Contains(s)).WithErrorCode(IssueCodes.InvalidChoice).When(q => q.Source is not null)
            .WithMessage("Source is web, ios, android, mobile, unknown or system").OverridePropertyName("source");
        RuleFor(q => q.TargetType).NotEmpty().When(q => q.TargetId is not null)
            .WithMessage("A target id needs its type").OverridePropertyName("targetType");

        RuleFor(q => q.UserId!).MaximumLength(100).When(q => q.UserId is not null).OverridePropertyName("userId");
        RuleFor(q => q.TargetType!).MaximumLength(50).When(q => q.TargetType is not null).OverridePropertyName("targetType");
        RuleFor(q => q.TargetId!).MaximumLength(100).When(q => q.TargetId is not null).OverridePropertyName("targetId");
        RuleFor(q => q.Cursor!).MaximumLength(500).When(q => q.Cursor is not null).OverridePropertyName("cursor");
    }
}

// ── Errors (Phase 2) ─────────────────────────────────────────────────────

public sealed class ClientErrorReportValidator : AbstractValidator<ClientErrorReport>
{
    public ClientErrorReportValidator()
    {
        RuleFor(r => r.Message).NotEmpty().WithMessage("Say what went wrong")
            .MaximumLength(4_000).OverridePropertyName("message");

        // A path on this site, never a full URL: the page is recorded, and a
        // report must not be able to plant a link to somewhere else.
        RuleFor(r => r.Page).NotEmpty().WithMessage("Which page it happened on")
            .Must(p => p!.StartsWith('/') && !p.StartsWith("//", StringComparison.Ordinal)).WithErrorCode(IssueCodes.InvalidFormat)
            .WithMessage("A path on this site, starting with /")
            .MaximumLength(2_000).OverridePropertyName("page");

        RuleFor(r => r.Name!).MaximumLength(200).When(r => r.Name is not null).OverridePropertyName("name");
        RuleFor(r => r.Stack!).MaximumLength(16_000).When(r => r.Stack is not null).OverridePropertyName("stack");
        RuleFor(r => r.ComponentStack!).MaximumLength(8_000).When(r => r.ComponentStack is not null)
            .OverridePropertyName("componentStack");
        RuleFor(r => r.AppVersion!).MaximumLength(32).When(r => r.AppVersion is not null).OverridePropertyName("appVersion");
    }
}

public sealed class ErrorGroupQueryValidator : AbstractValidator<ErrorGroupQuery>
{
    public ErrorGroupQueryValidator()
    {
        RuleFor(q => q.Status!).Must(s => ErrorStatuses.All.Contains(s)).WithErrorCode(IssueCodes.InvalidChoice).When(q => q.Status is not null)
            .WithMessage("Status is open, resolved or ignored").OverridePropertyName("status");
        RuleFor(q => q.Origin!).Must(o => ErrorOrigins.All.Contains(o)).WithErrorCode(IssueCodes.InvalidChoice).When(q => q.Origin is not null)
            .WithMessage("Origin is server, job or browser").OverridePropertyName("origin");
        RuleFor(q => q.Q!).MaximumLength(200).When(q => q.Q is not null).OverridePropertyName("q");
        RuleFor(q => q.To).Must((q, to) => q.From is not { } from || to is not { } end || end > from)
            .WithMessage("The window must end after it starts").OverridePropertyName("to");
        RuleFor(q => q.Limit!.Value).InclusiveBetween(1, 100).When(q => q.Limit is not null)
            .WithMessage("Limit is 1 to 100").OverridePropertyName("limit");
        RuleFor(q => q.Cursor!).MaximumLength(500).When(q => q.Cursor is not null).OverridePropertyName("cursor");
    }
}

public sealed class ErrorEventQueryValidator : AbstractValidator<ErrorEventQuery>
{
    public ErrorEventQueryValidator()
    {
        RuleFor(q => q.Limit!.Value).InclusiveBetween(1, 100).When(q => q.Limit is not null)
            .WithMessage("Limit is 1 to 100").OverridePropertyName("limit");
        RuleFor(q => q.Cursor!).MaximumLength(500).When(q => q.Cursor is not null).OverridePropertyName("cursor");
    }
}

public sealed class ErrorStatusRequestValidator : AbstractValidator<ErrorStatusRequest>
{
    public ErrorStatusRequestValidator()
    {
        RuleFor(r => r.Status).NotEmpty().Must(s => ErrorStatuses.All.Contains(s!)).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage("Status is open, resolved or ignored").OverridePropertyName("status");
    }
}
