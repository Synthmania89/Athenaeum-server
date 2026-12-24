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
    public DbSet<Person> People => Set<Person>();
    public DbSet<Credit> Credits => Set<Credit>();
    public DbSet<Work> Works => Set<Work>();
    public DbSet<Edition> Editions => Set<Edition>();
    public DbSet<Artwork> Artworks => Set<Artwork>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserLibraryAccess> UserLibraryAccess => Set<UserLibraryAccess>();
    public DbSet<Progress> Progress => Set<Progress>();
    public DbSet<PodcastFeed> PodcastFeeds => Set<PodcastFeed>();
    public DbSet<PodcastEpisode> PodcastEpisodes => Set<PodcastEpisode>();
    public DbSet<KoreaderPlace> KoreaderPlaces => Set<KoreaderPlace>();
    public DbSet<FileDigest> FileDigests => Set<FileDigest>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    /// <summary>
    /// Every write of a series, whoever makes it (scan, provider, administrator), settles whether it is for adults; and new names, on a series or
    /// on a book, send it back to the index of people and works.
    /// </summary>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default) { MarkAdult(); return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct); }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) { MarkAdult(); return base.SaveChanges(acceptAllChangesOnSuccess); }

    private void MarkAdult()
    {
        foreach (var e in ChangeTracker.Entries<Series>())
            if (e.State is EntityState.Added or EntityState.Modified)
            {
                e.Entity.Adult = AdultContent.Is(e.Entity.AgeRating, e.Entity.Genres, e.Entity.Tags);
                if (e.State == EntityState.Modified && !e.Property(x => x.Indexed).IsModified && (e.Property(x => x.Authors).IsModified || e.Property(x => x.Artists).IsModified || e.Property(x => x.Narrators).IsModified)) Again(e.Property(x => x.Indexed));
            }
        foreach (var e in ChangeTracker.Entries<Item>())
            if (e.State == EntityState.Modified && !e.Property(x => x.Indexed).IsModified && new[] { nameof(Item.Authors), nameof(Item.Artists), nameof(Item.Narrators), nameof(Item.Guests), nameof(Item.Title), nameof(Item.Isbn), nameof(Item.ProviderIds) }.Any(p => e.Property(p).IsModified)) Again(e.Property(x => x.Indexed));
    }

    /// <summary>Written even when it was false already in this copy: the index may have gone over the row since it was read.</summary>
    private static void Again(Microsoft.EntityFrameworkCore.ChangeTracking.PropertyEntry<Item, bool> indexed) { indexed.CurrentValue = false; indexed.IsModified = true; }
    private static void Again(Microsoft.EntityFrameworkCore.ChangeTracking.PropertyEntry<Series, bool> indexed) { indexed.CurrentValue = false; indexed.IsModified = true; }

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

        b.Entity<Item>(e =>
        {
            e.HasIndex(x => x.WorkId);
            e.HasIndex(x => x.Indexed);
            e.HasIndex(x => x.Saga);
            // No foreign key on WorkId: adding one would copy the whole table at the first start, and works are only removed when nothing points to them.
        });
        b.Entity<Series>(e => e.HasIndex(x => x.Indexed));
        b.Entity<Person>(e => { e.HasIndex(x => x.Key).IsUnique(); e.HasIndex(x => x.SortName); });
        b.Entity<Credit>(e =>
        {
            e.HasIndex(x => new { x.PersonId, x.Role });
            e.HasIndex(x => x.SeriesId);
            e.HasIndex(x => x.ItemId);
            e.HasOne<Person>().WithMany().HasForeignKey(x => x.PersonId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Series>().WithMany().HasForeignKey(x => x.SeriesId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Work>(e => e.HasIndex(x => x.Key).IsUnique());
        b.Entity<Edition>(e =>
        {
            e.HasIndex(x => x.WorkId);
            e.HasOne<Work>().WithMany().HasForeignKey(x => x.WorkId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Artwork>(e => e.HasKey(x => x.Key));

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
