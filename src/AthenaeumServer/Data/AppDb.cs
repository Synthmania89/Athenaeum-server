using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Library> Libraries => Set<Library>();
    public DbSet<Series> Series => Set<Series>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<AudioTrack> AudioTracks => Set<AudioTrack>();
    public DbSet<AudioChapter> AudioChapters => Set<AudioChapter>();
    public DbSet<ItemLink> ItemLinks => Set<ItemLink>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserLibraryAccess> UserLibraryAccess => Set<UserLibraryAccess>();
    public DbSet<Progress> Progress => Set<Progress>();
    public DbSet<PodcastFeed> PodcastFeeds => Set<PodcastFeed>();
    public DbSet<PodcastEpisode> PodcastEpisodes => Set<PodcastEpisode>();
    public DbSet<KoreaderPlace> KoreaderPlaces => Set<KoreaderPlace>();
    public DbSet<FileDigest> FileDigests => Set<FileDigest>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    /// <summary>Every write of a series, whoever makes it (scan, provider, administrator), settles whether it is for adults.</summary>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default) { MarkAdult(); return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct); }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) { MarkAdult(); return base.SaveChanges(acceptAllChangesOnSuccess); }

    private void MarkAdult()
    {
        foreach (var e in ChangeTracker.Entries<Series>())
            if (e.State is EntityState.Added or EntityState.Modified) e.Entity.Adult = AdultContent.Is(e.Entity.AgeRating, e.Entity.Genres, e.Entity.Tags);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Library>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Ignore(x => x.PathList);
        });

        b.Entity<Series>(e =>
        {
            e.HasIndex(x => new { x.LibraryId, x.GroupKey }).IsUnique();
            e.HasIndex(x => new { x.LibraryId, x.SortName });
            e.HasIndex(x => new { x.LibraryId, x.AddedAt });
            e.HasIndex(x => new { x.LibraryId, x.UpdatedAt });
            e.HasIndex(x => x.SearchText);
            e.HasOne(x => x.Library).WithMany().HasForeignKey(x => x.LibraryId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Item>(e =>
        {
            e.HasIndex(x => x.Path);
            e.HasIndex(x => new { x.SeriesId, x.SortKey });
            e.HasIndex(x => new { x.LibraryId, x.AddedAt });
            e.HasOne(x => x.Series).WithMany(s => s.Items).HasForeignKey(x => x.SeriesId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Tracks).WithOne().HasForeignKey(t => t.ItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Chapters).WithOne().HasForeignKey(c => c.ItemId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AudioTrack>(e => e.HasIndex(x => new { x.ItemId, x.Index }));
        b.Entity<AudioChapter>(e => e.HasIndex(x => new { x.ItemId, x.Index }));

        // Both sides cascade: a link disappears with either book.
        b.Entity<ItemLink>(e =>
        {
            e.HasKey(x => x.AudioItemId);
            e.Property(x => x.AudioItemId).ValueGeneratedNever();
            e.HasIndex(x => x.BookItemId);
            e.HasOne<Item>().WithOne().HasForeignKey<ItemLink>(x => x.AudioItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Item>().WithMany().HasForeignKey(x => x.BookItemId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<User>(e =>
        {
            e.Ignore(x => x.SeesAdult);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Ignore(x => x.IsAdmin);
        });

        b.Entity<UserLibraryAccess>(e => e.HasKey(x => new { x.UserId, x.LibraryId }));

        b.Entity<Progress>(e =>
        {
            e.HasKey(x => new { x.UserId, x.ItemId });
            e.HasIndex(x => new { x.UserId, x.UpdatedAt });
            e.HasIndex(x => new { x.UserId, x.SeriesId });
        });

        b.Entity<PodcastFeed>(e =>
        {
            e.HasIndex(x => x.Url);
            e.HasIndex(x => x.SeriesId);
            e.HasOne<Library>().WithMany().HasForeignKey(x => x.LibraryId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<PodcastEpisode>(e =>
        {
            e.HasIndex(x => new { x.FeedId, x.Guid }).IsUnique();
            e.HasIndex(x => x.State);
            e.HasOne<PodcastFeed>().WithMany().HasForeignKey(x => x.FeedId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<KoreaderPlace>(e => e.HasKey(x => new { x.UserId, x.Document }));
        b.Entity<FileDigest>(e =>
        {
            e.HasKey(x => x.ItemId);
            e.Property(x => x.ItemId).ValueGeneratedNever();
            e.HasIndex(x => x.Digest);
            e.HasOne<Item>().WithOne().HasForeignKey<FileDigest>(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Setting>(e => e.HasKey(x => x.Key));
        b.Entity<ApiKey>(e => e.HasIndex(x => x.KeyHash).IsUnique());
    }
}
