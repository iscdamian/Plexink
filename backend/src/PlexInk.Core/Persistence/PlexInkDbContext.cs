using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlexInk.Core.Domain;

namespace PlexInk.Core.Persistence;

public sealed class PlexInkDbContext(DbContextOptions<PlexInkDbContext> options) : DbContext(options)
{
    public const string AppointmentOverlapConstraint = "ex_appointments_no_overlap";

    public DbSet<User> Users => Set<User>();

    public DbSet<LoginToken> LoginTokens => Set<LoginToken>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<Artist> Artists => Set<Artist>();

    public DbSet<PortfolioItem> PortfolioItems => Set<PortfolioItem>();

    public DbSet<Location> Locations => Set<Location>();

    public DbSet<AvailabilityRule> AvailabilityRules => Set<AvailabilityRule>();

    public DbSet<ServiceOffering> Services => Set<ServiceOffering>();

    public DbSet<TimeBlock> TimeBlocks => Set<TimeBlock>();

    public DbSet<IcalFeed> IcalFeeds => Set<IcalFeed>();

    public DbSet<Appointment> Appointments => Set<Appointment>();

    public DbSet<AppointmentEvent> AppointmentEvents => Set<AppointmentEvent>();

    public DbSet<ClientContact> ClientContacts => Set<ClientContact>();

    public DbSet<ClientAccessToken> ClientAccessTokens => Set<ClientAccessToken>();

    public DbSet<TattooRequest> Requests => Set<TattooRequest>();

    public DbSet<RequestImage> RequestImages => Set<RequestImage>();

    public DbSet<RequestAction> RequestActions => Set<RequestAction>();

    public DbSet<Message> Messages => Set<Message>();

    public DbSet<TattooProject> Projects => Set<TattooProject>();

    public DbSet<QuoteRevision> Quotes => Set<QuoteRevision>();

    public DbSet<DepositRecord> Deposits => Set<DepositRecord>();

    public DbSet<TattooSession> Sessions => Set<TattooSession>();

    public DbSet<BackgroundJob> BackgroundJobs => Set<BackgroundJob>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        foreach (var enumType in typeof(Language).Assembly.GetTypes().Where(t => t.IsEnum && t.Namespace == typeof(Language).Namespace))
        {
            configurationBuilder.Properties(enumType).HaveConversion<string>().HaveMaxLength(32);
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("btree_gist");

        modelBuilder.Entity<User>(b =>
        {
            b.Property(x => x.Email).HasMaxLength(254);
            b.HasIndex(x => x.Email).IsUnique();
        });

        modelBuilder.Entity<LoginToken>(b =>
        {
            b.Property(x => x.Email).HasMaxLength(254);
            b.Property(x => x.TokenHash).HasMaxLength(64);
            b.Property(x => x.CodeHash).HasMaxLength(64);
            b.Property(x => x.ReturnPath).HasMaxLength(512);
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => new { x.Email, x.CreatedAt });
        });

        modelBuilder.Entity<UserSession>(b =>
        {
            b.Property(x => x.TokenHash).HasMaxLength(64);
            b.Property(x => x.UserAgent).HasMaxLength(512);
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => x.UserId);
            b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Artist>(b =>
        {
            b.Property(x => x.Slug).HasMaxLength(40);
            b.Property(x => x.DisplayName).HasMaxLength(80);
            b.Property(x => x.Bio).HasMaxLength(2000);
            b.Property(x => x.InstagramHandle).HasMaxLength(60);
            b.Property(x => x.Country).HasMaxLength(2);
            b.Property(x => x.Currency).HasMaxLength(3);
            b.Property(x => x.TimeZone).HasMaxLength(64);
            b.Property(x => x.ThemeKey).HasMaxLength(32);
            b.Property(x => x.CustomCssDraft).HasMaxLength(20_000);
            b.Property(x => x.CustomCssPublished).HasMaxLength(20_000);
            b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => x.Slug).IsUnique();
            b.HasIndex(x => x.UserId).IsUnique();
            b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PortfolioItem>(b =>
        {
            b.Property(x => x.StorageKey).HasMaxLength(200);
            b.Property(x => x.ContentType).HasMaxLength(64);
            b.Property(x => x.Caption).HasMaxLength(280);
            b.HasIndex(x => new { x.ArtistId, x.SortOrder });
            ArtistOwned(b);
        });

        modelBuilder.Entity<Location>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(80);
            b.Property(x => x.Address).HasMaxLength(300);
            b.Property(x => x.City).HasMaxLength(80);
            b.Property(x => x.Country).HasMaxLength(2);
            b.Property(x => x.TimeZone).HasMaxLength(64);
            b.HasIndex(x => x.ArtistId);
            ArtistOwned(b);
        });

