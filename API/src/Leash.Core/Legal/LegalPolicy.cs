using Microsoft.Extensions.Configuration;

namespace Leash.Core.Legal;

/// <summary>
/// An optional purpose a person can consent to (GDPR_PLAN.md Phase 2, P17,
/// P18). <see cref="Offered"/> false means the app does not ask for it and
/// nothing processes for it; a consent can still be withdrawn, because
/// withdrawing must be as easy as giving (Art. 7(3)).
/// </summary>
public sealed record ConsentPurpose(string Key, string PurposeId, string Name, string Description, bool Offered);

/// <summary>
/// The configurable parts of Phase 2 (<c>Legal:*</c>). Provisional until the
/// client and the lawyer confirm them (D13, D16; docs/legal/lawyer-review-checklist.md).
///
/// <list type="bullet">
/// <item><c>Legal:MinimumAge</c> — the age a person confirms to hold an
/// account or book (default 18, D16: contracts and payments). Not GDPR Art. 8,
/// which sets the age of <i>digital consent</i> (13–16 by country), not the
/// age to enter a contract.</item>
/// <item><c>Legal:MinimumAgeByCountry:{CC}</c> — a country's own age, for
/// when the app knows the person's country. It does not yet: nothing asks
/// for one, so <see cref="MinimumAgeFor"/> is always given null today.</item>
/// <item><c>Legal:Language</c> — the language whose versions are presented
/// (default <c>en</c>).</item>
/// <item><c>Legal:Consents:MarketingEmail</c>, <c>Legal:Consents:OptionalCookies</c>
/// — whether those consents are offered. Both false (D13: no marketing email
/// for now; no optional cookies exist).</item>
/// </list>
/// </summary>
public sealed class LegalPolicy
{
    public const int FloorAge = 13;
    public const int DefaultMinimumAge = 18;

    public const string MarketingEmail = "marketing_email";
    public const string OptionalCookies = "optional_cookies";

    private readonly int _minimumAge;
    private readonly IReadOnlyDictionary<string, int> _byCountry;

    public LegalPolicy(IConfiguration config)
    {
        _minimumAge = Math.Max(FloorAge, config.GetValue("Legal:MinimumAge", DefaultMinimumAge));
        _byCountry = config.GetSection("Legal:MinimumAgeByCountry").GetChildren()
            .Where(c => int.TryParse(c.Value, out _))
            .ToDictionary(c => c.Key.ToUpperInvariant(), c => Math.Max(FloorAge, int.Parse(c.Value!)));
        Language = (config["Legal:Language"] ?? "en").Trim().ToLowerInvariant() is { Length: > 0 } language ? language : "en";

        Purposes =
        [
            new(MarketingEmail, "P17", "Marketing email",
                "News and offers from Leash by email. Off unless you turn it on, and you can turn it off at any time.",
                config.GetValue("Legal:Consents:MarketingEmail", false)),
            new(OptionalCookies, "P18", "Optional cookies",
                "Cookies that are not needed to run Leash, such as analytics. Leash uses none today.",
                config.GetValue("Legal:Consents:OptionalCookies", false)),
        ];
    }

    /// <summary>The language whose versions people are shown and accept.</summary>
    public string Language { get; }

    /// <summary>Every consent purpose the app knows, offered or not.</summary>
    public IReadOnlyList<ConsentPurpose> Purposes { get; }

    public ConsentPurpose? Purpose(string key) => Purposes.FirstOrDefault(p => p.Key == key);

    /// <summary>The age to confirm; the country's own when it is configured and known.</summary>
    public int MinimumAgeFor(string? country)
        => country is { Length: > 0 } && _byCountry.TryGetValue(country.ToUpperInvariant(), out var age) ? age : _minimumAge;

    public IReadOnlyDictionary<string, int> MinimumAgeByCountry => _byCountry;
}
