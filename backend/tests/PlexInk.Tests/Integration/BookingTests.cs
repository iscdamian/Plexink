using System.Net;
using System.Text;
using PlexInk.Core.Scheduling;

namespace PlexInk.Tests.Integration;

[Collection(ApiCollection.Name)]
public sealed class BookingTests(ApiFixture fixture)
{
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    [Fact]
    public async Task Concurrent_bookings_for_one_slot_yield_exactly_one()
    {
        using var s = await ArtistScenario.CreateAsync(fixture);
        var start = TimeZones.ToInstant(s.Day, new TimeOnly(11, 0), Chicago);

        var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
        {
            using var client = new TestClient(fixture.Factory);
            var response = await client.SendAsync(HttpMethod.Post, $"/api/public/artists/{s.Slug}/bookings", s.Booking(start, $"c{i}@example.com"));
            return (response.StatusCode, Body: await response.Content.ReadAsStringAsync());
        }));

        Assert.Single(attempts, a => a.StatusCode == HttpStatusCode.OK);
        Assert.All(attempts.Where(a => a.StatusCode != HttpStatusCode.OK), a =>
        {
            Assert.Equal(HttpStatusCode.Conflict, a.StatusCode);
            Assert.Contains("slot_unavailable", a.Body, StringComparison.Ordinal);
        });
        Assert.DoesNotContain(await s.SlotsAsync(s.Day), slot => slot!["startsAt"]!.GetValue<DateTimeOffset>() == start);
    }

    [Fact]
    public async Task Cancelling_frees_the_slot_for_a_shared_deep_link()
    {
        using var s = await ArtistScenario.CreateAsync(fixture);
        var start = TimeZones.ToInstant(s.Day, new TimeOnly(14, 0), Chicago);
        using var client = new TestClient(fixture.Factory);
        var booked = await client.PostAsync($"/api/public/artists/{s.Slug}/bookings", s.Booking(start, "first@example.com"));
        Assert.DoesNotContain(await s.SlotsAsync(s.Day), slot => slot!["startsAt"]!.GetValue<DateTimeOffset>() == start);

        await s.Artist.PostAsync($"/api/artist/appointments/{booked["appointmentId"]}/cancel", new { reason = "Client sick", notifyClient = true });

        Assert.Contains(await s.SlotsAsync(s.Day), slot => slot!["startsAt"]!.GetValue<DateTimeOffset>() == start);
        using var next = new TestClient(fixture.Factory);
        await next.PostAsync($"/api/public/artists/{s.Slug}/bookings", s.Booking(start, "second@example.com"));
    }

    [Fact]
    public async Task Blocked_days_and_imported_calendar_events_remove_openings()
    {
        using var s = await ArtistScenario.CreateAsync(fixture);
        var block = await s.Artist.PostAsync("/api/artist/blocks", new { startDate = s.Day, endDate = s.Day, allDay = true, title = "Vacation" });
        Assert.Empty(await s.SlotsAsync(s.Day));

        var next = s.Day.AddDays(1);
        var ics = $"""
            BEGIN:VCALENDAR
            VERSION:2.0
            PRODID:-//Google Inc//Google Calendar//EN
            BEGIN:VEVENT
            UID:it-{Guid.NewGuid():N}
            DTSTART;TZID=America/Chicago:{next:yyyyMMdd}T110000
            DTEND;TZID=America/Chicago:{next:yyyyMMdd}T130000
            SUMMARY:Private
            END:VEVENT
            END:VCALENDAR
            """.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Google"), "name" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes(ics)), "file", "basic.ics" },
        };
        var imported = await s.Artist.PostMultipartAsync("/api/artist/ical/import", form);
        Assert.Equal(1, imported["imported"]!.GetValue<int>());

        var local = (await s.SlotsAsync(next)).Select(x => TimeZones.ToLocal(x!["startsAt"]!.GetValue<DateTimeOffset>(), Chicago).ToString("HH:mm")).ToList();
        Assert.Contains("10:00", local);
        Assert.DoesNotContain("11:00", local);
        Assert.DoesNotContain("12:30", local);
        Assert.Contains("13:00", local);

        await TestClient.ExpectAsync(await s.Artist.SendAsync(HttpMethod.Delete, $"/api/artist/blocks/{block["block"]!["id"]}"), HttpStatusCode.NoContent);
        Assert.NotEmpty(await s.SlotsAsync(s.Day));
    }
}
