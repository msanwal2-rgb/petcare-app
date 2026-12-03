using System.Text.Json;
using System.Text.RegularExpressions;
using Leash.Core.Privacy;

namespace Leash.Api.Tests.Infrastructure;

/// <summary>
/// Finds, in the source, every way the app reaches outside itself — the
/// <see cref="PersonalDataRule.Triggers"/> an external location must name
/// (GDPR_PLAN.md Phase 0). Configuration keys cannot be found by reflection,
/// so this reads the code:
/// <list type="bullet">
/// <item><c>config:</c> — a string literal naming a key under <c>Email:</c>, <c>Payments:</c> or <c>Auth:Google:</c></item>
/// <item><c>http-client:</c> — an <c>AddHttpClient</c> registration, or a bare <c>new HttpClient(</c></item>
/// <item><c>host:</c> — an absolute <c>http(s)://</c> address in the API or the web app</item>
/// <item><c>cookie:</c> — a cookie the API names</item>
/// <item><c>storage:</c> — a browser storage key (<c>localStorage</c>, <c>sessionStorage</c>, a persisted store), or <c>document.cookie</c> / <c>indexedDB</c></item>
/// <item><c>package:</c> — every web dependency</item>
/// </list>
/// Comment lines are skipped: a URL in a comment reaches nothing. The privacy
/// map itself is skipped: it names integrations, it does not make them.
/// </summary>
public static partial class IntegrationScan
{
    public static IReadOnlyList<string> All()
    {
        var root = Directory.GetParent(RepoPaths.Db())!.FullName;
        var found = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var file in Files(Path.Combine(root, "API", "src"), "*.cs")
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Privacy{Path.DirectorySeparatorChar}")))
            found.UnionWith(InCSharp(File.ReadAllText(file)));

        var web = Path.Combine(root, "web");
        var webFiles = new[] { Path.Combine(web, "index.html") }
            .Concat(Files(Path.Combine(web, "src"), "*.ts", "*.tsx", "*.css", "*.html"))
            .Concat(Files(Path.Combine(web, "public"), "*.js", "*.html", "*.css", "*.json", "*.webmanifest"));
        foreach (var file in webFiles)
            found.UnionWith(InWeb(File.ReadAllText(file)));

        found.UnionWith(WebPackages(File.ReadAllText(Path.Combine(web, "package.json"))));
        return [.. found];
    }

    /// <summary>Triggers in one C# file.</summary>
    public static IEnumerable<string> InCSharp(string source)
    {
        var code = WithoutCommentLines(source);
        foreach (Match m in ConfigKey().Matches(code)) yield return $"config:{m.Groups[1].Value}";
        foreach (Match m in TypedHttpClient().Matches(code)) yield return $"http-client:{m.Groups[1].Value}";
        foreach (Match m in NamedHttpClient().Matches(code)) yield return $"http-client:{m.Groups[1].Value}";
        if (BareHttpClient().IsMatch(code)) yield return "http-client:new HttpClient";
        foreach (Match m in CookieName().Matches(code)) yield return $"cookie:{m.Groups[1].Value}";
        foreach (var host in Hosts(code)) yield return host;
    }

    /// <summary>Triggers in one web file.</summary>
    public static IEnumerable<string> InWeb(string source)
    {
        var code = WithoutCommentLines(source);
        foreach (var host in Hosts(code)) yield return host;
        foreach (Match m in StorageKey().Matches(code)) yield return $"storage:{m.Groups[1].Value}";
        if (code.Contains("persist("))
            foreach (Match m in PersistName().Matches(code)) yield return $"storage:{m.Groups[1].Value}";
        if (code.Contains("document.cookie")) yield return "storage:document.cookie";
        if (code.Contains("indexedDB")) yield return "storage:indexedDB";
    }

    /// <summary>Every runtime dependency of the web app.</summary>
    public static IEnumerable<string> WebPackages(string packageJson)
    {
        using var doc = JsonDocument.Parse(packageJson);
        if (!doc.RootElement.TryGetProperty("dependencies", out var deps)) yield break;
        foreach (var dep in deps.EnumerateObject()) yield return $"package:{dep.Name}";
    }

    private static IEnumerable<string> Hosts(string code)
    {
        foreach (Match m in Url().Matches(code))
        {
            var host = m.Groups[1].Value.ToLowerInvariant();
            if (host is "localhost" or "127.0.0.1" || host.EndsWith(".localhost") || host.EndsWith(".example")
                || host.EndsWith(".test") || host.EndsWith(".invalid")
                || PersonalDataMap.HostsNeverContacted.Any(h => host == h || host.EndsWith("." + h)))
                continue;
            yield return $"host:{host}";
        }
    }

    private static string WithoutCommentLines(string source) => string.Join('\n',
        source.Split('\n').Where(line =>
        {
            var t = line.TrimStart();
            return !(t.StartsWith("//") || t.StartsWith("/*") || t.StartsWith('*') || t.StartsWith("{/*") || t.StartsWith("<!--"));
        }));

    private static IEnumerable<string> Files(string dir, params string[] patterns) =>
        !Directory.Exists(dir) ? [] : patterns
            .SelectMany(p => Directory.EnumerateFiles(dir, p, SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}"));

    [GeneratedRegex("\"((?:Email|Payments|Auth:Google)(?::[A-Za-z0-9]+)+)\"")]
    private static partial Regex ConfigKey();

    [GeneratedRegex(@"AddHttpClient<(?:[\w.]+\s*,\s*)?([\w.]+)>")]
    private static partial Regex TypedHttpClient();

    [GeneratedRegex("AddHttpClient\\(\\s*\"([^\"]+)\"")]
    private static partial Regex NamedHttpClient();

    [GeneratedRegex(@"new\s+HttpClient\s*\(")]
    private static partial Regex BareHttpClient();

    [GeneratedRegex("Cookie\\.Name\\s*=\\s*\"([^\"]+)\"")]
    private static partial Regex CookieName();

    [GeneratedRegex(@"https?://([A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+)")]
    private static partial Regex Url();

    [GeneratedRegex("(?:localStorage|sessionStorage)\\.\\w+\\(\\s*[\"'`]([^\"'`]+)[\"'`]")]
    private static partial Regex StorageKey();

    [GeneratedRegex("\\bname:\\s*[\"']([^\"']+)[\"']")]
    private static partial Regex PersistName();
}
