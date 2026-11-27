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

        RuleFor(q => q.Method!).Must(m => MonitoringFilters.Methods.Contains(m.ToUpperInvariant()))
            .When(q => q.Method is not null)
            .WithMessage("Method is GET, POST, PUT, PATCH, DELETE or HEAD").OverridePropertyName("method");
        RuleFor(q => q.Source!).Must(s => MonitoringFilters.Sources.Contains(s)).When(q => q.Source is not null)
            .WithMessage("Source is web, ios, android, mobile or unknown").OverridePropertyName("source");
        RuleFor(q => q.Ip!).Must(ip => IPAddress.TryParse(ip, out _)).When(q => q.Ip is not null)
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

        RuleFor(q => q.Source!).Must(s => MonitoringFilters.Sources.Contains(s)).When(q => q.Source is not null)
            .WithMessage("Source is web, ios, android, mobile or unknown").OverridePropertyName("source");
    }
}
