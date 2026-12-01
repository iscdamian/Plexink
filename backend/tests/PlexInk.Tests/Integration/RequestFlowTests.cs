using System.Net;
using System.Text.Json.Nodes;
using PlexInk.Core.Scheduling;

namespace PlexInk.Tests.Integration;

[Collection(ApiCollection.Name)]
public sealed class RequestFlowTests(ApiFixture fixture)
{
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    [Fact]
    public async Task Artists_and_clients_only_see_their_own_data()
    {
        using var a = await ArtistScenario.CreateAsync(fixture);
        using var b = await ArtistScenario.CreateAsync(fixture);
        var (requestId, token) = await a.SubmitRequestAsync();
        var (otherId, otherToken) = await a.SubmitRequestAsync();
        var detail = await a.Artist.GetAsync($"/api/artist/requests/{requestId}");
        var imageUrl = detail["request"]!["imageUrls"]![0]!.GetValue<string>();

        await b.Artist.GetAsync($"/api/artist/requests/{requestId}", HttpStatusCode.NotFound);
        await b.Artist.PostAsync($"/api/artist/requests/{requestId}/triage", new { action = "Decline", idempotencyKey = "x" }, HttpStatusCode.NotFound);
        Assert.Equal(HttpStatusCode.NotFound, (await b.Artist.Http.GetAsync(imageUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.Artist.Http.GetAsync(imageUrl)).StatusCode);
        Assert.Empty((await b.Artist.GetAsync("/api/artist/requests")).AsArray());

        // A scoped client link sees only its own request, and never another request's images.
        using var anon = new TestClient(fixture.Factory);
        var portal = await anon.GetAsync($"/api/client/{token}");
        var own = Assert.Single(portal["requests"]!.AsArray())!;
        Assert.Equal(requestId, own["id"]!.GetValue<Guid>());
        Assert.Equal("Back", own["mark"]!["view"]!.GetValue<string>());
        Assert.Equal(0.32, detail["request"]!["mark"]!["x"]!.GetValue<double>());
        var otherImage = (await a.Artist.GetAsync($"/api/artist/requests/{otherId}"))["request"]!["imageUrls"]![0]!.GetValue<string>().Split('/')[^1];
        Assert.Equal(HttpStatusCode.NotFound, (await anon.Http.GetAsync($"/api/client/{token}/images/{otherImage}")).StatusCode);
        await anon.GetAsync($"/api/client/{otherToken}x", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Super_like_is_idempotent_and_creates_one_project()
    {
        using var s = await ArtistScenario.CreateAsync(fixture);
        var (requestId, _) = await s.SubmitRequestAsync();
        var key = Guid.NewGuid().ToString();

        var first = await s.TriageAsync(requestId, "SuperLike", key);
        var replay = await s.TriageAsync(requestId, "SuperLike", key);
        var again = await s.TriageAsync(requestId, "SuperLike");

        Assert.Equal(first["actionId"]!.GetValue<Guid>(), replay["actionId"]!.GetValue<Guid>());
        var projectId = first["request"]!["projectId"]!.GetValue<Guid>();
        Assert.Equal(projectId, again["request"]!["projectId"]!.GetValue<Guid>());
        Assert.False(again["undoable"]!.GetValue<bool>());
        var actions = (await s.Artist.GetAsync($"/api/artist/requests/{requestId}"))["actions"]!.AsArray();
        Assert.Single(actions, x => x!["action"]!.GetValue<string>() == "SuperLike");

        // Undo of a pristine Super Like removes the project.
        await s.Artist.PostAsync($"/api/artist/requests/{requestId}/undo");
        await s.Artist.GetAsync($"/api/artist/projects/{projectId}", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Decline_waits_for_the_delay_and_can_be_undone_until_the_client_is_told()
    {
        using var s = await ArtistScenario.CreateAsync(fixture);
        var (requestId, token) = await s.SubmitRequestAsync();
        using var client = new TestClient(fixture.Factory);

        // Default 15-minute delay: nothing reaches the client yet, so undo works.
        await s.TriageAsync(requestId, "Decline");
        await fixture.RunDueJobsAsync();
        Assert.NotEqual("Declined", (await client.GetAsync($"/api/client/{token}"))["requests"]![0]!["status"]!.GetValue<string>());
        var undone = await s.Artist.PostAsync($"/api/artist/requests/{requestId}/undo");
        Assert.Equal("New", undone["triageStatus"]!.GetValue<string>());

        // With no delay the notice goes out on the next worker pass, after which undo is refused.
        await s.Artist.PutAsync("/api/artist/profile", new { declineNotifyDelayMinutes = 0 });
        await s.TriageAsync(requestId, "Decline");
        await fixture.RunDueJobsAsync();
        Assert.Equal("Declined", (await client.GetAsync($"/api/client/{token}"))["requests"]![0]!["status"]!.GetValue<string>());
        await s.Artist.PostAsync($"/api/artist/requests/{requestId}/undo", expected: HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Scheduling_requires_a_reconciled_deposit_and_batches_are_atomic()
    {
        using var s = await ArtistScenario.CreateAsync(fixture);
        var (requestId, token) = await s.SubmitRequestAsync();
        var projectId = (await s.TriageAsync(requestId, "SuperLike"))["request"]!["projectId"]!.GetValue<Guid>();
        var path = $"/api/artist/projects/{projectId}";
        await s.Artist.PostAsync($"{path}/sessions", new { durationMinutes = 120, locationId = s.LocationId });
        await s.Artist.PutAsync($"{path}/quote", new { totalMinor = 60_000, depositKind = "Percent", depositValue = 20, estimatedSessions = 2, validDays = 14 });
        await s.Artist.PostAsync($"{path}/quote/send");

        using var client = new TestClient(fixture.Factory);
        var quoteId = (await client.GetAsync($"/api/client/{token}"))["requests"]![0]!["quotes"]![0]!["id"]!.GetValue<Guid>();
        await client.PostAsync($"/api/client/{token}/quotes/{quoteId}/accept");

        var sessions = (await s.Artist.GetAsync(path))["sessions"]!.AsArray().Select(x => x!["id"]!.GetValue<Guid>()).ToList();
        Assert.Equal(2, sessions.Count);
        var free = TimeZones.ToInstant(s.Day, new TimeOnly(10, 0), Chicago);
        var taken = TimeZones.ToInstant(s.Day.AddDays(1), new TimeOnly(10, 0), Chicago);
        object Batch(string mode) => new
        {
            mode,
            notifyClient = true,
            items = new object[] { new { sessionId = sessions[0], startsAt = free, locationId = s.LocationId }, new { sessionId = sessions[1], startsAt = taken, locationId = s.LocationId } },
        };

        var gated = await s.Artist.PostAsync($"{path}/schedule", Batch("AllOrNothing"), HttpStatusCode.Conflict);
        Assert.Equal("deposit_required", gated["code"]!.GetValue<string>());

        // A partial deposit (or an unreconciled one) still doesn't open scheduling.
        await s.Artist.PostAsync($"{path}/deposits", new { amountMinor = 6_000, method = "Offline", reference = "cash", reconciled = true });
        await s.Artist.PostAsync($"{path}/deposits", new { amountMinor = 6_000, method = "ExternalLink", reference = "zelle", reconciled = false });
        Assert.Equal("deposit_required", (await s.Artist.PostAsync($"{path}/schedule", Batch("AllOrNothing"), HttpStatusCode.Conflict))["code"]!.GetValue<string>());
        var pending = (await s.Artist.GetAsync(path))["deposits"]!.AsArray().Single(d => d!["status"]!.GetValue<string>() != "Reconciled")!["id"]!.GetValue<Guid>();
        Assert.True((await s.Artist.PostAsync($"{path}/deposits/{pending}/reconcile"))["depositSatisfied"]!.GetValue<bool>());

        // Someone books the second session's time first: the all-or-nothing batch books nothing.
        using var other = new TestClient(fixture.Factory);
        await other.PostAsync($"/api/public/artists/{s.Slug}/bookings", s.Booking(taken, "walkin@example.com"));
        var conflict = await s.Artist.PostAsync($"{path}/schedule", Batch("AllOrNothing"), HttpStatusCode.Conflict);
        Assert.Equal("slot_unavailable", conflict["code"]!.GetValue<string>());
        Assert.Contains(sessions[1].ToString(), conflict["sessions"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.All((await s.Artist.GetAsync(path))["sessions"]!.AsArray(), x => Assert.Null(x!["appointmentId"]));

        // Progressive keeps what fits.
        var progressive = await s.Artist.PostAsync($"{path}/schedule", Batch("Progressive"));
        var items = progressive["items"]!.AsArray();
        Assert.NotNull(items.Single(i => i!["sessionId"]!.GetValue<Guid>() == sessions[0])!["appointmentId"]);
        Assert.NotNull(items.Single(i => i!["sessionId"]!.GetValue<Guid>() == sessions[1])!["error"]);
        Assert.Equal("Scheduled", progressive["project"]!["status"]!.GetValue<string>());
        Assert.Single((await client.GetAsync($"/api/client/{token}"))["appointments"]!.AsArray());
    }
}
