using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Library> Libraries => Set<Library>();
    public DbSet<Series> Series => Set<Series>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<Arrangement> Arrangements => Set<Arrangement>();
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
    public DbSet<BookRead> BookReads => Set<BookRead>();
    public DbSet<ReadingSession> ReadingSessions => Set<ReadingSession>();
    public DbSet<WantedBook> WantedBooks => Set<WantedBook>();
    public DbSet<Mark> Marks => Set<Mark>();
    public DbSet<HourTotal> HourTotals => Set<HourTotal>();
    public DbSet<ScanRun> ScanRuns => Set<ScanRun>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Change> Changes => Set<Change>();
    public DbSet<Arrival> Arrivals => Set<Arrival>();
    public DbSet<FileStep> FileSteps => Set<FileStep>();
    public DbSet<SpokenAnchor> SpokenAnchors => Set<SpokenAnchor>();
    public DbSet<PodcastFeed> PodcastFeeds => Set<PodcastFeed>();
    public DbSet<PodcastEpisode> PodcastEpisodes => Set<PodcastEpisode>();
    public DbSet<KoreaderPlace> KoreaderPlaces => Set<KoreaderPlace>();
    public DbSet<FileDigest> FileDigests => Set<FileDigest>();
    public DbSet<BesideNote> BesideNotes => Set<BesideNote>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    /// <summary>
    /// Every write of a series, whoever makes it (scan, provider, administrator), settles whether it is for adults; and new names, on a series or
    /// on a book, send it back to the index of people and works.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default) { Care.NameRules.OnSave(this); KeepByHand(); MarkAdult(); var said = Said(); var n = await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct); Beside.Ring(said()); return n; }
    public override int SaveChanges(bool acceptAllChangesOnSuccess) { Care.NameRules.OnSave(this); KeepByHand(); MarkAdult(); var said = Said(); var n = base.SaveChanges(acceptAllChangesOnSuccess); Beside.Ring(said()); return n; }

    /// <summary>The series where what is written next to the books is not true any more.</summary>
    private Func<List<int>> Said()
    {
        var items = ChangeTracker.Entries<Item>().Where(e => e.State == EntityState.Added || (e.State == EntityState.Modified && (e.Property(x => x.Path).IsModified || OfItem.Any(p => e.Property(p).IsModified)))).Select(e => e.Entity).ToList();
        var series = ChangeTracker.Entries<Series>().Where(e => e.State == EntityState.Added || (e.State == EntityState.Modified && (e.Property(x => x.FolderPath).IsModified || OfSeries.Any(p => e.Property(p).IsModified)))).Select(e => e.Entity).ToList();
        // A new one gets its number when it is saved.
        return () => [.. items.Select(i => i.SeriesId).Concat(series.Select(s => s.Id)).Where(id => id > 0).Distinct()];
    }

    /// <summary>The server settles what an older version left: nobody changed anything yet.</summary>
    internal bool Settling { get; set; }

    private static readonly string[] OfItem =
    [
        nameof(Item.Title), nameof(Item.Number), nameof(Item.NumberLabel), nameof(Item.NumberKind), nameof(Item.IsSpecial), nameof(Item.Summary), nameof(Item.Authors), nameof(Item.Artists), nameof(Item.Narrators), nameof(Item.Guests),
        nameof(Item.Genres), nameof(Item.Tags), nameof(Item.Publisher), nameof(Item.Language), nameof(Item.Isbn), nameof(Item.Year), nameof(Item.AgeRating), nameof(Item.Rating), nameof(Item.PublishedAt), nameof(Item.Saga), nameof(Item.SagaNumber),
        nameof(Item.ProviderIds), nameof(Item.LockedFields), nameof(Item.Custom), nameof(Item.CoverKey), nameof(Item.CoverBlurhash), nameof(Item.CoverAspect), nameof(Item.CoverLocked),
    ];
    private static readonly string[] OfSeries =
    [
        nameof(Data.Series.Name), nameof(Data.Series.OriginalName), nameof(Data.Series.Summary), nameof(Data.Series.Authors), nameof(Data.Series.Artists), nameof(Data.Series.Narrators), nameof(Data.Series.Studios), nameof(Data.Series.Form), nameof(Data.Series.Genres), nameof(Data.Series.Tags),
        nameof(Data.Series.Publisher), nameof(Data.Series.Language), nameof(Data.Series.Year), nameof(Data.Series.Status), nameof(Data.Series.AgeRating), nameof(Data.Series.Rating), nameof(Data.Series.ReadingMode), nameof(Data.Series.Origin), nameof(Data.Series.LongStrip),
        nameof(Data.Series.ProviderIds), nameof(Data.Series.LockedFields), nameof(Data.Series.Custom), nameof(Data.Series.CoverKey), nameof(Data.Series.CoverBlurhash), nameof(Data.Series.CoverAspect), nameof(Data.Series.CoverLocked),
        nameof(Data.Series.BackdropKey), nameof(Data.Series.BackdropBlurhash), nameof(Data.Series.BackdropSource), nameof(Data.Series.BannerKey), nameof(Data.Series.PosterKey),
    ];

    /// <summary>
    /// What an administrator changed is theirs, whoever writes and wherever they are in the program. The first change by hand marks the book or the series
    /// as customized; from then on a scan, a source or the server itself cannot change what it says, nor its numbers at the sources, nor its pictures. What
    /// is blank may still be filled, unless somebody emptied it. Only a request about that very one does more (<see cref="ByHand.Now"/>).
    /// Facts about the file (pages, size, path) follow the file as before.
    /// </summary>
    private void KeepByHand()
    {
        if (Settling) return;
        if (ChangeTracker.AutoDetectChangesEnabled) ChangeTracker.DetectChanges();
        var items = ChangeTracker.Entries<Item>().Where(e => e.State == EntityState.Modified).ToList();
        var series = ChangeTracker.Entries<Series>().Where(e => e.State == EntityState.Modified).ToList();
        if (items.Count == 0 && series.Count == 0) return;
        var now = ByHand.Now;
        // A book alone in its series and the page of that series are one.
        int? page = now == null ? null : now.Item ? Items.AsNoTracking().Where(i => i.Id == now.Id && i.Series!.ItemCount == 1).Select(i => (int?)i.SeriesId).FirstOrDefault() : now.Id;
        var alone = now != null && page != null && (now.Item || (items.Count > 0 && Series.AsNoTracking().Any(s => s.Id == page && s.ItemCount == 1)));
        bool Mine(object e) => now != null && e switch { Item i => now.Item ? i.Id == now.Id : alone && i.SeriesId == page, Series s => s.Id == page, _ => false };

        if (now?.Hand == ByHand.Hand.Writes)
        {
            // Handed back to the server on purpose: that is a change by hand too.
            foreach (var e in items.Where(e => Mine(e.Entity) && !e.Property(x => x.Custom).IsModified && OfItem.Any(p => e.Property(p).IsModified))) e.Entity.Custom = true;
            foreach (var e in series.Where(e => Mine(e.Entity) && !e.Property(x => x.Custom).IsModified && OfSeries.Any(p => e.Property(p).IsModified))) e.Entity.Custom = true;
        }
        // Asked of the table and not of these copies: somebody may have written since they were read.
        foreach (var some in items.Where(e => !Mine(e.Entity)).Chunk(400))
        {
            var ids = some.Select(e => e.Entity.Id).ToList(); var kept = Items.AsNoTracking().Where(i => i.Custom && ids.Contains(i.Id)).ToDictionary(i => i.Id);
            foreach (var e in some) if (kept.TryGetValue(e.Entity.Id, out var was)) Keep(e, Entry(was), OfItem, was.LockedFields, was.CoverLocked, e.Entity.CoverLocked, was.MetadataFetchedAt == null);
        }
        // What somebody writes on a book is gathered on the page of its series: its authors, its average rating. Whoever does that looks at the padlocks.
        int? around = now is { Hand: ByHand.Hand.Writes, Item: true } && series.Count > 0 ? Items.AsNoTracking().Where(i => i.Id == now.Id).Select(i => (int?)i.SeriesId).FirstOrDefault() : null;
        foreach (var some in series.Where(e => !Mine(e.Entity) && e.Entity.Id != around).Chunk(400))
        {
            var ids = some.Select(e => e.Entity.Id).ToList(); var kept = Series.AsNoTracking().Where(s => s.Custom && ids.Contains(s.Id)).ToDictionary(s => s.Id);
            foreach (var e in some)
            {
                if (!kept.TryGetValue(e.Entity.Id, out var was)) continue;
                var renamed = e.Property(x => x.Name).IsModified && e.Entity.Name != was.Name;
                Keep(e, Entry(was), OfSeries, was.LockedFields, was.CoverLocked, e.Entity.CoverLocked, was.MetadataFetchedAt == null);
                if (renamed) e.Entity.SortName = was.SortName;
            }
        }
    }

    private static bool Blank(object? v) => v is null or "" or "{}";

    /// <summary>Puts back what a customized entry said (<paramref name="was"/>, as the table has it), but for the blanks.</summary>
    private static void Keep(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry e, Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry was, string[] fields, string lockedFields, bool coverLocked, bool coverTaken, bool neverFound)
    {
        var locked = ByHand.Locks(lockedFields);
        object? Was(string field) => was.Property(field).CurrentValue;
        bool Free(string field) => field switch
        {
            nameof(Item.LockedFields) or nameof(Item.Custom) or nameof(Item.IsSpecial) or nameof(Data.Series.Name) => false,
            nameof(Item.Number) or nameof(Item.NumberLabel) or nameof(Item.NumberKind) => Blank(Was(nameof(Item.Number))) && Blank(Was(nameof(Item.NumberLabel))) && !locked.Contains("number"),
            nameof(Item.Saga) or nameof(Item.SagaNumber) => Blank(Was(nameof(Item.Saga))) && !locked.Contains("saga"),
            // Its entry at the sources is not looked for again. One that was changed before anybody looked for it still has to be found.
            nameof(Item.ProviderIds) => neverFound && Metadata.MetadataService.ParseIds((string?)Was(field)).Keys.All(k => k == "isbn"),
            // A cover that nobody chose is the one of the file, and follows it.
            nameof(Item.CoverKey) or nameof(Item.CoverBlurhash) or nameof(Item.CoverAspect) or nameof(Item.CoverLocked) => !locked.Contains("cover") && (Blank(Was(nameof(Item.CoverKey))) || (!coverLocked && !coverTaken)),
            // The window of glass stands in for a banner.
            nameof(Data.Series.BackdropKey) or nameof(Data.Series.BackdropBlurhash) or nameof(Data.Series.BackdropSource) =>
                Was(nameof(Data.Series.BackdropSource)) is string from ? from.StartsWith("glass") : Blank(Was(nameof(Data.Series.BackdropKey))),
            // What readers think of it is not the work of an administrator, who has a padlock for the ratings they write.
            nameof(Item.Rating) => !locked.Contains("rating"),
            _ => Blank(Was(field)) && !locked.Contains(char.ToLowerInvariant(field[0]) + field[1..]),
        };
        foreach (var field in fields)
        {
            var p = e.Property(field);
            if (!p.IsModified || Free(field)) continue;
            // A copy that was read before the change by hand says what it was then: it does not go back to it either.
            p.CurrentValue = Was(field); p.IsModified = false;
        }
        var from = e.Property(nameof(Item.Sources));
        if (!from.IsModified) return;
        var said = Metadata.MetadataService.ParseIds((string?)Was(nameof(Item.Sources)));
        foreach (var (field, source) in Metadata.MetadataService.ParseIds((string?)from.CurrentValue))
            if ((field == "rating" || !said.ContainsKey(field)) && fields.FirstOrDefault(f => f.Equals(field == "cover" ? nameof(Item.CoverKey) : field, StringComparison.OrdinalIgnoreCase)) is { } f && e.Property(f).IsModified) said[field] = source;
        from.CurrentValue = said.Count == 0 ? "{}" : System.Text.Json.JsonSerializer.Serialize(said);
    }

    private void MarkAdult()
    {
        foreach (var e in ChangeTracker.Entries<Series>())
            if (e.State is EntityState.Added or EntityState.Modified)
            {
                e.Entity.Adult = AdultContent.Is(e.Entity.AgeRating, e.Entity.Genres, e.Entity.Tags); e.Entity.Age = AdultContent.AgeOf(e.Entity.AgeRating, e.Entity.Genres, e.Entity.Adult == true);
                if (e.State == EntityState.Modified && !e.Property(x => x.Indexed).IsModified && (e.Property(x => x.Authors).IsModified || e.Property(x => x.Artists).IsModified || e.Property(x => x.Narrators).IsModified || e.Property(x => x.Studios).IsModified)) Again(e.Property(x => x.Indexed));
            }
        foreach (var e in ChangeTracker.Entries<Item>())
            if (e.State == EntityState.Modified && !e.Property(x => x.Indexed).IsModified && new[] { nameof(Item.Authors), nameof(Item.Artists), nameof(Item.Narrators), nameof(Item.Guests), nameof(Item.Title), nameof(Item.Isbn), nameof(Item.ProviderIds) }.Any(p => e.Property(p).IsModified)) Again(e.Property(x => x.Indexed));
    }

    /// <summary>Written even when it was false already in this copy: the index may have gone over the row since it was read.</summary>
    private static void Again(Microsoft.EntityFrameworkCore.ChangeTracking.PropertyEntry<Item, bool> indexed) { indexed.CurrentValue = false; indexed.IsModified = true; }
    private static void Again(Microsoft.EntityFrameworkCore.ChangeTracking.PropertyEntry<Series, bool> indexed) { indexed.CurrentValue = false; indexed.IsModified = true; }

    /// <summary>One value of a JSON object, as SQLite reads it.</summary>
    [DbFunction("json_extract", IsBuiltIn = true)] public static string? Json(string? json, string path) => throw new NotSupportedException();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<SecurityEvent>(e => { e.HasIndex(x => x.At); e.HasIndex(x => x.UserId); });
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
        // No foreign key on GroupId either: a group goes when its last series does, and the scanner sees to it.
        b.Entity<Series>(e => { e.HasIndex(x => x.Indexed); e.HasIndex(x => x.GroupId); e.HasIndex(x => x.FamilyId); });
        b.Entity<Group>(e =>
        {
            e.HasIndex(x => new { x.LibraryId, x.Key }).IsUnique();
            e.HasIndex(x => x.PersonKey);
            e.HasOne<Library>().WithMany().HasForeignKey(x => x.LibraryId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Arrangement>(e =>
        {
            e.HasIndex(x => new { x.LibraryId, x.At });
            e.HasOne<Library>().WithMany().HasForeignKey(x => x.LibraryId).OnDelete(DeleteBehavior.Cascade);
        });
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
        b.Entity<BookRead>(e => { e.HasIndex(x => new { x.UserId, x.ItemId }); e.HasIndex(x => new { x.UserId, x.State, x.EndedAt }); });
        b.Entity<ReadingSession>(e => { e.HasIndex(x => new { x.UserId, x.StartedAt }); e.HasIndex(x => x.ReadId); });
        b.Entity<WantedBook>(e => e.HasKey(x => new { x.UserId, x.ItemId }));
        b.Entity<Mark>(e => { e.HasIndex(x => new { x.UserId, x.ItemId }); e.HasIndex(x => new { x.UserId, x.UpdatedAt }); });
        b.Entity<Arrival>(e => e.HasIndex(x => x.State)); b.Entity<FileStep>(e => e.HasIndex(x => x.Batch)); b.Entity<SpokenAnchor>(e => e.HasIndex(x => new { x.BookId, x.AudioId, x.Part, x.Letter }));
        b.Entity<Invite>(e => e.HasIndex(x => x.Hash).IsUnique()); b.Entity<Device>(e => e.HasIndex(x => x.UserId)); b.Entity<Change>(e => e.HasIndex(x => x.At)); b.Entity<User>(e => e.HasIndex(x => x.Subject));
        b.Entity<ScanRun>(e => { e.HasIndex(x => new { x.LibraryId, x.At }); e.HasOne<Library>().WithMany().HasForeignKey(x => x.LibraryId).OnDelete(DeleteBehavior.Cascade); });
        b.Entity<HourTotal>(e => e.HasKey(x => new { x.Hour, x.Name }));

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
        b.Entity<BesideNote>(e => e.HasKey(x => x.Owner));
        b.Entity<Setting>(e => e.HasKey(x => x.Key));
        b.Entity<ApiKey>(e => e.HasIndex(x => x.KeyHash).IsUnique());
    }
}
