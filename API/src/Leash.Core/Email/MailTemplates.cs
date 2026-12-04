using System.Net;

namespace Leash.Core.Email;

/// <summary>
/// The email templates.
///
/// Every interpolated value is HTML-escaped. Some are attacker-influenced: a
/// name is whatever someone typed at signup, and an unescaped one closes the
/// anchor and injects markup into mail we send from our own domain.
/// </summary>
public static class MailTemplates
{
    /// <summary>A message with one button.</summary>
    public static (string Html, string Text) Action(string title, string intro, string link, string cta)
    {
        Func<string, string> e = WebUtility.HtmlEncode;

        var html = $"""
            <div style="font-family:sans-serif;max-width:480px;margin:auto">
              <h2>{e(title)}</h2>
              <p>{e(intro)}</p>
              <p><a href="{e(link)}" style="display:inline-block;background:#1b3b36;color:#fff;padding:10px 18px;border-radius:10px;text-decoration:none">{e(cta)}</a></p>
              <p style="color:#888;font-size:12px">Or paste this link: {e(link)}</p>
            </div>
            """;

        return (html, $"{title}\n\n{intro}\n\n{cta}: {link}");
    }

    /// <summary>A message with nothing to click.</summary>
    public static (string Html, string Text) Notice(string title, params string[] paragraphs)
    {
        Func<string, string> e = WebUtility.HtmlEncode;

        var html = $"""
            <div style="font-family:sans-serif;max-width:480px;margin:auto">
              <h2>{e(title)}</h2>
              {string.Concat(paragraphs.Select(p => $"<p>{e(p)}</p>"))}
            </div>
            """;

        return (html, $"{title}\n\n{string.Join("\n\n", paragraphs)}");
    }
}
