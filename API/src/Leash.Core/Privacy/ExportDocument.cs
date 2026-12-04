using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Leash.Core.Privacy;

/// <summary>One section's rows, read for one export. Values are as <see cref="ExportDocument"/> writes them.</summary>
public sealed record ExportedSection(ExportSection Section, IReadOnlyList<PersonalDataRule> Columns, IReadOnlyList<object?[]> Rows);

/// <summary>Who the export is for and when it was made.</summary>
public sealed record ExportHeader(string UserId, string Name, ExportKind Kind, DateTimeOffset GeneratedAt);

/// <summary>
/// Writes an export (GDPR_PLAN.md Phase 4, D11): JSON for both kinds, and a
/// readable HTML page for access. The HTML is self-contained — no script, no
/// stylesheet or image from anywhere — so opening it contacts nobody.
/// </summary>
public static class ExportDocument
{
    /// <summary>The HTML shows this many rows of a section; the JSON file has every one.</summary>
    public const int HtmlRowsPerSection = 500;

    private const string TimeFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";

    // ── JSON ─────────────────────────────────────────────────────────────

    public static byte[] Json(ExportHeader header, IReadOnlyList<ExportedSection> sections)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteString("about", header.Kind == ExportKind.Access
                ? "A copy of the personal data Leash holds about you (GDPR Art. 15)."
                : "The personal data you gave Leash, in a form another service can read (GDPR Art. 20).");
            w.WriteString("kind", header.Kind == ExportKind.Access ? "access" : "portability");
            w.WriteString("account", header.UserId);
            w.WriteString("generatedAt", header.GeneratedAt.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture));

            w.WriteStartObject("sections");
            foreach (var s in sections)
            {
                w.WriteStartObject(s.Section.Key);
                w.WriteString("title", s.Section.Title);
                if (header.Kind == ExportKind.Access)
                {
                    var (purposes, retention, heldBy) = ExportPlan.About(s.Section);
                    w.WriteStartArray("purposes");
                    foreach (var p in purposes)
                    {
                        w.WriteStartObject();
                        w.WriteString("purpose", p.Name);
                        w.WriteString("legalBasis", p.Basis);
                        w.WriteString("recipients", p.Recipients);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteString("kept", retention);
                    w.WriteStartArray("alsoHeldBy");
                    foreach (var h in heldBy) w.WriteStringValue(h);
                    w.WriteEndArray();
                }

                w.WriteStartArray("rows");
                foreach (var row in s.Rows)
                {
                    w.WriteStartObject();
                    for (var i = 0; i < s.Columns.Count; i++)
                    {
                        w.WritePropertyName(s.Columns[i].Location.Column);
                        WriteValue(w, row[i]);
                    }
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndObject();

            if (header.Kind == ExportKind.Access)
            {
                // Where else the person's data is, outside this file.
                w.WriteStartArray("elsewhere");
                foreach (var r in Elsewhere())
                {
                    w.WriteStartObject();
                    w.WriteString("where", r.Processor ?? r.Location.System);
                    w.WriteString("what", r.Location.Name);
                    w.WriteString("kept", r.Retention);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }

            w.WriteEndObject();
        }
        return buffer.ToArray();
    }

    private static void WriteValue(Utf8JsonWriter w, object? value)
    {
        switch (value)
        {
            case null: w.WriteNullValue(); break;
            case JsonText json: WriteJsonText(w, json.Text); break;
            case string s: w.WriteStringValue(s); break;
            case bool b: w.WriteBooleanValue(b); break;
            case int i: w.WriteNumberValue(i); break;
            case long l: w.WriteNumberValue(l); break;
            case short sh: w.WriteNumberValue(sh); break;
            case decimal m: w.WriteNumberValue(m); break;
            case double d: w.WriteNumberValue(d); break;
            case float f: w.WriteNumberValue(f); break;
            case Array a:
                w.WriteStartArray();
                foreach (var item in a) WriteValue(w, item);
                w.WriteEndArray();
                break;
            default: w.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
        }
    }

    private static void WriteJsonText(Utf8JsonWriter w, string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            doc.RootElement.WriteTo(w);
        }
        catch (JsonException)
        {
            w.WriteStringValue(text);
        }
    }

    /// <summary>A JSON document read from a <c>jsonb</c> column, written as JSON rather than as a string.</summary>
    public sealed record JsonText(string Text);

    /// <summary>A timestamp or date, already in the API's format.</summary>
    public static string Time(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString(TimeFormat, CultureInfo.InvariantCulture);

    public static string Date(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The external places the map says hold the person's data too.</summary>
    /// <summary>
    /// Art. 15(1)(c): where else the person's data is — backups, email, logs,
    /// the payment provider. Not credentials, not their own browser (they hold
    /// it), and not the exports themselves (this is one).
    /// </summary>
    private static IEnumerable<PersonalDataRule> Elsewhere()
        => PersonalDataMap.External.Where(r =>
            r.Class is not (DataClass.NotPersonal or DataClass.Credential)
            && r.Location.System is not ("browser" or "exports"));

    // ── HTML ─────────────────────────────────────────────────────────────

    public static byte[] Html(ExportHeader header, IReadOnlyList<ExportedSection> sections)
    {
        var h = new StringBuilder();
        h.Append("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\">")
         .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">")
         .Append("<title>Your data at Leash</title><style>")
         .Append("body{font:15px/1.5 system-ui,sans-serif;color:#1d2b25;max-width:1100px;margin:2rem auto;padding:0 1rem}")
         .Append("h1{font-size:1.8rem}h2{margin-top:2.5rem;font-size:1.25rem}")
         .Append("table{border-collapse:collapse;width:100%;font-size:13px;margin-top:.5rem}")
         .Append("th,td{border:1px solid #d9dfdb;padding:4px 6px;text-align:left;vertical-align:top;word-break:break-word}")
         .Append("th{background:#f1f3f2}.about{color:#55615b;font-size:13px}.note{color:#55615b}")
         .Append("</style></head><body>\n");

        h.Append("<h1>Your data at Leash</h1>\n<p class=\"note\">A copy of the personal data Leash holds about ")
         .Append(E(header.Name)).Append(" (account ").Append(E(header.UserId)).Append("), made ")
         .Append(E(header.GeneratedAt.UtcDateTime.ToString("d MMMM yyyy, HH:mm 'UTC'", CultureInfo.InvariantCulture)))
         .Append(". For each part: why we hold it, on what legal basis, who else sees it and how long we keep it. ")
         .Append("The JSON file has the same data in full, for a computer to read.</p>\n");

        if (sections.Count == 0) h.Append("<p>We hold nothing about you beyond your account.</p>\n");

        h.Append("<ul>");
        foreach (var s in sections)
            h.Append("<li><a href=\"#").Append(E(s.Section.Key)).Append("\">").Append(E(s.Section.Title))
             .Append("</a> (").Append(s.Rows.Count.ToString(CultureInfo.InvariantCulture)).Append(")</li>");
        h.Append("</ul>\n");

        foreach (var s in sections)
        {
            var (purposes, retention, heldBy) = ExportPlan.About(s.Section);
            h.Append("<h2 id=\"").Append(E(s.Section.Key)).Append("\">").Append(E(s.Section.Title)).Append("</h2>\n<p class=\"about\">");
            h.Append("<b>Why:</b> ").Append(E(string.Join("; ", purposes.Select(p => $"{p.Name} ({p.Basis})"))));
            h.Append(". <b>Who else sees it:</b> ").Append(E(string.Join("; ", purposes.Select(p => p.Recipients).Distinct())));
            if (heldBy.Count > 0) h.Append(". <b>Also held by:</b> ").Append(E(string.Join(", ", heldBy)));
            h.Append(". <b>Kept:</b> ").Append(E(retention)).Append(".</p>\n");

            h.Append("<table><tr>");
            foreach (var c in s.Columns) h.Append("<th>").Append(E(c.Location.Column)).Append("</th>");
            h.Append("</tr>\n");
            foreach (var row in s.Rows.Take(HtmlRowsPerSection))
            {
                h.Append("<tr>");
                foreach (var v in row) h.Append("<td>").Append(E(Display(v))).Append("</td>");
                h.Append("</tr>\n");
            }
            h.Append("</table>\n");
            if (s.Rows.Count > HtmlRowsPerSection)
                h.Append("<p class=\"note\">The first ").Append(HtmlRowsPerSection).Append(" of ")
                 .Append(s.Rows.Count.ToString(CultureInfo.InvariantCulture)).Append(". The JSON file has them all.</p>\n");
        }

        var elsewhere = Elsewhere().ToList();
        if (elsewhere.Count > 0)
        {
            h.Append("<h2>Held outside Leash's database</h2>\n<table><tr><th>Where</th><th>What</th><th>Kept</th></tr>\n");
            foreach (var r in elsewhere)
                h.Append("<tr><td>").Append(E(r.Processor ?? r.Location.System)).Append("</td><td>")
                 .Append(E(r.Location.Name)).Append("</td><td>").Append(E(r.Retention)).Append("</td></tr>\n");
            h.Append("</table>\n");
        }

        h.Append("<p class=\"note\">Questions, or something wrong? Ask us from the “Your data” page in your account. ")
         .Append("You can also complain to your data protection authority.</p>\n</body></html>\n");
        return Encoding.UTF8.GetBytes(h.ToString());
    }

    private static string Display(object? v) => v switch
    {
        null => "",
        JsonText j => j.Text,
        bool b => b ? "yes" : "no",
        Array a => string.Join(", ", a.Cast<object?>().Select(Display)),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    private static string E(string s) => WebUtility.HtmlEncode(s);
}
