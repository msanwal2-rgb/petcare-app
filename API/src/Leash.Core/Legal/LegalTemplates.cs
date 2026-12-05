using Leash.Core.Models.Enums;

namespace Leash.Core.Legal;

/// <summary>
/// The repository's draft texts (<c>docs/legal/</c>), built into Leash.Core
/// so an admin can start a draft from them on any server. They are drafts
/// written without a lawyer: each begins "DRAFT — PENDING LEGAL REVIEW" and
/// is published as <c>pending</c> until a lawyer approves a version.
/// </summary>
public static class LegalTemplates
{
    private static readonly Dictionary<string, string> Resources = new()
    {
        [LegalDocumentKinds.Terms] = "Leash.Core.Legal.Templates.terms-of-service.md",
        [LegalDocumentKinds.PrivacyNotice] = "Leash.Core.Legal.Templates.privacy-notice.md",
        [LegalDocumentKinds.CookiePolicy] = "Leash.Core.Legal.Templates.cookie-policy.md",
    };

    public static string Title(string kind) => LegalDocumentKinds.Label(kind);

    /// <summary>The draft text for a kind, or null if the build carries none.</summary>
    public static string? Body(string kind)
    {
        if (!Resources.TryGetValue(kind, out var name)) return null;
        using var stream = typeof(LegalTemplates).Assembly.GetManifestResourceStream(name);
        if (stream is null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    /// <summary>Every kind the build has a draft for.</summary>
    public static IEnumerable<string> Kinds
        => Resources.Where(r => typeof(LegalTemplates).Assembly.GetManifestResourceInfo(r.Value) is not null).Select(r => r.Key);
}
