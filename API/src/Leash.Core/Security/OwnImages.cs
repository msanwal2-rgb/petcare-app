using System.Text.RegularExpressions;

namespace Leash.Core.Security;

/// <summary>
/// The image rule (GDPR_PLAN.md G6, client-approved option 1): a pet photo or
/// an avatar is one of Leash's own photos — a path under <c>/photos/</c> on the
/// site's own origin — or empty. Nothing else is accepted.
///
/// <para>Why: an image is fetched by every browser that shows it. A web
/// address a user types is a host that user chose, and it learns the IP
/// address of everyone who views the profile — a tracking pixel Leash would
/// be serving. Relative paths only, so there is no host to name at all;
/// <c>//host/…</c>, <c>https:</c>, <c>data:</c> and <c>javascript:</c> all
/// fail the pattern.</para>
///
/// <para>Until an upload service exists (a later decision) people choose from
/// the photos in <c>web/public/photos</c>. The files are named by their
/// Unsplash id; a path that matches but names no file is a broken image on our
/// own host, which leaks nothing.</para>
/// </summary>
public static partial class OwnImages
{
    public const string Message =
        "Choose one of Leash's photos. Pictures from other websites can't be used.";

    public static bool IsAllowed(string? url) => string.IsNullOrEmpty(url) || PhotoPath().IsMatch(url);

    /// <summary>The path of one of our photos, by its file name without <c>.jpg</c>.</summary>
    public static string Photo(string name) => $"/photos/{name}.jpg";

    [GeneratedRegex(@"^/photos/[a-z0-9-]{1,100}\.jpg\z", RegexOptions.CultureInvariant)]
    private static partial Regex PhotoPath();
}
