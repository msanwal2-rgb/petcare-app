using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Leash.Core.Email;
using Leash.Core.Models.Enums;
using Leash.Core.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Leash.Api.Tests;

/// <summary>
/// GDPR_PLAN.md Phase 1 — no visitor data reaches a third party without need.
/// The image rule (G6), our own fonts and photos (G5), the mailer (G11) and
/// the emailed links' tokens (G21). The Content-Security-Policy is in
/// <see cref="WebSecurityPolicyTests"/>.
/// </summary>
public sealed class OwnImageRuleTests
{
    private static string Root => Directory.GetParent(RepoPaths.Db())!.FullName;
    private static string Web(params string[] parts) => Path.Combine([Root, "web", .. parts]);

    [Theory]
    [InlineData("/photos/photo-1517849845537-4d257902454a.jpg")]
    [InlineData("/photos/a.jpg")]
    [InlineData("")]
    [InlineData(null)]
    public void Our_own_photos_and_no_photo_are_accepted(string? url)
        => Assert.True(OwnImages.IsAllowed(url));

    [Theory]
    [InlineData("https://images.unsplash.com/photo-1517849845537-4d257902454a?w=900")]
    [InlineData("https://lh3.googleusercontent.com/a/profile-picture")]
    [InlineData("http://tracker.example.net/pixel.jpg")]
    [InlineData("//tracker.example.net/photos/a.jpg")]
    [InlineData("https://leash.example.com/photos/a.jpg")]
    [InlineData("/photos/../a.jpg")]
    [InlineData("/photos/thumb/a.jpg")]
    [InlineData("/photos/a.png")]
    [InlineData("/photos/a.jpg?who=viewer")]
    [InlineData("/photos/a.jpg#x")]
    [InlineData("/photos/a.jpg\n")]
    [InlineData(" /photos/a.jpg")]
    [InlineData("/PHOTOS/A.JPG")]
    [InlineData("/products/summit-trail-salmon-dry-dog.svg")]
    [InlineData("data:image/png;base64,iVBORw0KGgo=")]
    [InlineData("javascript:alert(1)")]
    public void Every_other_address_is_refused(string url)
        => Assert.False(OwnImages.IsAllowed(url));

    [Fact]
    public void Server_chosen_pictures_are_our_own()
    {
        Assert.True(OwnImages.IsAllowed(Avatars.ForNewAccount("someone@example.com")));
        Assert.All(Species.All, s => Assert.True(OwnImages.IsAllowed(Avatars.StockPetPhoto(s))));
    }

    [Fact]
    public void Every_photo_the_app_names_is_a_file_we_serve()
    {
        // The web app's list (web/src/lib/photos.ts) and the API's (Avatars).
        var source = File.ReadAllText(Web("src", "lib", "photos.ts"));
        var ids = Regex.Matches(source, "\"(photo-[0-9a-f-]+)\"").Select(m => m.Groups[1].Value).ToHashSet();
        Assert.True(ids.Count >= 40, $"Found only {ids.Count} photo ids in photos.ts; has the file changed shape?");

        var missing = ids.Concat(Avatars.AllHeadshots)
            .Where(id => !File.Exists(Web("public", "photos", id + ".jpg")))
            .ToList();
        Assert.True(missing.Count == 0, "No file in web/public/photos for: " + string.Join(", ", missing));

        // The pet form's picker shows a thumb of every animal photo.
        var animals = Regex.Matches(source, @"export const (DOG|CAT|OTHER)_PHOTOS = \[(.*?)\];", RegexOptions.Singleline)
            .SelectMany(m => Regex.Matches(m.Groups[2].Value, "\"(photo-[0-9a-f-]+)\"").Select(x => x.Groups[1].Value))
            .ToList();
        Assert.NotEmpty(animals);
        Assert.All(animals, id => Assert.True(File.Exists(Web("public", "photos", "thumb", id + ".jpg")), $"No thumb for {id}"));

        foreach (var species in Species.All)
            Assert.True(File.Exists(Web("public", Avatars.StockPetPhoto(species).TrimStart('/').Replace('/', Path.DirectorySeparatorChar))));
    }

