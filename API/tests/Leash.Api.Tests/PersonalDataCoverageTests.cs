using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Privacy;

namespace Leash.Api.Tests;

/// <summary>
/// The guardrail of GDPR_PLAN.md Phase 0 (G20): <b>nothing personal can be
/// added without a rule</b>. Every column the test database really has, and
/// every integration the source really makes, must be in
/// <see cref="PersonalDataMap"/> — or this fails, and with it the build.
///
/// <para>Each guarantee is tested twice: once against the real map (it holds),
/// and once against a deliberately broken copy (the check notices). A check
/// that cannot fail proves nothing.</para>
///
/// <para>Fixing a failure: add the rule in <c>Leash.Core/Privacy/</c> in the
/// same commit as the column or integration (ARCHITECTURE.md §2, privacy by
/// design), then regenerate <c>docs/personal-data.md</c>
/// (<see cref="PersonalDataDocumentTests"/>).</para>
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class PersonalDataCoverageTests(DatabaseFixture db)
{
    private static IReadOnlyList<PersonalDataRule> Rules => PersonalDataMap.Rules;

    /// <summary>
    /// Every column of every table, from the database the suite built from
    /// <c>db/petapp.sql</c>. Partitions are skipped: their columns are their
    /// parent's, and the telemetry job creates dated ones at run time.
    /// </summary>
    private async Task<List<DbColumn>> ColumnsAsync()
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        var rows = await conn.QueryAsync<(string Table, string Column, string DataType, string UdtName)>(
            """
            SELECT c.table_name, c.column_name, c.data_type, c.udt_name
            FROM information_schema.columns c
            JOIN pg_class k ON k.relname = c.table_name AND k.relnamespace = 'public'::regnamespace
            WHERE c.table_schema = 'public' AND NOT k.relispartition AND k.relkind IN ('r', 'p', 'v', 'm')
            ORDER BY c.table_name, c.ordinal_position
            """);
        return [.. rows.Select(r => new DbColumn(r.Table, r.Column, r.DataType, r.UdtName))];
    }

    private static string Report(IReadOnlyList<string> problems) =>
        problems.Count == 0 ? "" : $"{problems.Count} problem(s):\n  " + string.Join("\n  ", problems);

    // ── The database ────────────────────────────────────────────────────

    [Fact]
    public async Task Every_column_in_the_database_has_a_rule()
    {
        var columns = await ColumnsAsync();
        Assert.True(columns.Count > 400, $"Expected the full schema, read {columns.Count} columns");

        var unmapped = PersonalDataChecks.UnmappedColumns(Rules, columns);
        Assert.True(unmapped.Count == 0,
            "Columns with no rule in PersonalDataMap — add one (GDPR_PLAN.md Phase 0):\n  " + string.Join("\n  ", unmapped));
    }

    [Fact]
    public async Task No_rule_names_a_column_the_database_does_not_have()
    {
        var stale = PersonalDataChecks.StaleRules(Rules, await ColumnsAsync());
        Assert.True(stale.Count == 0, "Rules for columns that no longer exist:\n  " + string.Join("\n  ", stale));
    }

    [Fact]
    public async Task Every_declared_shape_fits_the_columns_type()
    {
        var mismatches = PersonalDataChecks.ShapeMismatches(Rules, await ColumnsAsync());
        Assert.True(mismatches.Count == 0, Report(mismatches));
    }

    [Fact]
    public async Task The_map_lists_each_tables_columns_in_the_schemas_order()
    {
        // Not a privacy rule — it keeps the generated document readable side
        // by side with petapp.sql, and makes a missed column easy to spot.
        var columns = await ColumnsAsync();
        foreach (var table in PersonalDataMap.Tables)
        {
            var inSchema = columns.Where(c => c.Table == table.Table).Select(c => c.Column).ToList();
            var inMap = table.Rules.Select(r => r.Location.Column).ToList();
            Assert.True(inSchema.SequenceEqual(inMap),
                $"{table.Table}: schema order {string.Join(", ", inSchema)}\n  map order {string.Join(", ", inMap)}");
        }
    }

    // ── The rules themselves ────────────────────────────────────────────

    [Fact]
    public void Each_location_has_exactly_one_rule() =>
        Assert.Empty(PersonalDataChecks.DuplicateRules(Rules));

    [Fact]
    public void Every_free_text_column_is_flagged()
    {
        var problems = PersonalDataChecks.UnflaggedFreeText(Rules)
            .Concat(PersonalDataChecks.FreeTextWithoutReason(Rules)).ToList();
        Assert.True(problems.Count == 0, Report(problems));
    }

    [Fact]
    public void No_credential_is_exportable()
    {
        Assert.Empty(PersonalDataChecks.ExportableCredentials(Rules));

        // And the three that exist are classed as such.
        var credentials = Rules.Where(r => r.Class == DataClass.Credential && r.Location.IsColumn)
            .Select(r => r.Location.Name).Order().ToList();
        Assert.Equal(["refresh_tokens.tokenHash", "users.passwordHash", "verification_tokens.tokenHash"], credentials);
    }

    [Fact]
    public void Rules_are_consistent()
    {
        var problems = PersonalDataChecks.InconsistentRules(Rules);
        Assert.True(problems.Count == 0, Report(problems));
    }

    [Fact]
    public void Rules_reference_only_the_plans_purposes_and_decisions() =>
        Assert.Empty(PersonalDataChecks.UnknownReferences(Rules));

    [Fact]
    public void Art_9_Art_10_credentials_and_confidential_business_data_stay_distinct()
    {
        // The classes exist so that none is folded into another. Pinned where
        // each one lives today, so a reclassification is a visible decision.
        Assert.DoesNotContain(Rules, r => r.Class == DataClass.SpecialCategory);     // nothing asks for a person's health
        Assert.Contains(Rules, r => r.Location.Name == "caretaker_profiles.backgroundCheckStatus" && r.Class == DataClass.CriminalOffence);
        Assert.Contains(Rules, r => r.Location.Name == "admin_audit_log.metadata" && r.MayContain.HasFlag(MayContain.CriminalOffence));
        Assert.Contains(Rules, r => r.Location.Name == "plans.stripePriceId" && r.Class == DataClass.ConfidentialBusiness);
        Assert.All(Rules.Where(r => r.Class is DataClass.CriminalOffence), r => Assert.True(r.Provisional));
    }

    [Fact]
    public void Every_rule_is_provisional_until_the_lawyer_approves()
    {
        // Phase 0 records proposals. Nothing personal may claim to be settled
        // until a purpose's basis is approved (Purpose.Approved) and the
        // decisions it waits on are made.
        Assert.All(Rules.Where(r => r.Class != DataClass.NotPersonal && r.Class != DataClass.ConfidentialBusiness),
            r => Assert.True(r.Provisional, $"{r.Location} is not provisional"));
    }

    // ── Outside the database ────────────────────────────────────────────

    [Fact]
    public void Every_integration_in_the_source_has_an_external_location()
    {
        var found = IntegrationScan.All();

        // The scan must actually see the integrations that exist, or a pass means nothing.
        Assert.Contains("config:Email:ResendApiKey", found);
        Assert.Contains("config:Payments:Stripe:SecretKey", found);
        Assert.Contains("config:Auth:Google:ClientId", found);
        Assert.Contains("http-client:ResendMailer", found);
        Assert.Contains("cookie:leash.session", found);
        Assert.Contains("storage:leash-cart", found);
        Assert.Contains("package:@stripe/stripe-js", found);

        var unmapped = PersonalDataChecks.UnmappedTriggers(Rules, found, PersonalDataMap.WebPackagesThatSendNothing);
        Assert.True(unmapped.Count == 0,
            "Integrations with no external-location rule in PersonalDataMap.External:\n  " + string.Join("\n  ", unmapped));
    }

    [Fact]
    public void No_external_location_names_an_integration_that_is_gone()
    {
        var stale = PersonalDataChecks.StaleTriggers(Rules, IntegrationScan.All());
        Assert.True(stale.Count == 0, "Triggers the source no longer contains:\n  " + string.Join("\n  ", stale));
    }

    [Fact]
    public void Every_location_in_the_plan_is_in_the_map()
    {
        // GDPR_PLAN.md C2, including the ones no scan can find.
        string[] systems =
        [
            "backups", "resend", "email", "app-logs", "infrastructure-logs", "stripe", "google",
            "google-fonts", "unsplash", "user-image-hosts", "browser", "exports", "staff-exports",
            "temp-files", "uploads", "cache",
        ];
        var mapped = PersonalDataMap.External.Select(r => r.Location.System).ToHashSet();
        Assert.All(systems, s => Assert.Contains(s, mapped));
    }

    // ── Each check fails when it should ─────────────────────────────────

    private static PersonalDataRule Rule(string name) => Rules.Single(r => r.Location.Name == name);

    private static List<PersonalDataRule> Replace(PersonalDataRule rule, PersonalDataRule with) =>
        [.. Rules.Select(r => ReferenceEquals(r, rule) ? with : r)];

    [Fact]
    public async Task Proof_a_new_column_without_a_rule_is_caught()
    {
        var columns = await ColumnsAsync();
        columns.Add(new DbColumn("pets", "microchipNumber", "text", "text"));
        Assert.Equal(["pets.microchipNumber"], PersonalDataChecks.UnmappedColumns(Rules, columns));
    }

    [Fact]
    public async Task Proof_a_dropped_column_leaves_a_stale_rule()
    {
        var columns = (await ColumnsAsync()).Where(c => c.Name != "pets.vetPhone").ToList();
        Assert.Equal(["pets.vetPhone"], PersonalDataChecks.StaleRules(Rules, columns));
    }

    [Fact]
    public void Proof_a_second_rule_for_one_location_is_caught()
    {
        List<PersonalDataRule> rules = [.. Rules, Rule("users.email")];
        Assert.Equal(["users.email"], PersonalDataChecks.DuplicateRules(rules));
    }

    [Fact]
    public async Task Proof_a_shape_that_does_not_fit_the_type_is_caught()
    {
        var notes = Rule("pets.behaviorNotes");
        var problems = PersonalDataChecks.ShapeMismatches(Replace(notes, notes with { Shape = Shape.Time }), await ColumnsAsync());
        Assert.Single(problems);
        Assert.StartsWith("pets.behaviorNotes is text", problems[0]);
    }

    [Fact]
    public void Proof_free_text_declared_as_a_plain_value_is_caught()
    {
        var notes = Rule("bookings.notes");
        Assert.Single(PersonalDataChecks.UnflaggedFreeText(Replace(notes, notes with { Shape = Shape.Value })));

        // …unless the rule says why the values are not prose.
        Assert.Empty(PersonalDataChecks.UnflaggedFreeText(
            Replace(notes, notes with { Shape = Shape.Enum, StructuredBecause = "a code" })));

        // And free text declared to hold nothing extra needs a reason too.
        Assert.Single(PersonalDataChecks.FreeTextWithoutReason(
            Replace(notes, notes with { MayContain = MayContain.Nothing, Note = null })));
    }

    [Fact]
    public void Proof_an_exportable_credential_is_caught()
    {
        var hash = Rule("users.passwordHash");
        Assert.Single(PersonalDataChecks.ExportableCredentials(Replace(hash, hash with { Export = ExportRule.Access })));

        // A hash is caught by its shape as well as its class.
        var key = Rule("rate_limit_hits.key");
        Assert.Single(PersonalDataChecks.ExportableCredentials(Replace(key, key with { Export = ExportRule.AccessAndPortability })));
    }

    [Fact]
    public void Proof_inconsistent_rules_are_caught()
    {
        var email = Rule("users.email");
        Assert.Single(PersonalDataChecks.InconsistentRules(Replace(email, email with { Erasure = ErasureRule.NotApplicable })));
        Assert.Single(PersonalDataChecks.InconsistentRules(Replace(email, email with { Subjects = [] })));

        var price = Rule("products.priceCents");
        Assert.Single(PersonalDataChecks.InconsistentRules(Replace(price, price with { Export = ExportRule.Access })));

        var ip = Rule("api_requests.ip");
        Assert.Single(PersonalDataChecks.InconsistentRules(Replace(ip, ip with { Export = ExportRule.AccessAndPortability })));
    }

    [Fact]
    public void Proof_an_unknown_purpose_or_decision_is_caught()
    {
        var email = Rule("users.email");
        var made = new Purpose("P99", "Invented", "none", "none", "none");
        Assert.Single(PersonalDataChecks.UnknownReferences(Replace(email, email with { Purposes = [made] })));

        var invented = new Decision("D99", "Invented", "none", DecidedBy.Client);
        Assert.Single(PersonalDataChecks.UnknownReferences(Replace(email, email with { DependsOn = [invented] })));
    }

    [Fact]
    public void Proof_a_new_integration_without_a_location_is_caught()
    {
        var found = IntegrationScan.All().ToList();
        found.AddRange(IntegrationScan.InCSharp(
            """
            var key = config["Email:PostmarkToken"];
            services.AddHttpClient<ISmsSender, TwilioSender>();
            var http = new HttpClient();
            options.Cookie.Name = "leash.prefs";
            const string Api = "https://api.analytics-vendor.io/v1";
            // const string Old = "https://in-a-comment.io";
            """));
        found.AddRange(IntegrationScan.InWeb(
            """
            localStorage.setItem("leash-recent-searches", json);
            <script src="https://cdn.tracker.net/t.js"></script>
            """));
        found.AddRange(IntegrationScan.WebPackages("""{ "dependencies": { "left-pad": "1.0.0", "react": "19" } }"""));

        var unmapped = PersonalDataChecks.UnmappedTriggers(Rules, found, PersonalDataMap.WebPackagesThatSendNothing);
        Assert.Equal(
        [
            "config:Email:PostmarkToken",
            "cookie:leash.prefs",
            "host:api.analytics-vendor.io",
            "host:cdn.tracker.net",
            "http-client:TwilioSender",
            "http-client:new HttpClient",
            "package:left-pad",
            "storage:leash-recent-searches",
        ], unmapped);
    }

    [Fact]
    public void Proof_a_location_for_a_removed_integration_is_caught()
    {
        var found = IntegrationScan.All().Where(t => t != "host:fonts.gstatic.com").ToList();
        Assert.Equal(["host:fonts.gstatic.com"], PersonalDataChecks.StaleTriggers(Rules, found));
    }
}
