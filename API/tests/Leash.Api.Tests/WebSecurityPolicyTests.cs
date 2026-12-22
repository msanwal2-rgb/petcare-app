using System.Text.RegularExpressions;
using System.Xml.Linq;
using Leash.Api.Tests.Infrastructure;

namespace Leash.Api.Tests;

/// <summary>
/// The frontend's Content-Security-Policy (GDPR_PLAN.md Phase 1), set in two
/// places: <c>web/public/web.config</c> for the IIS site that serves the SPA,
/// and <c>deploy/linux/nginx-leash.conf</c> for the Linux host. A browser
/// refuses any script, style, font or image from a host not listed, so a font
/// CDN, an image host or a tracking script cannot creep back in unnoticed:
/// adding one means changing this test.
/// </summary>
public sealed class WebSecurityPolicyTests
{
    private static string RepoRoot => Directory.GetParent(RepoPaths.Db())!.FullName;

    private static Dictionary<string, string[]> Parse(string value) =>
        value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => d.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToDictionary(d => d[0], d => d[1..]);

    private static Dictionary<string, string[]> IisPolicy()
    {
        var path = Path.Combine(RepoRoot, "web", "public", "web.config");
        var header = XDocument.Load(path)
            .Descendants("add")
            .Single(e => (string?)e.Attribute("name") == "Content-Security-Policy");
        return Parse((string)header.Attribute("value")!);
    }

    /// <summary>Every CSP nginx sends (add_header is not inherited into a
    /// location that sets its own, so the policy is repeated there).</summary>
    private static List<Dictionary<string, string[]>> NginxPolicies()
    {
        var conf = File.ReadAllText(Path.Combine(RepoRoot, "deploy", "linux", "nginx-leash.conf"));
        return Regex.Matches(conf, "add_header Content-Security-Policy \"([^\"]+)\" always;")
            .Select(m => Parse(m.Groups[1].Value))
            .ToList();
    }

    public static TheoryData<string> Hosts => new() { "iis", "nginx" };

    private static List<Dictionary<string, string[]>> PoliciesOf(string host) =>
        host == "iis" ? [IisPolicy()] : NginxPolicies();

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
    [InlineData("form-action", "'self'")]
    public void Each_resource_type_may_come_only_from_us_or_Stripe(string directive, string sources)
    {
        foreach (var host in new[] { "iis", "nginx" })
        foreach (var policy in PoliciesOf(host))
        {
            Assert.True(policy.ContainsKey(directive), $"{directive} is missing from the {host} policy");
            Assert.Equal(sources.Split(' '), policy[directive]);
        }
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void No_resource_directive_allows_any_host(string host)
    {
        // connect-src is deliberately open on IIS (the API's address is set per
        // server in config.js, after the build); everything a page *loads* is not.
        foreach (var policy in PoliciesOf(host))
        {
            var loaded = policy.Where(p => p.Key != "connect-src");
            Assert.All(loaded, p => Assert.DoesNotContain(p.Value, s => s is "*" or "https:" or "http:"));
        }
    }

    [Fact]
    public void Nginx_sends_one_policy_everywhere_it_sends_one()
    {
        var policies = NginxPolicies();
        Assert.NotEmpty(policies);
        Assert.All(policies, p => Assert.Equal(
            policies[0].OrderBy(d => d.Key).Select(d => $"{d.Key} {string.Join(' ', d.Value)}"),
            p.OrderBy(d => d.Key).Select(d => $"{d.Key} {string.Join(' ', d.Value)}")));
    }

    [Fact]
    public void On_the_Linux_host_the_page_talks_only_to_its_own_origin_and_Stripe()
    {
        // nginx serves the SPA and the API on one origin, so connect-src needs
        // no API address and no wildcard: a script injected into the page
        // cannot send what it reads anywhere else.
        Assert.All(NginxPolicies(), p =>
            Assert.Equal(["'self'", "https://api.stripe.com"], p["connect-src"]));
    }
}
