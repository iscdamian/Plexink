using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PlexInk.Tests.Integration;

/// <summary>Builds a signed-in artist with a studio, weekly hours and services through the public API.</summary>
public sealed class ArtistScenario : IDisposable
{
    private ArtistScenario(ApiFixture fixture)
    {
        Fixture = fixture;
        Artist = new TestClient(fixture.Factory);
    }

    public ApiFixture Fixture { get; }

    public TestClient Artist { get; }

    public string Slug { get; private set; } = "";

    public Guid LocationId { get; private set; }

    public Guid ConsultationId { get; private set; }

    /// <summary>A day 3+ days out (Chicago), well past the default notice.</summary>
    public DateOnly Day { get; } = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(4);

    public static async Task<ArtistScenario> CreateAsync(ApiFixture fixture)
    {
        var s = new ArtistScenario(fixture);
        s.Slug = "it" + Guid.NewGuid().ToString("N")[..10];
        await s.Artist.PostAsync("/api/auth/dev-sign-in", new { email = $"{s.Slug}@example.com" });
        await s.Artist.PostAsync("/api/artist/profile", new { slug = s.Slug, displayName = "IT " + s.Slug, country = "US", timeZone = "America/Chicago", language = "En", city = "Austin" });
        var locations = (await s.Artist.GetAsync("/api/artist/locations")).AsArray();
        s.LocationId = locations.Count > 0
            ? locations[0]!["id"]!.GetValue<Guid>()
            : (await s.Artist.PostAsync("/api/artist/locations", new { name = "Studio", city = "Austin", country = "US", timeZone = "America/Chicago" }))["id"]!.GetValue<Guid>();
        var rules = Enum.GetValues<DayOfWeek>().Select(d => new { locationId = s.LocationId, day = d.ToString(), startTime = "10:00:00", endTime = "18:00:00" });
        await s.Artist.PutAsync("/api/artist/availability", rules);
        s.ConsultationId = (await s.Artist.PostAsync("/api/artist/services", Service("Consultation", "Consult", 60, "Instant")))["id"]!.GetValue<Guid>();
        return s;
    }

    public static object Service(string kind, string title, int minutes, string mode) => new
    {
        kind, title, durationMinutes = minutes, bufferBeforeMinutes = 0, bufferAfterMinutes = 0, minLeadMinutes = 60, maxHorizonDays = 60,
        bookingMode = mode, depositKind = "None", depositValue = 0, active = true, sortOrder = 0,
    };

    public async Task<JsonArray> SlotsAsync(DateOnly day, TestClient? client = null) =>
        (await (client ?? new TestClient(Fixture.Factory)).GetAsync($"/api/public/artists/{Slug}/slots?service={ConsultationId}&from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}")).AsArray();

    public object Booking(DateTimeOffset start, string email) => new
    {
        serviceId = ConsultationId, locationId = LocationId, startsAt = start, name = "Client", email, consent = true, idempotencyKey = Guid.NewGuid().ToString(),
    };

    /// <summary>Submits a public tattoo request with one reference image; returns (requestId, portalToken).</summary>
    public async Task<(Guid Id, string Token)> SubmitRequestAsync(TestClient? client = null)
    {
        client ??= new TestClient(Fixture.Factory);
        using var form = new MultipartFormDataContent
        {
            { TestClient.Json(new { name = "Rosa", email = $"rosa-{Guid.NewGuid():N}@example.com", idea = "Snake", placement = "Forearm", size = "10cm", consent = true, language = "Es", idempotencyKey = Guid.NewGuid().ToString(), mark = new { view = "Back", x = 0.32, y = 0.21, width = 0.12, height = 0.08 } }), "data" },
            { TestClient.File(TinyPng, "image/png"), "images", "ref.png" },
        };
        var result = await client.PostMultipartAsync($"/api/public/artists/{Slug}/requests", form);
        return (result["requestId"]!.GetValue<Guid>(), result["portalToken"]!.GetValue<string>());
    }

    public static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    public Task<JsonNode> TriageAsync(Guid requestId, string action, string? key = null, HttpStatusCode expected = HttpStatusCode.OK) =>
        Artist.PostAsync($"/api/artist/requests/{requestId}/triage", new { action, idempotencyKey = key ?? Guid.NewGuid().ToString() }, expected);

    public static string Str(JsonNode node) => node.ToJsonString(JsonSerializerOptions.Web);

    public void Dispose() => Artist.Dispose();
}
