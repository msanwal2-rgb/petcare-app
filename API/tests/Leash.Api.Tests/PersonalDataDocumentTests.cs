using Leash.Api.Tests.Infrastructure;
using Leash.Core.Privacy;

namespace Leash.Api.Tests;

/// <summary>
/// <c>docs/personal-data.md</c> is generated from <see cref="PersonalDataMap"/>
/// by <see cref="PersonalDataDocument"/> and must never drift from it: the
/// lawyer reads the document, the software reads the map, and they have to say
/// the same thing.
///
/// <para>To regenerate after changing the map, from <c>API/</c>:
/// <c>UPDATE_PRIVACY_DOCS=1 dotnet test --filter PersonalData</c>.</para>
/// </summary>
public sealed class PersonalDataDocumentTests
{
    private static string DocPath =>
        Path.Combine(Directory.GetParent(RepoPaths.Db())!.FullName, "docs", "personal-data.md");

    [Fact]
    public void The_committed_document_matches_the_map()
    {
        var generated = PersonalDataDocument.Render();

        if (Environment.GetEnvironmentVariable("UPDATE_PRIVACY_DOCS") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DocPath)!);
            File.WriteAllText(DocPath, generated);
            return;
        }

        // Not generated in this checkout yet: nothing to keep in step.
        if (!File.Exists(DocPath)) return;

        var committed = File.ReadAllText(DocPath).Replace("\r\n", "\n");
        Assert.True(committed == generated,
            "docs/personal-data.md is out of date with PersonalDataMap. From API/, run: " +
            "UPDATE_PRIVACY_DOCS=1 dotnet test --filter PersonalData");
    }

    [Fact]
    public void The_document_names_every_column_and_external_location()
    {
        var doc = PersonalDataDocument.Render();

        foreach (var table in PersonalDataMap.Tables)
        {
            Assert.Contains($"### `{table.Table}`", doc);
            foreach (var rule in table.Rules) Assert.Contains($"| `{rule.Location.Column}`", doc);
        }
        foreach (var rule in PersonalDataMap.External) Assert.Contains(rule.Location.Name, doc);
        foreach (var purpose in Purposes.All) Assert.Contains($"| {purpose.Id} |", doc);
        foreach (var decision in Decisions.All) Assert.Contains($"| {decision.Id} |", doc);
    }

    [Fact]
    public void The_document_is_deterministic_and_says_it_is_provisional()
    {
        var doc = PersonalDataDocument.Render();
        Assert.Equal(doc, PersonalDataDocument.Render());
        Assert.Contains("**Provisional.**", doc);
        Assert.DoesNotContain("\r", doc);

        // It describes data, it holds none: no addresses, no seeded people.
        Assert.DoesNotContain("@example.com", doc);
        Assert.DoesNotContain("priya", doc, StringComparison.OrdinalIgnoreCase);
    }
}