        modelBuilder.Entity<AvailabilityRule>(b =>
        {
            b.Property(x => x.Label).HasMaxLength(80);
            b.HasIndex(x => x.ArtistId);
            b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Cascade);
            ArtistOwned(b);
        });

        modelBuilder.Entity<ServiceOffering>(b =>
        {
            b.Property(x => x.Title).HasMaxLength(80);
            b.Property(x => x.Description).HasMaxLength(1000);
            b.HasIndex(x => x.ArtistId);
            ArtistOwned(b);
        });

        modelBuilder.Entity<TimeBlock>(b =>
        {
            b.Property(x => x.Title).HasMaxLength(200);
            b.Property(x => x.ExternalUid).HasMaxLength(500);
            b.HasIndex(x => new { x.ArtistId, x.StartsAt });
            b.HasIndex(x => x.IcalFeedId);
            b.HasOne<IcalFeed>().WithMany().HasForeignKey(x => x.IcalFeedId).OnDelete(DeleteBehavior.Cascade);
            ArtistOwned(b);
        });

        modelBuilder.Entity<IcalFeed>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(80);
            b.Property(x => x.UrlEncrypted).HasMaxLength(4000);
            b.Property(x => x.UrlHint).HasMaxLength(120);
            b.Property(x => x.LastError).HasMaxLength(500);
            b.HasIndex(x => x.ArtistId);
            ArtistOwned(b);
        });

        modelBuilder.Entity<Appointment>(b =>
        {
            b.Property(x => x.ClientName).HasMaxLength(120);
            b.Property(x => x.TimeZone).HasMaxLength(64);
            b.Property(x => x.Notes).HasMaxLength(2000);
            b.Property(x => x.IdempotencyKey).HasMaxLength(100);
            b.Property(x => x.CancelReason).HasMaxLength(500);
            b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.ArtistId, x.StartsAt });
            b.HasIndex(x => new { x.ArtistId, x.IdempotencyKey }).IsUnique().HasFilter("idempotency_key IS NOT NULL");
            b.HasIndex(x => x.SessionId);
            b.HasIndex(x => x.ProjectId);
            b.HasIndex(x => new { x.Status, x.HoldExpiresAt });
            b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ServiceOffering>().WithMany().HasForeignKey(x => x.ServiceOfferingId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne<ClientContact>().WithMany().HasForeignKey(x => x.ClientContactId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne<TattooProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne<TattooSession>().WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.SetNull);
            ArtistOwned(b);
        });

        modelBuilder.Entity<AppointmentEvent>(b =>
        {
            b.Property(x => x.Kind).HasMaxLength(40);
            b.Property(x => x.Note).HasMaxLength(500);
            b.HasIndex(x => x.AppointmentId);
            b.HasOne<Appointment>().WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ClientContact>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(120);
            b.Property(x => x.Email).HasMaxLength(254);
            b.Property(x => x.Phone).HasMaxLength(40);
            b.HasIndex(x => new { x.ArtistId, x.Email }).IsUnique();
            ArtistOwned(b);
        });

        modelBuilder.Entity<ClientAccessToken>(b =>
        {
            b.Property(x => x.TokenHash).HasMaxLength(64);
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => x.ClientContactId);
            b.HasOne<ClientContact>().WithMany().HasForeignKey(x => x.ClientContactId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<TattooRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Appointment>().WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TattooRequest>(b =>
        {
            b.Property(x => x.ClientName).HasMaxLength(120);
            b.Property(x => x.Idea).HasMaxLength(4000);
            b.Property(x => x.Placement).HasMaxLength(120);
            b.Property(x => x.Size).HasMaxLength(120);
            b.Property(x => x.Style).HasMaxLength(60);
            b.Property(x => x.BudgetCurrency).HasMaxLength(3);
            b.Property(x => x.DateFlexibility).HasMaxLength(200);
            b.Property(x => x.PreferredDates).HasMaxLength(500);
            b.Property(x => x.IdempotencyKey).HasMaxLength(100);
            b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.ArtistId, x.IdempotencyKey }).IsUnique();
            b.HasIndex(x => new { x.ArtistId, x.TriageStatus, x.CreatedAt });
            b.HasOne<ClientContact>().WithMany().HasForeignKey(x => x.ClientContactId).OnDelete(DeleteBehavior.Cascade);
            ArtistOwned(b);
        });

        modelBuilder.Entity<RequestImage>(b =>
        {
            b.Property(x => x.StorageKey).HasMaxLength(200);
            b.Property(x => x.ContentType).HasMaxLength(64);
            b.HasIndex(x => x.RequestId);
            b.HasOne<TattooRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RequestAction>(b =>
        {
            b.Property(x => x.IdempotencyKey).HasMaxLength(100);
            b.HasIndex(x => new { x.RequestId, x.IdempotencyKey }).IsUnique();
            b.HasOne<TattooRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Message>(b =>
        {
            b.Property(x => x.Body).HasMaxLength(4000);
            b.HasIndex(x => new { x.RequestId, x.CreatedAt });
            b.HasOne<TattooRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TattooProject>(b =>
        {
            b.Property(x => x.Currency).HasMaxLength(3);
            b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => x.RequestId).IsUnique();
            b.HasIndex(x => x.ArtistId);
            b.HasOne<TattooRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<ClientContact>().WithMany().HasForeignKey(x => x.ClientContactId).OnDelete(DeleteBehavior.NoAction);
            ArtistOwned(b);
        });

        modelBuilder.Entity<QuoteRevision>(b =>
        {
            b.Property(x => x.Currency).HasMaxLength(3);
            b.Property(x => x.Notes).HasMaxLength(2000);
            b.Property(x => x.Terms).HasMaxLength(2000);
            b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.ProjectId, x.Number }).IsUnique();
            b.HasOne<TattooProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DepositRecord>(b =>
        {
            b.Property(x => x.Currency).HasMaxLength(3);
            b.Property(x => x.Reference).HasMaxLength(200);
            b.Property(x => x.PayeeName).HasMaxLength(120);
            b.HasIndex(x => x.ProjectId);
            b.HasOne<TattooProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<QuoteRevision>().WithMany().HasForeignKey(x => x.QuoteRevisionId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<TattooSession>(b =>
        {
            b.Property(x => x.Notes).HasMaxLength(1000);
            b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.ProjectId, x.Number }).IsUnique();
            b.HasIndex(x => x.AppointmentId).IsUnique().HasFilter("appointment_id IS NOT NULL");
            b.HasOne<TattooProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<BackgroundJob>(b =>
        {
            b.Property(x => x.JobType).HasMaxLength(60);
            b.Property(x => x.LeaseOwner).HasMaxLength(120);
            b.Property(x => x.LastError).HasMaxLength(1000);
            b.HasIndex(x => new { x.Status, x.NextAttemptAt });
            b.HasIndex(x => new { x.JobType, x.AggregateId });
        });
    }

    private static void ArtistOwned<T>(EntityTypeBuilder<T> b, DeleteBehavior onDelete = DeleteBehavior.Cascade)
        where T : class =>
        b.HasOne<Artist>().WithMany().HasForeignKey("ArtistId").OnDelete(onDelete);

    public void ClearChangeTracker() => ChangeTracker.Clear();
}