    [Fact]
    public void No_third_party_font_or_image_host_is_left()
    {
        // The hosts Phase 1 removed. The integration scan (PersonalDataCoverageTests)
        // already fails on any unmapped host in the code; this also covers the
        // seed data, which is not code but ends up on every page.
        string[] hosts = ["images.unsplash.com", "fonts.googleapis.com", "fonts.gstatic.com", "googleusercontent.com"];

        IEnumerable<string> Files(string dir, params string[] patterns)
            => patterns.SelectMany(p => Directory.EnumerateFiles(dir, p, SearchOption.AllDirectories));

        var files = new[] { Web("index.html") }
            .Concat(Files(Web("src"), "*.ts", "*.tsx", "*.css", "*.html"))
            .Concat(Files(Web("public"), "*.js", "*.html", "*.css", "*.json", "*.config"))
            .Concat(Files(Path.Combine(Root, "db", "devseed"), "*.sql"))
            .Concat(Files(Path.Combine(Root, "db", "reference"), "*.sql"))
            .Concat(Files(Path.Combine(Root, "API", "src"), "*.cs")
                .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                         && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")));

        var found = files
            .SelectMany(f => hosts.Where(h => File.ReadAllText(f).Contains(h, StringComparison.OrdinalIgnoreCase))
                .Select(h => $"{Path.GetRelativePath(Root, f)}: {h}"))
            .ToList();
        Assert.True(found.Count == 0, "Third-party hosts still referenced:\n  " + string.Join("\n  ", found));
    }

    [Fact]
    public void Stripe_js_is_imported_only_from_its_pure_entry()
    {
        // The package root injects Stripe.js on import, on whatever page loads
        // the chunk; /pure loads it only when loadStripe() runs on the card step.
        // `import type` is erased at build time, so it is allowed.
        var offenders = Directory.EnumerateFiles(Web("src"), "*.ts*", SearchOption.AllDirectories)
            .Where(f => Regex.IsMatch(File.ReadAllText(f),
                @"^\s*import\s+(?!type\s)[^;]*?from\s+[""']@stripe/stripe-js[""']", RegexOptions.Multiline))
            .Select(f => Path.GetRelativePath(Root, f))
            .ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void Fonts_are_bundled_not_linked()
    {
        var html = File.ReadAllText(Web("index.html"));
        Assert.DoesNotContain("<link rel=\"stylesheet\" href=\"http", html);
        Assert.DoesNotContain("preconnect", html);
        Assert.Contains("import \"./fonts\";", File.ReadAllText(Web("src", "main.tsx")));
    }
}

/// <summary>The image rule and the existing data, through the API and the database.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class OwnImageEndpointTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string Ours = "/photos/photo-1514888286974-6c03e2ca1dba.jpg";
    private const string Foreign = "https://tracker.example.net/pixel.jpg";

    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        _app = new LeashApp(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task<HttpClient> MayaAsync()
    {
        var client = _app.CreateSessionClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new { email = "maya.chen@example.com", password = "leashdemo123" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static Dictionary<string, object?> NewPet(string photoUrl) => new()
    {
        ["name"] = "Pixel", ["species"] = "cat", ["breed"] = "Domestic shorthair", ["sex"] = "female", ["dob"] = "2024-01-01",
        ["weightLbs"] = 9, ["photoUrl"] = photoUrl, ["vaccinated"] = true,
        ["allergies"] = Array.Empty<string>(), ["medications"] = Array.Empty<string>(),
        ["behaviorNotes"] = "", ["feedingInstructions"] = "",
        ["vetContact"] = new { name = "Vet", phone = "(555) 000-0000" },
    };

    private static async Task AssertRefusedAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains(field, body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Leash's photos", body);
    }

    [Fact]
    public async Task A_pet_photo_from_another_site_is_refused_on_create_and_on_edit()
    {
        var maya = await MayaAsync();

        await AssertRefusedAsync(await maya.PostAsJsonAsync("/api/v1/pets", NewPet(Foreign)), "photoUrl");
        await AssertRefusedAsync(await maya.PatchAsJsonAsync("/api/v1/pets/p1", new { photoUrl = Foreign }), "photoUrl");

        Assert.Equal(HttpStatusCode.Created, (await maya.PostAsJsonAsync("/api/v1/pets", NewPet(Ours))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await maya.PatchAsJsonAsync("/api/v1/pets/p1", new { photoUrl = Ours })).StatusCode);
    }

    [Fact]
    public async Task An_avatar_from_another_site_is_refused()
    {
        var maya = await MayaAsync();

        await AssertRefusedAsync(await maya.PatchAsJsonAsync("/api/v1/users/u1", new { avatarUrl = Foreign }), "avatarUrl");

        var ok = await maya.PatchAsJsonAsync("/api/v1/users/u1", new { avatarUrl = Ours });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task Every_picture_in_the_seeded_database_is_our_own()
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();
        var urls = (await conn.QueryAsync<string>("""
            SELECT "avatarUrl" FROM users
            UNION ALL SELECT "photoUrl" FROM pets
            UNION ALL SELECT "petPhotoUrl" FROM adoption_applications
            """)).ToList();

        Assert.NotEmpty(urls);
        Assert.All(urls, u => Assert.True(OwnImages.IsAllowed(u), $"Not one of ours: {u}"));
    }

    [Fact]
    public async Task The_change_script_brings_existing_pictures_into_line()
    {
        await using var conn = await db.DataSource.OpenConnectionAsync();

        // What a database from before Phase 1 holds: seeded Unsplash links, a
        // Google profile picture, a typed tracking link, an Unsplash photo we
        // do not hold, and an application snapshot of a foreign photo.
        await conn.ExecuteAsync("""
            UPDATE users SET "avatarUrl" = 'https://images.unsplash.com/photo-1494790108377-be9c29b29330?w=240&h=240&fit=crop&crop=faces&auto=format&q=75' WHERE id = 'u1';
            UPDATE users SET "avatarUrl" = 'https://lh3.googleusercontent.com/a/someone' WHERE id = 'u2';
            UPDATE users SET "avatarUrl" = '' WHERE id = 'u3';
            UPDATE pets SET "photoUrl" = 'https://tracker.example.net/pixel.gif' WHERE id = 'p1';
            UPDATE pets SET "photoUrl" = 'https://images.unsplash.com/photo-1000000000000-0000000000aa?w=900' WHERE id = 'p2';
            UPDATE adoption_applications SET "petPhotoUrl" = 'https://tracker.example.net/a.gif';
            DELETE FROM schema_version WHERE script = '009_own_images';
            """);

        var script = await File.ReadAllTextAsync(Path.Combine(RepoPaths.Db(), "changes", "009_own_images.sql"));
        await conn.ExecuteAsync(script);

        var u1 = await conn.ExecuteScalarAsync<string>("""SELECT "avatarUrl" FROM users WHERE id = 'u1'""");
        Assert.Equal("/photos/photo-1494790108377-be9c29b29330.jpg", u1);

        var (u2, u2Email) = await conn.QuerySingleAsync<(string, string)>("""SELECT "avatarUrl", email FROM users WHERE id = 'u2'""");
        Assert.Equal(Avatars.ForNewAccount(u2Email), u2);

        Assert.Equal("", await conn.ExecuteScalarAsync<string>("""SELECT "avatarUrl" FROM users WHERE id = 'u3'"""));

        var p1 = await conn.QuerySingleAsync<(string, string)>("""SELECT "photoUrl", species FROM pets WHERE id = 'p1'""");
        Assert.Equal(Avatars.StockPetPhoto(p1.Item2), p1.Item1);
        var p2 = await conn.QuerySingleAsync<(string, string)>("""SELECT "photoUrl", species FROM pets WHERE id = 'p2'""");
        Assert.Equal(Avatars.StockPetPhoto(p2.Item2), p2.Item1);

        await Every_picture_in_the_seeded_database_is_our_own();
        Assert.Equal(1, await conn.ExecuteScalarAsync<int>("SELECT count(*) FROM schema_version WHERE script = '009_own_images'"));
    }
}

/// <summary>The stand-in mailer and the start-up refusal (G11), and the links' tokens (G21).</summary>
public sealed class EmailSafetyTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

    [Fact]
    public void Development_without_a_key_uses_the_stand_in()
        => Assert.Equal(EmailSetup.None, EmailSetup.Choose(Config(), Environments.Development));

    [Fact]
    public void A_key_means_real_email_everywhere()
    {
        var config = Config(("Email:ResendApiKey", "re_test"));
        Assert.Equal(EmailSetup.Resend, EmailSetup.Choose(config, Environments.Production));
        Assert.Equal(EmailSetup.Resend, EmailSetup.Choose(config, Environments.Development));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Outside_Development_no_key_refuses_to_start(string environment)
    {
        var error = Assert.Throws<InvalidOperationException>(() => EmailSetup.Choose(Config(), environment));
        Assert.Contains("Email:Provider=none", error.Message);
    }

    [Fact]
    public void Running_without_email_outside_Development_must_be_said_out_loud()
        => Assert.Equal(EmailSetup.None, EmailSetup.Choose(Config(("Email:Provider", "none")), Environments.Production));

    [Fact]
    public void A_provider_named_without_its_key_or_an_unknown_one_refuses()
    {
        Assert.Throws<InvalidOperationException>(() => EmailSetup.Choose(Config(("Email:Provider", "resend")), Environments.Development));
        Assert.Throws<InvalidOperationException>(() => EmailSetup.Choose(Config(("Email:Provider", "smtp")), Environments.Development));
    }

    [Fact]
    public async Task The_stand_in_logs_recipient_and_subject_never_the_body()
    {
        var logger = new CapturingLogger();
        await new LogMailer(logger).SendAsync(new MailMessage(
            "maya.chen@example.com", "Reset your Leash password",
            "<a href=\"http://x/reset-password#token=SECRET-TOKEN\">Reset</a>",
            "Hi Maya, reset here: http://x/reset-password#token=SECRET-TOKEN"));

        var line = Assert.Single(logger.Lines);
        Assert.Contains("maya.chen@example.com", line);
        Assert.Contains("Reset your Leash password", line);
        Assert.DoesNotContain("SECRET-TOKEN", line);
        Assert.DoesNotContain("Hi Maya", line);
    }

    private sealed class CapturingLogger : ILogger<LogMailer>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, exception));
    }
}
