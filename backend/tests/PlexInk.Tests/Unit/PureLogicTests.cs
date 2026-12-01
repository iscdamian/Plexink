using PlexInk.Core.Artists;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Media;
using PlexInk.Core.Projects;
using PlexInk.Core.Scheduling;

namespace PlexInk.Tests.Unit;

public sealed class DepositMathTests
{
    [Theory]
    [InlineData(50_000, DepositKind.Percent, 20, 10_000)]
    [InlineData(12_345, DepositKind.Percent, 10, 1_235)] // 1234.5 rounds half up
    [InlineData(12_344, DepositKind.Percent, 10, 1_234)]
    [InlineData(50_000, DepositKind.Fixed, 7_500, 7_500)]
    [InlineData(50_000, DepositKind.None, 99, 0)]
    public void Deposit_is_computed_in_minor_units(long total, DepositKind kind, long value, long expected) =>
        Assert.Equal(expected, Money.Deposit(total, kind, value));

    private static QuoteRevision Quote(QuoteStatus status, long deposit) => new() { Status = status, DepositMinor = deposit };

    [Fact]
    public void Project_status_is_derived_from_facts()
    {
        var project = new TattooProject();
        var accepted = Quote(QuoteStatus.Accepted, 10_000);
        ProjectService.Facts F(IEnumerable<DepositRecord>? d = null, IEnumerable<TattooSession>? s = null) => new([accepted], (d ?? []).ToList(), (s ?? []).ToList());

        Assert.Equal(ProjectStatus.Quoting, ProjectService.Derive(project, new ProjectService.Facts([Quote(QuoteStatus.Draft, 0)], [], [])).Status);
        Assert.Equal(ProjectStatus.AwaitingClient, ProjectService.Derive(project, new ProjectService.Facts([Quote(QuoteStatus.Sent, 0)], [], [])).Status);
        Assert.Equal(ProjectStatus.AwaitingDeposit, ProjectService.Derive(project, F()).Status);

        // Unreconciled or partial deposits don't satisfy the gate.
        var pending = new DepositRecord { QuoteRevisionId = accepted.Id, AmountMinor = 10_000, Status = DepositStatus.Recorded };
        var half = new DepositRecord { QuoteRevisionId = accepted.Id, AmountMinor = 5_000, Status = DepositStatus.Reconciled };
        Assert.Equal(ProjectStatus.AwaitingDeposit, ProjectService.Derive(project, F([pending, half])).Status);

        var rest = new DepositRecord { QuoteRevisionId = accepted.Id, AmountMinor = 5_000, Status = DepositStatus.Reconciled };
        Assert.Equal((ProjectStatus.ReadyToSchedule, 10_000L, 10_000L), ProjectService.Derive(project, F([half, rest])));
        Assert.Equal(ProjectStatus.Scheduled, ProjectService.Derive(project, F([half, rest], [new TattooSession { Status = SessionStatus.Scheduled }])).Status);

        project.CancelledAt = DateTimeOffset.UtcNow;
        Assert.Equal(ProjectStatus.Cancelled, ProjectService.Derive(project, F([half, rest])).Status);
    }
}

public sealed class CustomCssSanitizerTests
{
    [Theory]
    [InlineData("h1 { background: url(https://evil.test/x.png) }")]
    [InlineData("@import 'https://evil.test/x.css';")]
    [InlineData("h1 { color: red } </style><script>alert(1)</script>")]
    [InlineData("h1 { content: '\\3c' }")]
    [InlineData("h1 { color: red } }")]
    [InlineData("h1 { color: red")]
    [InlineData("/* hidden */ @IMPORT 'x';")]
    public void Rejects_external_resources_escapes_and_unbalanced_blocks(string css) =>
        Assert.Equal(ErrorCodes.ValidationFailed, Assert.Throws<AppException>(() => CustomCssSanitizer.Sanitize(css)).Code);

