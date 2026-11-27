using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;

namespace Leash.Core.Services;

/// <summary>
/// What makes two errors the same problem (STATUS §3-MON, Phase 2): where it
/// came from, its type, the first place <b>in our code</b> it passed through,
/// and the route (or page, or logger) it happened on.
///
/// Deliberately not the message — "Pet p1 not found" and "Pet p2 not found"
/// are one bug — and not line numbers, async state-machine numbers or a
/// bundle's content hash, which change with every build. Only when there is no
/// stack does the message decide, with anything containing a digit folded.
/// </summary>
public static partial class ErrorFingerprint
{
    private const int MaxTitle = 200;

    public static string Of(ErrorRecord error)
    {
        var frame = error.Origin == ErrorOrigins.Browser
            ? BrowserFrame(error.StackTrace)
            : ServerFrame(error.StackTrace);
        var basis = frame ?? NormalizeMessage(error.Message);
        var key = $"{error.Origin}|{error.ExceptionType}|{basis}|{error.RouteTemplate}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
    }

    /// <summary>"InvalidOperationException: Pet p1 not found" — the short type and the message's first line.</summary>
    public static string Title(ErrorRecord error)
    {
        var line = (error.Message ?? "").Split('\n', 2)[0].Trim();
        var type = error.ExceptionType ?? "";
        var shortType = type.Contains('.') ? type[(type.LastIndexOf('.') + 1)..] : type;
        var title = shortType.Length == 0 ? line : line.Length == 0 ? shortType : $"{shortType}: {line}";
        if (title.Length == 0) title = "(no message)";
        return title.Length > MaxTitle ? title[..MaxTitle] + "…" : title;
    }

    /// <summary>
    /// The first <c>at Leash.…</c> frame of a .NET stack, without arguments,
    /// file or line; <c>&lt;GetAsync&gt;d__12.MoveNext</c> read as
    /// <c>GetAsync</c>. Failing a frame of ours, the first frame at all.
    /// </summary>
    private static string? ServerFrame(string? stack)
    {
        if (string.IsNullOrWhiteSpace(stack)) return null;

        string? first = null;
        foreach (var raw in stack.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("at ", StringComparison.Ordinal)) continue;

            var name = line[3..];
            var paren = name.IndexOf('(');
            if (paren > 0) name = name[..paren];
            name = StateMachine().Replace(name, "$1").Replace(".MoveNext", "");
            name = Digits().Replace(name, "#");

            if (name.StartsWith("Leash.", StringComparison.Ordinal)) return name;
            first ??= name;
        }
        return first;
    }

    /// <summary>
    /// The first frame of a browser stack as <c>function@file</c> — Chrome's
    /// <c>at fn (url:line:col)</c> and Firefox's <c>fn@url:line:col</c> alike —
    /// with the line, column, query and the bundle's content hash removed.
    /// </summary>
    private static string? BrowserFrame(string? stack)
    {
        if (string.IsNullOrWhiteSpace(stack)) return null;

        foreach (var raw in stack.Split('\n'))
        {
            var line = raw.Trim();
            string fn, location;

            if (line.StartsWith("at ", StringComparison.Ordinal))
            {
                var rest = line[3..];
                var open = rest.LastIndexOf(" (", StringComparison.Ordinal);
                if (open > 0 && rest.EndsWith(')'))
                {
                    fn = rest[..open];
                    location = rest[(open + 2)..^1];
                }
                else
                {
                    fn = "";
                    location = rest;
                }
            }
            else if (line.Contains('@'))
            {
                var at = line.IndexOf('@');
                fn = line[..at];
                location = line[(at + 1)..];
            }
            else
            {
                continue;
            }

            location = LineAndColumn().Replace(location, "");
            var query = location.IndexOf('?');
            if (query >= 0) location = location[..query];
            var file = location[(location.LastIndexOf('/') + 1)..];
            file = BundleHash().Replace(file, "$1");

            return $"{(fn.Length == 0 ? "?" : fn)}@{file}";
        }
        return null;
    }

    private static string NormalizeMessage(string? message)
    {
        var normalized = HasDigit().Replace((message ?? "").Split('\n', 2)[0], "#");
        return normalized.Length > 200 ? normalized[..200] : normalized;
    }

    [GeneratedRegex(@"<(\w+)>d__\d+")]
    private static partial Regex StateMachine();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"(:\d+){1,2}$")]
    private static partial Regex LineAndColumn();

    [GeneratedRegex(@"-[A-Za-z0-9_]{6,}(\.m?js)$")]
    private static partial Regex BundleHash();

    [GeneratedRegex(@"\S*\d\S*")]
    private static partial Regex HasDigit();
}

/// <summary>
/// What is removed from any error text before it is stored (owner,
/// 2026-11-28: "without exposing sensitive user information … passwords,
/// authentication tokens, or other confidential data"): email addresses,
/// bearer tokens, JWTs, the value after a secret-sounding name
/// (<c>password=…</c>, <c>token: …</c>), and long hex or base64 runs that look
/// like keys. Then cut to length. Applied to the message, the stack, the path
/// and the metadata of every error, whatever caught it.
/// </summary>
public static partial class ErrorScrubber
{
    public static string Clean(string? text, int max)
    {
        if (string.IsNullOrEmpty(text)) return "";

        var clean = Jwt().Replace(text, "[token]");
        clean = Bearer().Replace(clean, "Bearer [redacted]");
        clean = NamedSecret().Replace(clean, "$1$2[redacted]");
        clean = Email().Replace(clean, "[email]");
        clean = LongHex().Replace(clean, "[token]");
        clean = LongBase64().Replace(clean, "[token]");

        return clean.Length > max ? clean[..max] + "…" : clean;
    }

    [GeneratedRegex(@"eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+")]
    private static partial Regex Jwt();

    [GeneratedRegex(@"(?i)\bbearer\s+[^\s,;""']+")]
    private static partial Regex Bearer();

    [GeneratedRegex(@"(?i)\b(password|passwd|pwd|secret|token|api[_-]?key|apikey|authorization|session|cookie)(\s*[=:]\s*)[^\s&,;""']+")]
    private static partial Regex NamedSecret();

    [GeneratedRegex(@"(?i)[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}")]
    private static partial Regex Email();

    [GeneratedRegex(@"\b[A-Fa-f0-9]{32,}\b")]
    private static partial Regex LongHex();

    // No "/" in the class: a long source path in a dev-build stack
    // ("/src/components/dashboard/schedule/ScheduleOverview") is not a key.
    [GeneratedRegex(@"[A-Za-z0-9+_-]{48,}={0,2}")]
    private static partial Regex LongBase64();
}
