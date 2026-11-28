using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Leash.Api.Tests.Infrastructure;
using Npgsql;

namespace Leash.Api.Tests;

/// <summary>
/// <c>GET /admin/monitoring/business</c> over HTTP (STATUS §3-MON, Phase 4):
/// admin only, validated into the envelope, cents as integers, in the shape
/// the Monitoring page reads.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class BusinessEndpointTests(DatabaseFixture db) : IAsyncLifetime
{
    private const string Path = "/api/v1/admin/monitoring/business";
    private LeashApp _app = null!;

    public async Task InitializeAsync()
    {
        await db.ResetAsync();
        await using (var conn = new NpgsqlConnection(db.ConnectionString))
        {
            await conn.ExecuteAsync("""
                UPDATE users SET "passwordHash" = (SELECT "passwordHash" FROM users WHERE id = 'u1')
                WHERE id IN ('u21', 'u22', 'u23')
                """);
        }
        _app = new LeashApp(db.ConnectionString);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var client = _app.CreateSessionClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "leashdemo123" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Only_an_admin_reads_it()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _app.CreateSessionClient().GetAsync(Path)).StatusCode);
        foreach (var email in new[] { "tom.okafor@example.com", "rosa.delgado@example.com", "maya.chen@example.com" })
            Assert.Equal(HttpStatusCode.Forbidden, (await (await SignedInAsync(email)).GetAsync(Path)).StatusCode);
    }

    [Fact]
    public async Task The_seeded_year_reads_back_in_the_shape_the_page_draws()
    {
        // The seed's bookings, visits and payments are from mid-2026.
        var admin = await SignedInAsync("priya.raman@example.com");
        var response = await admin.GetAsync($"{Path}?from=2026-01-01T00:00:00.000Z&to=2027-01-01T00:00:00.000Z");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await JsonOf(response);

        Assert.Equal("2026-01-01T00:00:00.000Z", body.GetProperty("from").GetString());
        Assert.False(body.GetProperty("includeCancelled").GetBoolean());
        Assert.True(body.GetProperty("tiles").GetProperty("bookings").GetInt32() > 0);
        Assert.True(body.GetProperty("tiles").GetProperty("leashTakingsCents").GetInt64() > 0);
        Assert.Equal(JsonValueKind.Number, body.GetProperty("previous").GetProperty("visits").ValueKind);

        foreach (var board in new[] { "ownersBooking", "vetsBooked", "caretakersBooked", "vetsEarning", "caretakersEarning" })
        {
            var bars = body.GetProperty(board).EnumerateArray().ToArray();
            Assert.InRange(bars.Length, 1, 10);
            Assert.All(bars, b => Assert.False(string.IsNullOrEmpty(b.GetProperty("name").GetString())));
            var values = bars.Select(b => b.GetProperty("value").GetInt64()).ToArray();
            Assert.Equal(values.OrderByDescending(v => v), values);
        }

        var spender = body.GetProperty("ownersSpending").EnumerateArray().First();
        Assert.Equal(
            spender.GetProperty("throughLeashCents").GetInt64() + spender.GetProperty("settledOfflineCents").GetInt64(),
            spender.GetProperty("totalCents").GetInt64());
    }

    [Theory]
    [InlineData("from=2024-01-01T00:00:00Z&to=2026-01-01T00:00:00Z", "to")]
    [InlineData("from=2026-02-01T00:00:00Z&to=2026-01-01T00:00:00Z", "to")]
    public async Task A_bad_window_is_a_400(string query, string field)
    {
        var response = await (await SignedInAsync("priya.raman@example.com")).GetAsync($"{Path}?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains((await JsonOf(response)).GetProperty("issues").EnumerateArray(),
            i => i.GetProperty("path").GetString() == field);
    }
}
