using System.Net;
using Leash.Api.Http;
using Leash.Core.Models.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace Leash.Api.Tests;

/// <summary>
/// Who is calling, from where (STATUS §3-MON, Phase 0): the source a request
/// reports or is inferred to have, its app version, and the request context
/// <c>Leash.Core</c> reads it through. No database — these are pure reads of a
/// request's headers and connection.
/// </summary>
public sealed class RequestContextTests
{
    private static HeaderDictionary Headers(params (string Name, string Value)[] pairs)
    {
        var headers = new HeaderDictionary();
        foreach (var (name, value) in pairs) headers[name] = new StringValues(value);
        return headers;
    }

    [Theory]
    [InlineData("ios", "ios")]
    [InlineData("Android", "android")]
    [InlineData(" web ", "web")]
    [InlineData("windows-phone", "unknown")]   // a platform we do not ship is not believed
    [InlineData("<script>", "unknown")]
    public void A_reported_platform_is_taken_only_from_the_known_list(string header, string expected)
        => Assert.Equal(expected, ClientSource.Detect(Headers((ClientSource.PlatformHeader, header))));

    [Fact]
    public void A_platform_beats_the_older_mobile_client_header()
        => Assert.Equal(ClientSources.Ios, ClientSource.Detect(Headers(
            (ClientSource.PlatformHeader, "ios"), ("X-Leash-Client", "mobile"))));

    [Fact]
    public void The_mobile_client_header_alone_reads_as_mobile()
        => Assert.Equal(ClientSources.Mobile, ClientSource.Detect(Headers(("X-Leash-Client", "mobile"))));

    [Theory]
    [InlineData("Origin", "http://localhost:5173")]
    [InlineData("Sec-Fetch-Mode", "cors")]
    [InlineData("Referer", "http://localhost:5173/dashboard")]
    public void A_browser_is_recognised_by_the_headers_browsers_send(string name, string value)
        => Assert.Equal(ClientSources.Web, ClientSource.Detect(Headers((name, value))));

    [Fact]
    public void A_bare_client_is_unknown()
        => Assert.Equal(ClientSources.Unknown, ClientSource.Detect(Headers(("User-Agent", "curl/8.9.1"))));

    [Fact]
    public void An_empty_platform_header_falls_through_to_inference()
        => Assert.Equal(ClientSources.Web, ClientSource.Detect(Headers(
            (ClientSource.PlatformHeader, ""), ("Origin", "http://localhost:5173"))));

    [Theory]
    [InlineData("1.4.2", "1.4.2")]
    [InlineData("2.0.0-beta+7", "2.0.0-beta+7")]
    [InlineData("<script>alert(1)</script>", "")]
    [InlineData("1.0 (build 7)", "")]
    [InlineData("123456789012345678901234567890123", "")]   // 33 characters
    [InlineData("", "")]
    public void An_app_version_is_kept_only_when_it_looks_like_one(string header, string expected)
        => Assert.Equal(expected, ClientSource.AppVersion(Headers((ClientSource.AppVersionHeader, header))));

    [Fact]
    public void Inside_a_request_the_context_reads_the_resolved_caller()
    {
        var http = new DefaultHttpContext { TraceIdentifier = "trace-1" };
        http.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:203.0.113.5");
        http.Request.Headers.UserAgent = new string('x', 600);
        http.Request.Headers[ClientSource.PlatformHeader] = "android";
        http.Request.Headers[ClientSource.AppVersionHeader] = "3.1.0";

        var context = new HttpRequestContext(new HttpContextAccessor { HttpContext = http });

        Assert.Equal("203.0.113.5", context.Ip);             // IPv4-mapped IPv6 read as IPv4
        Assert.Equal(ClientSources.Android, context.Source);
        Assert.Equal("3.1.0", context.AppVersion);
        Assert.Equal("trace-1", context.RequestId);
        Assert.Equal(512, context.UserAgent.Length);          // truncated, never unbounded
    }

    [Fact]
    public void Outside_a_request_the_context_is_the_system()
    {
        var context = new HttpRequestContext(new HttpContextAccessor());

        Assert.Null(context.Ip);
        Assert.Equal(ClientSources.System, context.Source);
        Assert.Equal("", context.RequestId);
    }
}
