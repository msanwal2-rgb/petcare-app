using System.Security.Cryptography;
using System.Text;

namespace Leash.Core.Security;

/// <summary>
/// The tokens in emailed links (verify, reset, set-password, cancel a deletion).
/// 32 random bytes; only the SHA-256 is stored, because nothing ever needs to
/// read a token back — only to ask "is this one we issued?".
/// </summary>
public static class LinkTokens
{
    public static string NewRaw() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string raw) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    /// <summary>
    /// The token goes in the URL fragment (<c>#token=…</c>), never the query
    /// string (GDPR_PLAN.md G21). A browser does not send the fragment to any
    /// server, so the raw token stays out of the web server's access log, the
    /// tunnel's or proxy's logs and Referer headers — an unexpired token in a
    /// log is a working sign-in. The page reads it with <c>useLinkToken</c>
    /// (web/src/lib/linkToken.ts) and wipes it from the address bar.
    /// </summary>
    public static string Fragment(string raw) => $"#token={Uri.EscapeDataString(raw)}";
}
