using Leash.Core.Privacy;

namespace Leash.Api.Tests;

/// <summary>
/// Holds <see cref="ExportPlan"/> to <see cref="PersonalDataMap"/>
/// (GDPR_PLAN.md Phase 4): a column the map says a person gets a copy of is
/// in some section of the copy, and no section returns what the map keeps
/// back. A new table or column with an export rule fails here until the
/// export returns it.
/// </summary>
public sealed class ExportPlanCoverageTests
{
    private static IEnumerable<TableRules> DatabaseTables
        => PersonalDataMap.Tables.Where(t => t.Rules.Any(r => r.Location.IsColumn));

    [Fact]
    public void Every_column_the_map_exports_is_returned_by_some_section()
    {
        var returned = ExportPlan.Sections
            .SelectMany(s => ExportPlan.Columns(s, ExportKind.Access).Select(c => (s.Table, c.Location.Column)))
            .ToHashSet();

        var missing = DatabaseTables
            .SelectMany(t => t.Rules
                .Where(r => r.Export != ExportRule.None && r.Class != DataClass.Credential)
                .Select(r => (t.Table, r.Location.Column)))
            .Where(c => !returned.Contains(c))
            .Select(c => $"{c.Table}.{c.Column}")
            .ToList();

        Assert.True(missing.Count == 0,
            "The map says a person gets these in a copy of their data, and no ExportPlan section returns them. " +
            $"Add a section (or widen one's Only), or change the column's export rule:\n  {string.Join("\n  ", missing)}");
    }

    [Fact]
    public void Sections_name_real_exportable_columns_and_never_a_credential()
    {
        Assert.Equal(ExportPlan.Sections.Count, ExportPlan.Sections.Select(s => s.Key).Distinct().Count());

        foreach (var section in ExportPlan.Sections)
        {
            var table = PersonalDataMap.Tables.SingleOrDefault(t => t.Table == section.Table);
            Assert.True(table is not null, $"\"{section.Key}\" reads {section.Table}, which the map does not have");

            var columns = ExportPlan.Columns(section, ExportKind.Access);
            Assert.True(columns.Count > 0, $"\"{section.Key}\" returns no column");
            Assert.All(columns, c => Assert.NotEqual(DataClass.Credential, c.Class));

            foreach (var name in section.Only ?? [])
                Assert.True(columns.Any(c => c.Location.Column == name),
                    $"\"{section.Key}\" lists {section.Table}.{name}, which the map does not export");
            foreach (var name in section.Expressions?.Keys ?? Enumerable.Empty<string>())
                Assert.True(columns.Any(c => c.Location.Column == name),
                    $"\"{section.Key}\" computes {section.Table}.{name}, which it does not return");
        }
    }

    [Fact]
    public void A_portable_file_has_only_portable_columns_of_what_the_person_provided()
    {
        foreach (var section in ExportPlan.Sections)
        {
            var columns = ExportPlan.Columns(section, ExportKind.Portability);
            if (!section.Provided) Assert.Empty(columns);
            Assert.All(columns, c => Assert.Equal(ExportRule.AccessAndPortability, c.Export));
        }

        Assert.Contains(ExportPlan.Sections, s => ExportPlan.Columns(s, ExportKind.Portability).Count > 0);
    }
}
