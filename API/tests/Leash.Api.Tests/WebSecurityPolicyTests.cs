using System.Xml.Linq;
using Leash.Api.Tests.Infrastructure;

namespace Leash.Api.Tests;

/// <summary>
/// The frontend's Content-Security-Policy (GDPR_PLAN.md Phase 1), set in
/// <c>web/public/web.config</c> for the IIS site that serves the SPA. A browser
/// refuses any script, style, font or image from a host not listed, so a font
/// CDN, an image host or a tracking script cannot creep back in unnoticed:
/// adding one means changing this test.
/// </summary>
public sealed class WebSecurityPolicyTests
{
    private static Dictionary<string, string[]> Policy()
    {
        var path = Path.Combine(Directory.GetParent(RepoPaths.Db())!.FullName, "web", "public", "web.config");
        var header = XDocument.Load(path)
            .Descendants("add")
            .Single(e => (string?)e.Attribute("name") == "Content-Security-Policy");

        return ((string)header.Attribute("value")!)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => d.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToDictionary(d => d[0], d => d[1..]);
    }

    [Theory]
    [InlineData("default-src", "'self'")]
    [InlineData("script-src", "'self' https://js.stripe.com")]
    [InlineData("style-src", "'self' 'unsafe-inline'")]
    [InlineData("img-src", "'self' data: blob: https://*.stripe.com")]
    [InlineData("font-src", "'self'")]
    [InlineData("frame-src", "https://js.stripe.com https://hooks.stripe.com")]
    [InlineData("frame-ancestors", "'none'")]
    [InlineData("object-src", "'none'")]
    [InlineData("base-uri", "'self'")]
    public void Each_resource_type_may_come_only_from_us_or_Stripe(string directive, string sources)
    {
        var policy = Policy();
        Assert.True(policy.ContainsKey(directive), $"{directive} is missing from the policy");
        Assert.Equal(sources.Split(' '), policy[directive]);
    }

    [Fact]
    public void No_resource_directive_allows_any_host()
    {
        // connect-src is deliberately open (the API's address is set per server
        // in config.js, after the build); everything a page *loads* is not.
        var loaded = Policy().Where(p => p.Key != "connect-src");
        Assert.All(loaded, p => Assert.DoesNotContain(p.Value, s => s is "*" or "https:" or "http:"));
    }
}
