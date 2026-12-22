using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Leash.Api.Http;

/// <summary>
/// Who the caller really is, behind proxies (STATUS §3-MON, Phase 0).
///
/// ── What was wrong ──
///
/// The rate limits and the audit log read the <i>first</i>
/// <c>X-Forwarded-For</c> entry. That entry is whatever the caller wrote:
/// every proxy appends to the header, none removes from it. So a script could
/// send a new made-up address with each request and start every rate limit
/// afresh, and the audit log recorded the made-up address.
///
/// ── What it does now ──
///
/// ASP.NET's forwarded-headers middleware, first in the pipeline. It reads
/// the header from the right — the entry the nearest proxy wrote — and keeps
/// stepping left only while the address it has reached is a proxy we trust,
/// stopping at the first one we do not. The resolved address becomes
/// <c>Connection.RemoteIpAddress</c>, which is all <see cref="ClientIp"/> reads.
///
/// Trusted: loopback always (ASP.NET's default — the Cloudflare tunnel and any
/// local reverse proxy connect from there), plus <c>Network:TrustedProxies</c>:
/// addresses or CIDR networks, e.g. <c>["10.0.0.0/8"]</c> for a load
/// balancer's subnet. A request straight from the internet has an untrusted
/// peer, so its <c>X-Forwarded-For</c> is ignored entirely. Under IIS
/// in-process hosting the peer is the real client.
///
/// <c>X-Forwarded-For</c> and <c>X-Forwarded-Proto</c>, from the same trusted
/// proxies only. The scheme matters behind a proxy that ends TLS (nginx on the
/// Linux host, deploy/README.md): without it every request looks like plain
/// http, so the session cookie loses <c>Secure</c> (its policy is
/// <c>SameAsRequest</c>) and Google sign-in would send an http redirect URI.
/// An untrusted caller's <c>X-Forwarded-Proto</c> is ignored like its
/// <c>X-Forwarded-For</c>. The host header is not honoured: emailed links come
/// from <c>App:Origin</c>, never the request, and the proxy passes the real
/// <c>Host</c> through.
/// </summary>
public static class NetworkSetup
{
    public sealed record TrustedProxies(
        IReadOnlyList<IPAddress> Addresses,
        IReadOnlyList<System.Net.IPNetwork> Networks);

    public static IServiceCollection AddLeashForwardedHeaders(
        this IServiceCollection services, IConfiguration config)
    {
        // Parsed here, at startup, so a typo stops the app rather than
        // silently trusting nobody (or worse, the wrong network).
        var trusted = Parse(config.GetSection("Network:TrustedProxies").Get<string[]>() ?? []);
        services.Configure<ForwardedHeadersOptions>(options => Apply(options, trusted));
        return services;
    }

    public static TrustedProxies Parse(IEnumerable<string> entries)
    {
        var addresses = new List<IPAddress>();
        var networks = new List<System.Net.IPNetwork>();

        foreach (var raw in entries)
        {
            var entry = raw?.Trim() ?? "";
            if (entry.Contains('/') && System.Net.IPNetwork.TryParse(entry, out var network))
                networks.Add(network);
            else if (!entry.Contains('/') && IPAddress.TryParse(entry, out var address))
                addresses.Add(address);
            else
                throw new InvalidOperationException(
                    $"Network:TrustedProxies contains \"{entry}\", which is neither an IP address " +
                    "nor a CIDR network such as 10.0.0.0/8.");
        }

        return new TrustedProxies(addresses, networks);
    }

    public static void Apply(ForwardedHeadersOptions options, TrustedProxies trusted)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

        // No fixed number of hops: walk back through as many trusted proxies
        // as there are, and no further.
        options.ForwardLimit = null;

        foreach (var address in trusted.Addresses) options.KnownProxies.Add(address);
        foreach (var network in trusted.Networks) options.KnownIPNetworks.Add(network);
    }
}

/// <summary>
/// The caller's address, as <see cref="NetworkSetup"/> resolved it. The one
/// place in the API that reads it — the rate limits, the audit log and the
/// monitoring logs all come through here.
/// </summary>
public static class ClientIp
{
    public static string? Of(HttpContext http)
        => http.Connection.RemoteIpAddress is { } ip
            ? (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString()
            : null;
}
