using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentValidation.Results;
using Leash.Api.Http;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Models.Dtos;
using Leash.Core.Validation;

namespace Leash.Api.Tests;

/// <summary>
/// The validation contract a client builds a form on (VALIDATION_PLAN.md
/// phase 1): every refused field carries a <c>path</c>, a <c>message</c>, a
/// machine-readable <c>code</c> and the numbers behind the rule; every 409
/// carries a <c>code</c>; a value of the wrong type names its field; the rules
/// are published in <c>/config</c> and in the OpenAPI document.
///
/// Written for the mobile app as much as for the web: a client that reads only
/// what is pinned here never has to copy a rule.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class ValidationContractTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string DemoPassword = "leashdemo123";
    private const string MayaEmail = "maya.chen@example.com"; // u1, owns p1 (which has vet history)

    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _app = new LeashApp(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private async Task<HttpClient> MayaAsync()
    {
        var client = _app.CreateSessionClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email = MayaEmail, password = DemoPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static Dictionary<string, object?> NewPetBody() => new()
    {
        ["name"] = "New Pet",
        ["species"] = "dog",
        ["breed"] = "Beagle",
        ["sex"] = "female",
        ["dob"] = "2024-01-01",
        ["weightLbs"] = 20,
        ["photoUrl"] = "/photos/photo-1517849845537-4d257902454a.jpg",
        ["vaccinated"] = true,
        ["allergies"] = Array.Empty<string>(),
        ["medications"] = Array.Empty<string>(),
        ["behaviorNotes"] = "Curious",
        ["feedingInstructions"] = "1 cup twice daily",
        ["vetContact"] = new { name = "Vet", phone = "(555) 000-0000" },
    };

    /// <summary>The one issue for <paramref name="path"/> in a 400 "Validation failed".</summary>
    private static async Task<JsonElement> IssueAsync(HttpResponseMessage response, string path)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await JsonOf(response);
        Assert.Equal("Validation failed", body.GetProperty("error").GetString());
        return body.GetProperty("issues").EnumerateArray()
            .Single(i => i.GetProperty("path").GetString() == path);
    }

    private async Task<JsonElement> CreatePetIssueAsync(string field, object? value, string path)
    {
        var body = NewPetBody();
        body[field] = value;
        return await IssueAsync(await (await MayaAsync()).PostAsJsonAsync("/api/v1/pets", body), path);
    }

    // ── Codes and params on field issues ─────────────────────────────────

    [Fact]
    public async Task A_missing_value_is_required()
    {
        var issue = await CreatePetIssueAsync("name", "", "name");

        Assert.Equal(IssueCodes.Required, issue.GetProperty("code").GetString());
        Assert.Equal("Give your pet a name", issue.GetProperty("message").GetString());
    }

    [Fact]
    public async Task A_value_too_long_says_how_long_it_may_be()
    {
        var issue = await CreatePetIssueAsync("name", new string('x', 81), "name");

        Assert.Equal(IssueCodes.TooLong, issue.GetProperty("code").GetString());
        Assert.Equal(80, issue.GetProperty("params").GetProperty("max").GetInt32());

        // A rule with no message of its own gets a sentence for the person —
        // never FluentValidation's "The length of 'Name' must be…", which names
        // the C# property and which an app would show as it is.
        Assert.Equal("Use at most 80 characters", issue.GetProperty("message").GetString());
    }

    [Fact]
    public void Default_messages_never_name_the_csharp_property()
    {
        DefaultMessages.Apply(); // what the API does at start-up; idempotent

        var pet = new PetInputRequest(
            new string('x', 81), "dog", "Beagle", "female", new DateOnly(2024, 1, 1), 20,
            "/photos/photo-1517849845537-4d257902454a.jpg", true, [], [], new string('n', 4001), "",
            new VetContactDto("Vet", new string('9', 41)));

        var messages = new PetInputValidator().Validate(pet).Errors.Select(e => e.ErrorMessage).ToArray();

        Assert.NotEmpty(messages);
        Assert.All(messages, m => Assert.DoesNotContain("'", m));
        Assert.Contains("Use at most 40 characters", messages);
    }

    [Fact]
    public async Task An_unknown_choice_is_invalid_choice()
    {
        var issue = await CreatePetIssueAsync("species", "dragon", "species");

        Assert.Equal(IssueCodes.InvalidChoice, issue.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_date_of_birth_in_the_future_is_out_of_range()
    {
        var issue = await CreatePetIssueAsync("dob", "2999-01-01", "dob");

        Assert.Equal(IssueCodes.OutOfRange, issue.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_nested_field_keeps_its_full_path()
    {
        var issue = await CreatePetIssueAsync("vetContact", new { name = "", phone = "(555) 000-0000" }, "vetContact.name");

        Assert.Equal(IssueCodes.Required, issue.GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_issue_without_numbers_has_no_params()
    {
        var issue = await CreatePetIssueAsync("species", "dragon", "species");

        Assert.False(issue.TryGetProperty("params", out _));
    }

    [Fact]
    public void A_rule_with_custom_state_publishes_it_as_params()
    {
        // Count limits are Must(...) rules: the number travels as the rule's
        // custom state, because FluentValidation has no placeholder for it.
        var issue = ValidationIssues.From(new ValidationFailure("Pet.Allergies", "List at most 20 allergies")
        {
            ErrorCode = IssueCodes.TooMany,
            CustomState = new { max = 20 },
        });

        Assert.Equal("pet.allergies", issue.Path);
        Assert.Equal(IssueCodes.TooMany, issue.Code);
        Assert.Equal(20, issue.Params!["max"]);
    }

    [Theory]
    [InlineData("", IssueCodes.Required, "An allergy cannot be blank")]
    [InlineData("long", IssueCodes.TooLong, "Use at most 120 characters")]
    public void An_allergy_says_what_is_wrong_with_it(string value, string code, string message)
    {
        // The blank-allergy message used to sit on the length rule, so a long
        // allergy was told it was blank (VALIDATION_PLAN.md phase 3).
        DefaultMessages.Apply();
        var allergy = value == "long" ? new string('a', 121) : value;
        var pet = new PetInputRequest(
            "Rex", "dog", "Beagle", "male", new DateOnly(2022, 1, 1), 30,
            "/photos/photo-1517849845537-4d257902454a.jpg", true, [allergy], [], "", "",
            new VetContactDto("Dr. Vet", "(555) 000-0000"));
        var guestPet = new GuestPetRequest("Rex", "dog", "", "male", new DateOnly(2022, 1, 1), 30, [allergy], null);

        foreach (var failure in new[]
                 {
                     new PetInputValidator().Validate(pet).Errors.Single(),
                     new GuestPetValidator().Validate(guestPet).Errors.Single(),
                 })
        {
            var issue = ValidationIssues.From(failure);
            Assert.Equal(code, issue.Code);
            Assert.Equal(message, issue.Message);
        }
    }

    [Theory]
    [InlineData("sam@nowhere", false)]
    [InlineData("sam nowhere@x.com", false)]
    [InlineData("@x.com", false)]
    [InlineData("sam@x.com", true)]
    [InlineData("  sam@x.com  ", true)]
    public void Every_email_field_has_the_same_rule(string email, bool valid)
    {
        // FluentValidation's EmailAddress() let "sam@nowhere" through; the web
        // caught it until phase 3 made the server the only judge (VALIDATION_PLAN.md V6).
        DefaultMessages.Apply();
        var results = new[]
        {
            new SignupRequestValidator().Validate(new SignupRequest("Sam", email, "longenough1", null, null)),
            new ForgotPasswordRequestValidator().Validate(new ForgotPasswordRequest(email)),
            new GuestContactValidator().Validate(new GuestContactRequest("Sam", email, "(555) 000-0000")),
            new ChangeEmailRequestValidator().Validate(new ChangeEmailRequest(email)),
        };

        foreach (var result in results)
        {
            var issues = result.Errors.Where(e => e.PropertyName.EndsWith("Email")).Select(ValidationIssues.From).ToList();
            if (valid)
            {
                Assert.Empty(issues);
            }
            else
            {
                var issue = Assert.Single(issues);
                Assert.Equal(IssueCodes.InvalidFormat, issue.Code);
                Assert.Equal("Enter a valid email.", issue.Message);
            }
        }
    }

    [Fact]
    public void A_count_limit_on_a_real_validator_is_too_many_with_its_max()
    {
        var pet = new GuestPetRequest(
            "Rex", "dog", "", "male", new DateOnly(2022, 1, 1), 30,
            Enumerable.Range(1, 21).Select(i => $"a{i}").ToArray(), null);

        var failure = new GuestPetValidator().Validate(pet).Errors
            .Single(e => e.PropertyName == "Allergies");
        var issue = ValidationIssues.From(failure);

        Assert.Equal(IssueCodes.TooMany, issue.Code);
        Assert.Equal(20, issue.Params!["max"]);
    }

    [Fact]
    public void Every_validator_error_code_maps_to_a_published_code()
    {
        // FluentValidation's own codes are validator names; a custom one is set
        // with WithErrorCode. Either way the client only ever sees ours.
        foreach (var fv in new[]
        {
            "NotEmptyValidator", "NotNullValidator", "MaximumLengthValidator", "MinimumLengthValidator",
            "LengthValidator", "InclusiveBetweenValidator", "GreaterThanValidator", "LessThanOrEqualValidator",
            "EmailValidator", "RegularExpressionValidator", "PredicateValidator", "SomethingNew",
        })
        {
            var issue = ValidationIssues.From(new ValidationFailure("X", "m") { ErrorCode = fv });
            Assert.Contains(issue.Code, IssueCodes.All);
        }
    }

    // ── A value of the wrong type names its field ────────────────────────

    [Fact]
    public async Task A_decimal_where_a_whole_number_goes_names_the_field()
    {
        var issue = await CreatePetIssueAsync("weightLbs", 12.5, "weightLbs");

        Assert.Equal(IssueCodes.InvalidType, issue.GetProperty("code").GetString());
        Assert.Equal("Enter a whole number", issue.GetProperty("message").GetString());
    }

    [Fact]
    public async Task A_wrong_type_in_a_nested_object_names_the_nested_field()
    {
        var issue = await CreatePetIssueAsync("vetContact", new { name = 5, phone = "(555) 000-0000" }, "vetContact.name");

        Assert.Equal(IssueCodes.InvalidType, issue.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_still_invalid_json_with_no_issues()
    {
        var client = await MayaAsync();
        var response = await client.PostAsync("/api/v1/pets",
            new StringContent("{ \"name\": ", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await JsonOf(response);
        Assert.Equal("Invalid JSON body", body.GetProperty("error").GetString());
        Assert.False(body.TryGetProperty("issues", out _));
    }

    // ── The pet rules follow the web form (V2, decided 2026-12-08) ───────

    [Fact]
    public async Task A_new_pet_needs_a_breed()
    {
        var issue = await CreatePetIssueAsync("breed", "", "breed");

        Assert.Equal(IssueCodes.Required, issue.GetProperty("code").GetString());
        Assert.Equal("Add a breed (or “Mixed”).", issue.GetProperty("message").GetString());
    }

    [Fact]
    public async Task A_new_pet_needs_a_photo()
    {
        var issue = await CreatePetIssueAsync("photoUrl", "", "photoUrl");

        Assert.Equal(IssueCodes.Required, issue.GetProperty("code").GetString());
        Assert.Equal("Pick a photo.", issue.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(401)]
    public async Task A_new_pet_weighs_1_to_400_whole_pounds(int weight)
    {
        var issue = await CreatePetIssueAsync("weightLbs", weight, "weightLbs");

        Assert.Equal(IssueCodes.OutOfRange, issue.GetProperty("code").GetString());
        Assert.Equal(1, issue.GetProperty("params").GetProperty("min").GetInt32());
        Assert.Equal(400, issue.GetProperty("params").GetProperty("max").GetInt32());
    }

    [Theory]
    [InlineData("breed", "")]
    [InlineData("photoUrl", "")]
    [InlineData("weightLbs", 0)]
    public async Task An_edit_that_sends_the_field_meets_the_same_rule(string field, object value)
    {
        var client = await MayaAsync();
        var response = await client.PatchAsJsonAsync("/api/v1/pets/p1",
            new Dictionary<string, object?> { [field] = value });

        var issue = await IssueAsync(response, field);
        Assert.NotEqual(IssueCodes.Invalid, issue.GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_edit_that_leaves_breed_and_photo_out_still_saves()
    {
        var client = await MayaAsync();
        var response = await client.PatchAsJsonAsync("/api/v1/pets/p1", new { weightLbs = 1 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ── Every 409 carries a code ─────────────────────────────────────────

    [Fact]
    public async Task A_taken_email_at_signup_is_email_taken()
    {
        var response = await _app.CreateSessionClient().PostAsJsonAsync("/api/v1/auth/signup", new
        {
            name = "Dup",
            email = MayaEmail,
            password = "hunter2!",
            agreement = TestAgreement.Body,
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ConflictCode.EmailTaken.Value, (await JsonOf(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Deleting_a_pet_with_vet_history_is_has_history_with_its_extras_beside_the_code()
    {
        var response = await (await MayaAsync()).DeleteAsync("/api/v1/pets/p1");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await JsonOf(response);
        Assert.Equal(ConflictCode.HasHistory.Value, body.GetProperty("code").GetString());
        Assert.Equal("p1", body.GetProperty("petId").GetString());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("error").GetString()));
    }

    [Fact]
    public void Conflict_codes_are_unique_snake_case_and_keep_the_ones_the_web_reads()
    {
        var all = ConflictCode.All.Select(c => c.Value).ToArray();

        Assert.Equal(all.Length, all.Distinct().Count());
        Assert.All(all, c => Assert.Matches("^[a-z]+(_[a-z]+)*$", c));

        // web/src reads these by name today; renaming one breaks a screen.
        foreach (var kept in new[]
        {
            "terms_required", "account_exists", "live_engagements", "documents_changed",
            "blocked", "not_available", "finish_setup", "not_offered",
        })
            Assert.Contains(kept, all);
    }

    [Fact]
    public void Issue_codes_are_unique_snake_case()
    {
        Assert.Equal(IssueCodes.All.Count, IssueCodes.All.Distinct().Count());
        Assert.All(IssueCodes.All, c => Assert.Matches("^[a-z]+(_[a-z]+)*$", c));
    }

    [Fact]
    public void No_conflict_passes_its_code_as_an_extra()
    {
        // The code is the first argument of ApiResults.Conflict, typed, so it
        // is always one of ConflictCode.All. A `code =` tucked into the extras
        // would bypass that and could disagree with it.
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/Leash.Api"));
        Assert.True(Directory.Exists(root), root);

        var offenders = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("new { code ="))
            .Select(Path.GetFileName)
            .ToArray();

        Assert.Empty(offenders);
    }

    // ── The rules are published ──────────────────────────────────────────

    [Fact]
    public async Task Config_publishes_the_rule_numbers_and_the_code_lists()
    {
        var response = await _app.CreateSessionClient().GetAsync("/api/v1/config");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var rules = (await JsonOf(response)).GetProperty("rules");

        Assert.Equal(24, rules.GetProperty("leadTimeHours").GetProperty("standard").GetInt32());
        Assert.Equal(2, rules.GetProperty("leadTimeHours").GetProperty("member").GetInt32());
        Assert.Equal(12, rules.GetProperty("lateCancellationHours").GetInt32());
        Assert.Equal(12, rules.GetProperty("maxSlotsPerDay").GetInt32());
        Assert.Equal(400, rules.GetProperty("maxAvailabilityDays").GetInt32());

        var issueCodes = rules.GetProperty("issueCodes").EnumerateArray().Select(c => c.GetString()).ToArray();
        Assert.Equal(IssueCodes.All.OrderBy(c => c), issueCodes.OrderBy(c => c));

        var conflictCodes = rules.GetProperty("conflictCodes").EnumerateArray().Select(c => c.GetString()).ToArray();
        Assert.Equal(ConflictCode.All.Select(c => c.Value).OrderBy(c => c), conflictCodes.OrderBy(c => c));
    }

    [Fact]
    public async Task The_openapi_document_carries_the_validators_rules()
    {
        var response = await _app.CreateSessionClient().GetAsync("/swagger/v1/swagger.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var schemas = (await JsonOf(response)).GetProperty("components").GetProperty("schemas");
        var pet = schemas.GetProperty("PetInputRequest");

        var required = pet.GetProperty("required").EnumerateArray().Select(r => r.GetString()).ToArray();
        Assert.Contains("name", required);
        Assert.Contains("breed", required);
        Assert.Contains("photoUrl", required);

        var properties = pet.GetProperty("properties");
        Assert.Equal(80, properties.GetProperty("name").GetProperty("maxLength").GetInt32());
        Assert.Equal(1, properties.GetProperty("weightLbs").GetProperty("minimum").GetInt32());
        Assert.Equal(400, properties.GetProperty("weightLbs").GetProperty("maximum").GetInt32());

        // A patch's rules apply only to what is sent, so nothing there is required.
        var patch = schemas.GetProperty("PetPatchRequest");
        Assert.False(patch.TryGetProperty("required", out var patchRequired)
                     && patchRequired.GetArrayLength() > 0);
    }
}