    [Fact]
    public void Keeps_plain_css_and_strips_comments() =>
        Assert.Equal("h1 { color: var(--accent); letter-spacing: .1em }", CustomCssSanitizer.Sanitize("/* hi */ h1 { color: var(--accent); letter-spacing: .1em } "));
}

public sealed class IcalParseTests
{
    private const string Feed = """
        BEGIN:VCALENDAR
        VERSION:2.0
        PRODID:-//Google Inc//Google Calendar 70.9054//EN
        BEGIN:VEVENT
        UID:busy-1
        DTSTART:20260610T150000Z
        DTEND:20260610T170000Z
        SUMMARY:Dentist
        END:VEVENT
        BEGIN:VEVENT
        UID:free-1
        DTSTART:20260611T150000Z
        DTEND:20260611T170000Z
        TRANSP:TRANSPARENT
        SUMMARY:Reminder
        END:VEVENT
        BEGIN:VEVENT
        UID:cancelled-1
        DTSTART:20260612T150000Z
        DTEND:20260612T170000Z
        STATUS:CANCELLED
        END:VEVENT
        BEGIN:VEVENT
        UID:allday-1
        DTSTART;VALUE=DATE:20260615
        DTEND;VALUE=DATE:20260616
        SUMMARY:Convention
        END:VEVENT
        BEGIN:VEVENT
        UID:weekly-1
        DTSTART;TZID=America/Chicago:20260601T090000
        DTEND;TZID=America/Chicago:20260601T100000
        RRULE:FREQ=WEEKLY;COUNT=3
        SUMMARY:Gym
        END:VEVENT
        END:VCALENDAR
        """;

    [Fact]
    public void Imports_busy_events_skipping_free_and_cancelled_and_expanding_recurrences()
    {
        var chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
        var busy = IcalService.Parse(Feed.Replace("\r\n", "\n").Replace("\n", "\r\n"), chicago, new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Contains(busy, b => b.Uid == "busy-1" && b.StartsAt == new DateTimeOffset(2026, 6, 10, 15, 0, 0, TimeSpan.Zero));
        Assert.DoesNotContain(busy, b => b.Uid == "free-1" || b.Uid == "cancelled-1");
        var allDay = Assert.Single(busy, b => b.Uid == "allday-1");
        Assert.True(allDay.AllDay);
        Assert.Equal(new DateTimeOffset(2026, 6, 15, 5, 0, 0, TimeSpan.Zero), allDay.StartsAt); // local midnight CDT
        var gym = busy.Where(b => b.Uid == "weekly-1").OrderBy(b => b.StartsAt).ToList();
        Assert.Equal(3, gym.Count);
        Assert.Equal(new DateTimeOffset(2026, 6, 1, 14, 0, 0, TimeSpan.Zero), gym[0].StartsAt);
    }

    [Fact]
    public void Rejects_garbage() =>
        Assert.Throws<AppException>(() => IcalService.Parse("not a calendar", TimeZoneInfo.Utc, DateTimeOffset.UtcNow));
}

public sealed class ImageSanitizerTests
{
    [Fact]
    public void Strips_exif_from_jpeg_and_rejects_non_images()
    {
        byte[] exif = [0xFF, 0xE1, 0x00, 0x0A, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'G', (byte)'P'];
        byte[] jfif = [0xFF, 0xE0, 0x00, 0x04, 0x4A, 0x46];
        byte[] scan = [0xFF, 0xDA, 0x00, 0x04, 0x01, 0x02, 0x11, 0x22, 0xFF, 0xD9];
        byte[] jpeg = [0xFF, 0xD8, .. exif, .. jfif, .. scan];

        var clean = ImageSanitizer.Clean(jpeg, 1024);

        Assert.Equal("image/jpeg", clean.ContentType);
        Assert.Equal([0xFF, 0xD8, .. jfif, .. scan], clean.Content);
        Assert.Throws<AppException>(() => ImageSanitizer.Clean("<svg onload=alert(1)>"u8.ToArray(), 1024));
    }
}
