using Leash.Core.Services.Interfaces;

namespace Leash.Api.Http;

/// <summary>
/// The rate-limit key for the caller's machine: the address
/// <see cref="NetworkSetup"/> resolved through the trusted proxies, with the
/// user agent. Every rate-limited route uses this one derivation. Reading the
/// request is the API's job; hashing and salting it is the service's.
///
/// Before §3-MON this took the first <c>X-Forwarded-For</c> hop, then
/// <c>X-Real-IP</c> — both written by the caller, so a new made-up address on
/// each request escaped every per-client limit (ClientIpTests).
/// </summary>
public static class ClientKeys
{
    public static string For(HttpRequest request, IRateLimitService rateLimits)
        => rateLimits.ClientKey(
            ClientIp.Of(request.HttpContext) ?? "unknown",
            request.Headers.UserAgent.FirstOrDefault() ?? string.Empty);
}
