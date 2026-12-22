using System.Net;
using System.Net.Http.Json;
using Leash.Api.Http;
using Leash.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

namespace Leash.Api.Tests;

/// <summary>
/// Where a request came from (STATUS §3-MON, Phase 0). Before this, the rate
/// limits and the audit log took the FIRST <c>X-Forwarded-For</c> entry — the
/// one the caller writes — so anybody could choose their own address and
/// start every rate limit afresh. Now ASP.NET's forwarded-headers middleware
/// walks the header from the right, through the proxies listed in
/// <c>Network:TrustedProxies</c> (loopback always), and stops at the first
/// address no trusted proxy vouches for.
/// </summary>
public sealed class ClientIpTests
{
    [Fact]
    public void Trusted_proxies_take_addresses_and_networks_and_keep_loopback()
    {
        var options = new ForwardedHeadersOptions();
        NetworkSetup.Apply(options, NetworkSetup.Parse(["10.1.2.3", " 172.16.0.0/12 ", "::1"]));

        Assert.Contains(IPAddress.Parse("10.1.2.3"), options.KnownProxies);
        Assert.Contains(System.Net.IPNetwork.Parse("172.16.0.0/12"), options.KnownIPNetworks);
        Assert.Contains(System.Net.IPNetwork.Parse("127.0.0.0/8"), options.KnownIPNetworks);
        Assert.Null(options.ForwardLimit);
    }

    [Fact]
    public void The_scheme_is_taken_from_a_trusted_proxy_but_never_the_host()
    {
        // nginx ends TLS on the Linux host and talks plain http to the API;
        // X-Forwarded-Proto is how the API knows the browser used https.
        var options = new ForwardedHeadersOptions();
        NetworkSetup.Apply(options, NetworkSetup.Parse([]));

        Assert.True(options.ForwardedHeaders.HasFlag(ForwardedHeaders.XForwardedFor));
        Assert.True(options.ForwardedHeaders.HasFlag(ForwardedHeaders.XForwardedProto));
        Assert.False(options.ForwardedHeaders.HasFlag(ForwardedHeaders.XForwardedHost));
    }

    [Theory]
    [InlineData("not-an-address")]
    [InlineData("10.0.0.0/99")]
    [InlineData("")]
    public void A_trusted_proxy_that_does_not_parse_stops_the_app_starting(string entry)
        => Assert.Throws<InvalidOperationException>(() => NetworkSetup.Parse([entry]));
}

[Collection(DatabaseCollection.Name)]
public sealed class ClientIpEndpointTests(DatabaseFixture db) : IAsyncLifetime
{
    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _app = new LeashApp(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task A_made_up_first_hop_does_not_start_the_sign_in_limit_afresh()
    {
        var client = _app.CreateSessionClient();

        async Task<HttpResponseMessage> AttemptAsync(int n)
        {
            // A different "client address" every time, in front of the one
            // address the nearest proxy actually saw. A different email each
            // time too, so only the per-client limit (20 in 15 minutes) applies.
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
            {
                Content = JsonContent.Create(new { email = $"ghost{n}@example.com", password = "nope" }),
            };
            request.Headers.Add("X-Forwarded-For", $"198.51.100.{n}, 203.0.113.7");
            return await client.SendAsync(request);
        }

        for (var n = 1; n <= 20; n++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await AttemptAsync(n)).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await AttemptAsync(21)).StatusCode);
    }

    [Theory]
    [InlineData("https", true)]
    [InlineData(null, false)]
    public async Task Behind_a_TLS_proxy_the_session_cookie_is_Secure(string? forwardedProto, bool secure)
    {
        // The session cookie's policy is SameAsRequest: Secure exactly when
        // the browser's request was https, which behind nginx only the
        // X-Forwarded-Proto header can say.
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { email = "maya.chen@example.com", password = "leashdemo123" }),
        };
        if (forwardedProto is not null) request.Headers.Add("X-Forwarded-Proto", forwardedProto);

        var response = await _app.CreateSessionClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("leash.session="));
        Assert.Equal(secure, session.Contains("; secure", StringComparison.OrdinalIgnoreCase));
    }
}
