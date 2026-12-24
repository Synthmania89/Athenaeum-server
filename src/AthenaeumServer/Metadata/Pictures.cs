using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>A source of pictures for one kind of library: what it has, whether it can be asked now, and whether it is one of those the administrator chose.</summary>
public record PictureSourceDto(string Key, string Name, List<ImageKind> Kinds, bool Configured, KeyNeed KeyNeed, string? SignupUrl, string? Description, bool Chosen);

/// <summary>What the "Images" window begins with: the words to look for, others to try, and who can be asked.</summary>
public record PictureStartDto(string Title, string? Author, List<string> Titles, List<string> Words, string Language, List<PictureSourceDto> Sources);

/// <summary>Busy: the source did not answer this time, which is not the same as having nothing.</summary>
public record PictureAnswerDto(List<RemoteImageDto> Images, bool Busy);

/// <summary>
/// Pictures looked for by an administrator, at the source they choose, under the words and in the language they choose (server 2.5). One source at a
/// time: the window asks them all together, and shows the pictures of each as they come.
/// </summary>
public partial class MetadataService
{
    public static string PictureOrderKey(LibraryKind k) => $"images.order.{k.ToString().ToLowerInvariant()}";

    /// <summary>A picture that is shown under this heading.</summary>
    private static bool Shown(ImageKind picture, ImageKind heading) => heading switch
    {
        ImageKind.Cover => IsCover(picture), ImageKind.Banner => picture is ImageKind.Banner or ImageKind.Backdrop, _ => picture == heading,
    };
    private static bool IsCover(ImageKind k) => k is ImageKind.Cover or ImageKind.AudiobookCover;

    /// <summary>Paper has the cover of a book. The square picture of a recording is another thing.</summary>
    private static bool Paper(LibraryKind k) => k is LibraryKind.Book or LibraryKind.Comic or LibraryKind.Manga;

    /// <summary>The kinds of pictures a source can be asked for, for a kind of library.</summary>
    internal static List<ImageKind> PicturesOf(IMetadataProvider p, LibraryKind kind)
    {
        // The first has no pictures, and those of the second are at Commons.
        if (p.Key is "bookbrainz" or "wikidata") return [];
        if (p is CommunityArtProvider) return [ImageKind.Cover, ImageKind.Backdrop, ImageKind.Banner, ImageKind.Poster];
        if (p is IPictureSource own) return [.. own.PicturesFor(kind)];
        var list = new List<ImageKind>();
        if (p.Supports.Contains(KindOf(kind))) list.Add(ImageKind.Cover);
        switch (p.Key, kind)
        {
            // Light novels are there too, and the shops that sell comics sell manga.
            case ("anilist" or "kitsu", LibraryKind.Manga or LibraryKind.Book): list = [ImageKind.Cover, ImageKind.Backdrop]; break;
            case ("itunes" or "openlibrary" or "googlebooks", LibraryKind.Manga): list.Add(ImageKind.Cover); break;
            case ("thebookdb", LibraryKind.Book): list.AddRange([ImageKind.Backdrop, ImageKind.Banner, ImageKind.Poster]); break;
            case ("rss", LibraryKind.Podcast): list.Add(ImageKind.Backdrop); break;
        }
        return list;
    }

    /// <summary>The sources of pictures an administrator chose for a kind of library, in their order. Empty: nobody chose, and the server does as it always did.</summary>
    public List<string> PictureOrder(LibraryKind kind) => [.. settings.Get(PictureOrderKey(kind)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>May the server take a picture from this source by itself, for this kind of library?</summary>
    public bool Takes(LibraryKind kind, string provider) => PictureOrder(kind) is not { Count: > 0 } order || order.Contains(provider, StringComparer.OrdinalIgnoreCase);

    /// <summary>Those the server may ask by itself. The others find pictures by words alone, and somebody has to look at what comes back.</summary>
    public List<PictureSourceDto> OwnPictureSources(LibraryKind kind) => PictureSources(kind).Where(s => s.Key is not ("openverse" or "commons" or "ranobedb")).ToList();

    /// <summary>Every source that has pictures for a kind of library: the chosen ones first, then those that are asked for its texts, then the others.</summary>
    public List<PictureSourceDto> PictureSources(LibraryKind kind)
    {
        var chosen = PictureOrder(kind); var usual = settings.Get(OrderKey(kind)).Split(',', StringSplitOptions.TrimEntries).ToList();
        int Place(string key) => chosen.IndexOf(key) is >= 0 and var a ? a : usual.IndexOf(key) is >= 0 and var b ? 100 + b : 200;
        return providers.Where(Allowed).Select(p => (P: p, Kinds: PicturesOf(p, kind))).Where(x => x.Kinds.Count > 0).DistinctBy(x => x.P.Key)
            .Select((x, n) => (x.P, x.Kinds, N: n)).OrderBy(x => Place(x.P.Key)).ThenBy(x => x.Kinds.Contains(ImageKind.Cover) ? 0 : 1).ThenBy(x => x.N).Select(x =>
            {
                var setup = x.P as IMetadataProviderSetup;
                return new PictureSourceDto(x.P.Key, x.P.Name, x.Kinds, x.P.IsConfigured, setup?.KeyNeed ?? KeyNeed.None, setup?.SignupUrl, setup?.Description, chosen.Count == 0 || chosen.Contains(x.P.Key));
            }).ToList();
    }

    /// <summary>What pictures are looked for: a series, a book alone in its series, a book of a saga, a volume of a comic, an episode.</summary>
    private sealed record Subject(Library Lib, Series Series, Item? Item, List<Item> Books, string Title, string? Author, Dictionary<string, string> Ids)
    {
        public LibraryKind Kind => Lib.Kind;
        /// <summary>A series of books as a whole.</summary>
        public bool Saga => Item == null && Books.Count > 1;
        public bool Episode => Item != null && Kind == LibraryKind.Podcast;
    }

    private Subject SubjectOf(Library lib, Series s, Item i)
    {
        var ids = ParseIds(i.ProviderIds);
        // A volume of a comic is found through its series, and so is a book alone in its own.
        if (!PerItem(lib.Kind) || s.ItemCount <= 1) foreach (var (k, v) in ParseIds(s.ProviderIds)) ids.TryAdd(k, v);
        var q = ItemQuery(i, s, lib);
        var title = PerItem(lib.Kind) ? Tries(q with { Isbn = null }).Select(t => t.Title).FirstOrDefault() ?? q.Title : lib.Kind == LibraryKind.Podcast ? q.Title : NameWithoutNotes(s.Name);
        return new(lib, s, i, [], Bare(title), PerItem(lib.Kind) ? q.Author : null, ids);
    }

    private static string NameWithoutNotes(string name) => Regex.Replace(name, @"\s*[\(\[][^\)\]]*[\)\]]", "").Trim() is { Length: > 1 } bare ? bare : name;

    private async Task<Subject?> SubjectAsync(AppDb db, bool item, int id, CancellationToken ct)
    {
        if (item)
            return await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(x => x!.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is { Series.Library: not null } i ? SubjectOf(i.Series.Library, i.Series, i) : null;
        if (await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is not { Library: not null } s) return null;
        if (!PerItem(s.Library.Kind)) return new(s.Library, s, null, [], NameWithoutNotes(s.Name), null, ParseIds(s.ProviderIds));
        var books = await db.Items.AsNoTracking().Where(x => x.SeriesId == id).OrderBy(x => x.IsSpecial).ThenBy(x => x.SortKey).Take(60).ToListAsync(ct);
        if (books.Count == 1) return SubjectOf(s.Library, s, books[0]);
        var q = SagaQuery(s, s.Library);
        return new(s.Library, s, null, books, q.Title, q.Author, ParseIds(s.ProviderIds));
    }

    public async Task<PictureStartDto?> PictureStartAsync(bool item, int id, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await SubjectAsync(db, item, id, ct) is not { } s) return null;
        var titles = s.Saga ? s.Books.Where(b => !b.IsSpecial).Select(b => SubjectOf(s.Lib, s.Series, b).Title).Take(16)
            : s.Episode ? [s.Series.Name] : s.Item != null && !string.IsNullOrWhiteSpace(s.Item.Saga) ? [s.Item.Saga] : new[] { s.Series.OriginalName }.OfType<string>();
        // For a wide picture a mood does better than a title: "fantasy", "castle".
        var words = Names.Split(s.Item?.Genres ?? s.Series.Genres, false).Take(5);
        List<string> Others(IEnumerable<string> list) => list.Select(t => t.Trim()).Where(t => t.Length > 1 && NameParser.Normalize(t) != NameParser.Normalize(s.Title)).DistinctBy(NameParser.Normalize).ToList();
        return new(s.Title, s.Author, Others(titles), Others(words), Languages.Two(LanguageOf(s.Lib)) ?? "en", PictureSources(s.Kind));
    }

    /// <summary>What one source has. <paramref name="title"/> null: the title of the book itself, and then its numbers at the sources are used as well.</summary>
    public async Task<PictureAnswerDto?> FindPicturesAsync(bool item, int id, string source, ImageKind kind, string? title, string? author, string? language, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await SubjectAsync(db, item, id, ct) is not { } s) return null;
        if (providers.FirstOrDefault(x => x.Key.Equals(source, StringComparison.OrdinalIgnoreCase) && x.IsConfigured && Allowed(x)) is not { } p || !PicturesOf(p, s.Kind).Any(k => Shown(k, kind))) return new([], false);
        Speak(language);
        UseLanguageOf(s.Lib);
        var missed = new StrongBox<bool>(); MetadataContext.Missed.Value = missed;
        title = title?.Trim();
        var own = string.IsNullOrEmpty(title) || NameParser.Normalize(title) == NameParser.Normalize(s.Title);
        // The title of one of its volumes: that very book, with its own numbers.
        if (!own && s.Books.FirstOrDefault(b => NameParser.Normalize(SubjectOf(s.Lib, s.Series, b).Title) == NameParser.Normalize(title)) is { } book) (s, own) = (SubjectOf(s.Lib, s.Series, book), true);
        if (s.Item != null) UseRecordingOf(s.Item);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(28));
        var list = new List<Found>();
        try { await GatherAsync(list, s, p, kind, own ? s.Title : title!, string.IsNullOrWhiteSpace(author) ? (own && author == null ? s.Author : null) : author.Trim(), own, limit.Token); }
        catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogDebug(ex, "Pictures at {Provider}", p.Key); missed.Value = true; }
        return new(Sorted(list, s.Kind, kind).Select(f => Dto(p, f.Image) with { Thumb = f.Thumb, ExternalId = f.ExternalId }).Take(60).ToList(), missed.Value && list.Count == 0);
    }

    /// <summary>A picture, a small one to show in its place, and the number of the entry that has it in full size.</summary>
    private sealed record Found(RemoteImage Image, string? Thumb = null, string? ExternalId = null);

    /// <summary>What may be shown under that heading, in the language that was chosen, each picture once, the right kind first.</summary>
    private IEnumerable<Found> Sorted(IEnumerable<Found> all, LibraryKind library, ImageKind heading)
    {
        var chosen = MetadataContext.Chosen.Value; var paper = Paper(library);
        return all.Where(f => Allowed(f.Image) && Shown(f.Image.Kind, heading) && !(paper && f.Image.Kind == ImageKind.AudiobookCover))
            .Select(f => f with { Image = f.Image with { Language = Languages.Two(f.Image.Language) } }).Where(f => chosen == null || f.Image.Language == null || f.Image.Language == chosen)
            .DistinctBy(f => f.Image.Url).OrderBy(f => heading == ImageKind.Banner ? (f.Image.Kind == ImageKind.Banner ? 0 : 1) : library == LibraryKind.Audiobook && heading == ImageKind.Cover && f.Image.Kind != ImageKind.AudiobookCover ? 1 : 0);
    }

    private async Task GatherAsync(List<Found> list, Subject s, IMetadataProvider p, ImageKind kind, string words, string? author, bool own, CancellationToken ct)
    {
        var ids = own ? s.Ids : [];
        void Add(IEnumerable<RemoteImage> found, string? label = null) => list.AddRange(found.Select(i => new Found(i.Label == null && label != null ? i with { Label = label } : i)));

        if (p is CommunityArtProvider gifts)
        {
            Add(await gifts.FindAsync(ids, own ? Isbn.Clean(s.Item?.Isbn) : null, words, author ?? s.Author ?? FirstAuthor(s.Series.Authors), ct));
            if (own) foreach (var b in s.Books.Take(12)) Add(await gifts.FindAsync(ParseIds(b.ProviderIds), Isbn.Clean(b.Isbn), b.Title ?? "", FirstAuthor(b.Authors) ?? s.Author, ct), b.Title);
            return;
        }
        if (p is IPictureSource pictures)
        {
            var isbns = p is PenguinProvider ? await IsbnsAsync(s, words, author, own, ct) : [];
            Add(await pictures.FindPicturesAsync(new(s.Kind, kind, words, author) { Ids = ids, Isbns = isbns }, ct));
            return;
        }
        if (s.Episode)
        {
            if (p is IEpisodeProvider)
            {
                var show = s.Series; var feed = ids.GetValueOrDefault("rss") ?? await FeedOfAsync(show, ct);
                foreach (var e in (await FindEpisodesAsync(Query(s.Item!, show, feed, words), ct, p.Key)).Where(e => e.Image != null && (e.Show == null || SameShow(e, show, feed))).Take(24)) Add([new RemoteImage(e.Image!) { Page = e.Url }], e.Title);
            }
            // Then the pictures of the show.
            s = s with { Item = null, Title = s.Series.Name, Ids = ParseIds(s.Series.ProviderIds) };
            (words, ids) = (own ? s.Title : words, own ? s.Ids : []);
        }

        // By its numbers.
        var saga = s.Saga && p is IBookSeriesProvider;
        if (ids.TryGetValue(p.Key, out var known))
        {
            if (saga) { if (await GetSagaAsync(p.Key, known, ct) is { } r) Add(r.Entry.Images); }
            else Add(await AllOfAsync(p, known, ct), null);
        }
        if (own) foreach (var b in s.Books.Where(b => !b.IsSpecial).Take(12)) if (ParseIds(b.ProviderIds).GetValueOrDefault(p.Key) is { } number && await SafeGet(p, number, ct) is { } r) Add(r.Images.Take(3), b.Title);

        // By its name.
        var q = new MetadataQuery(s.Kind == LibraryKind.Manga && !p.Supports.Contains(MediaKind.Manga) ? MediaKind.Comic : KindOf(s.Kind), words, author, null, null, LanguageOf(s.Lib)) { Duration = own && s.Item?.Duration > 0 ? s.Item.Duration : null };
        if (Isbn.Clean(words) is { } typed) q = q with { Isbn = typed };
        else if (own && Isbn.Clean(s.Item?.Isbn) is { } number && PerItem(s.Kind)) await Hits(q with { Isbn = number });
        await Hits(q);
        // "Hobb, Robin": some sources know an author under one spelling only.
        if (list.Count == 0 && author != null && q.Isbn == null) await Hits(q with { Author = null });
        // A series as a whole has few covers, or none: those of its first volumes.
        if (own && s.Saga && kind == ImageKind.Cover)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var b in s.Books.Where(b => !b.IsSpecial && !ParseIds(b.ProviderIds).ContainsKey(p.Key)).Take(6))
            {
                if (watch.Elapsed > TimeSpan.FromSeconds(9)) break;
                var ask = q with { Title = SubjectOf(s.Lib, s.Series, b).Title, Isbn = null };
                foreach (var c in (await SafeSearch(p, ask, ct)).Where(c => c.CoverUrl != null && c.Score >= .6 && SameAuthor(author, c.Author) != false).OrderByDescending(c => Weigh(ask, c)).Take(3)) AddHit(c, ask.Kind);
            }
        }
        if (saga && kind == ImageKind.Cover)
            foreach (var c in (await SafeSagas((IBookSeriesProvider)p, q, ct)).Where(c => c.Score >= .85 && SameAuthor(author, c.Author) != false && c.ExternalId != known).OrderByDescending(c => c.Score).Take(2))
                if (await GetSagaAsync(p.Key, c.ExternalId, ct) is { } r) Add(r.Entry.Images, c.Title);

        void AddHit(MetadataCandidate c, MediaKind asked)
        {
            var full = Larger(p.Key, c.CoverUrl!);
            // Sources that know recordings only, and the shelf of recordings of the one that sells both.
            var square = (p.Supports.Contains(MediaKind.Audiobook) && !p.Supports.Contains(MediaKind.Book)) || (p.Key == "itunes" && asked == MediaKind.Audiobook);
            list.Add(new(new RemoteImage(full ?? c.CoverUrl!, square ? ImageKind.AudiobookCover : ImageKind.Cover) { Label = c.Year != null ? $"{c.Title} ({c.Year})" : c.Title, Page = c.Url }, c.CoverUrl, full == null ? c.ExternalId : null));
        }

        async Task Hits(MetadataQuery ask)
        {
            var hits = (await SafeSearch(p, ask, ct)).Where(c => c.Score >= .35 && (!PerItem(s.Kind) || SameAuthor(author, c.Author) != false)).OrderByDescending(c => Weigh(ask with { Author = author }, c)).ToList();
            if (kind == ImageKind.Cover)
                foreach (var c in hits.Where(c => c.CoverUrl != null && c.ExternalId != known).Take(24)) AddHit(c, ask.Kind);
            // The best of them in full: every edition it has, and its wide pictures.
            foreach (var c in hits.Where(c => c.Score >= (kind == ImageKind.Cover ? .8 : .4) && c.ExternalId != known).Take(kind == ImageKind.Cover ? (p is IMetadataImageProvider ? 1 : 0) : 3)) Add(await AllOfAsync(p, c.ExternalId, ct), c.Title);
        }
    }

    /// <summary>Every picture of one entry: its own first, then those of its editions and volumes.</summary>
    private async Task<List<RemoteImage>> AllOfAsync(IMetadataProvider p, string id, CancellationToken ct)
    {
        var list = new List<RemoteImage>();
        if (await SafeGet(p, id, ct) is { } r) list.AddRange(r.Images);
        if (p is IMetadataImageProvider more)
            try { list.AddRange(await more.GetImagesAsync(id, ct)); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "{Provider} images failed", p.Key); }
        return list;
    }

    private async Task<IReadOnlyList<MetadataCandidate>> SafeSagas(IBookSeriesProvider p, MetadataQuery q, CancellationToken ct)
    {
        try { return await p.SearchSeriesAsync(q, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "Series of books failed"); return []; }
    }

    /// <summary>The ISBNs of a book: its own, and those of its editions at Open Library. For a saga, those of its volumes.</summary>
    private async Task<List<string>> IsbnsAsync(Subject s, string words, string? author, bool own, CancellationToken ct)
    {
        var list = new List<string>();
        void Take(string? isbn) { if (Isbn.Clean(isbn) is { } clean) list.Add(clean); }
        if (own) { Take(s.Item?.Isbn); Take(s.Ids.GetValueOrDefault("isbn")); foreach (var b in s.Books) Take(b.Isbn); }
        if (providers.FirstOrDefault(p => p.Key == "openlibrary" && p.IsConfigured && Allowed(p)) is not IEditionProvider library) return list;
        var works = new List<string>();
        if (own) { if (s.Ids.GetValueOrDefault("openlibrary") is { } one) works.Add(one); works.AddRange(s.Books.Select(b => ParseIds(b.ProviderIds).GetValueOrDefault("openlibrary")).OfType<string>().Take(6)); }
        if (works.Count == 0)
            foreach (var title in own && s.Saga ? s.Books.Where(b => !b.IsSpecial).Take(4).Select(b => SubjectOf(s.Lib, s.Series, b).Title) : [words])
                works.AddRange((await SafeSearch((IMetadataProvider)library, new MetadataQuery(MediaKind.Book, title, author), ct)).Where(c => c.Score >= .8 && SameAuthor(author, c.Author) != false).OrderByDescending(c => c.Score).Take(own && s.Saga ? 1 : 2).Select(c => c.ExternalId));
        var chosen = MetadataContext.Chosen.Value;
        foreach (var work in works.Distinct())
            foreach (var e in (await library.GetEditionsAsync(work, ct)).Where(e => e.Format != "audiobook" && (chosen == null || (Languages.Two(e.Language) ?? chosen) == chosen)).Take(own && s.Saga ? 6 : 24)) Take(e.Isbn);
        return list.Distinct().ToList();
    }

    /// <summary>The address of the same picture in full size, at the sources where it can be told. Null: the entry itself has to be asked.</summary>
    private static string? Larger(string provider, string url) => provider switch
    {
        "openlibrary" => Regex.Replace(url, @"-[SM]\.jpg$", "-L.jpg"),
        "itunes" => Regex.Replace(url, @"/\d+x\d+(bb)?(?=\.\w+$)", "/1400x1400bb"),
        "mangadex" => Regex.Replace(url, @"\.(256|512)\.jpg$", ""),
        "musicbrainz" => Regex.Replace(url, @"/front-\d+$", "/front-1200"),
        _ => null,
    };

    /// <summary>The picture somebody clicked on, in full size when its entry has to be asked for it.</summary>
    private async Task<(ThumbResult Thumb, RemoteImage Image)?> TakeAsync(RemoteImageInput input, LibraryKind library, string identity, int[]? sizes, CancellationToken ct)
    {
        var wanted = new List<RemoteImage>();
        if (input.ExternalId is { Length: > 0 } entry && providers.FirstOrDefault(p => p.Key == input.Provider && p.IsConfigured && Allowed(p)) is { } p && await SafeGet(p, entry, ct) is { } r)
            wanted.AddRange(r.Images.Where(i => Allowed(i) && Shown(i.Kind, input.Kind) && !(Paper(library) && i.Kind == ImageKind.AudiobookCover)).Take(1));
        wanted.Add(input.Image);
        foreach (var i in wanted)
            if (await DownloadAsync(i.Url, identity, sizes, ct) is { } t) return (t, i with { Page = i.Page ?? input.Image.Page });
        return null;
    }

    // ------------------------------------------------------------------ by the server itself

    /// <summary>
    /// The cover of a book or of a series, from the sources the administrator chose and in their order: by its numbers there, or by its name when there is
    /// no doubt that it is the same one.
    /// </summary>
    private async Task<bool> ChosenCoverAsync(AppDb db, Series s, Item? i, CancellationToken ct)
    {
        var lib = s.Library!; var order = PictureOrder(lib.Kind);
        if (order.Count == 0) return false;
        var books = i == null && PerItem(lib.Kind) ? await db.Items.AsNoTracking().Where(x => x.SeriesId == s.Id).OrderBy(x => x.SortKey).Take(60).ToListAsync(ct) : [];
        var subject = i != null ? SubjectOf(lib, s, i) : PerItem(lib.Kind) ? new Subject(lib, s, null, books, SagaQuery(s, lib).Title, SagaQuery(s, lib).Author, ParseIds(s.ProviderIds)) : new Subject(lib, s, null, [], NameWithoutNotes(s.Name), null, ParseIds(s.ProviderIds));
        foreach (var key in order)
        {
            if (providers.FirstOrDefault(x => x.Key == key && x.IsConfigured && Allowed(x)) is not { } p || !PicturesOf(p, lib.Kind).Contains(ImageKind.Cover)) continue;
            foreach (var image in (await SureAsync(subject, p, ct)).Where(x => Allowed(x) && IsCover(x) && !(Paper(lib.Kind) && x.Kind == ImageKind.AudiobookCover)).Take(3))
            {
                if (await DownloadAsync(image.Url, $"{key}:{(i != null ? $"item{i.Id}" : $"series{s.Id}")}:cover", null, ct) is not { } t) continue;
                await CreditAsync(db, t.Key, key, image, ct);
                if (i != null) (i.CoverKey, i.CoverBlurhash, i.CoverAspect, i.CoverLocked) = (t.Key, t.Blurhash, t.Aspect, true);
                else (s.CoverKey, s.CoverBlurhash, s.CoverAspect, s.CoverLocked) = (t.Key, t.Blurhash, t.Aspect, true);
                return true;
            }
        }
        return false;
    }

    /// <summary>"The First Flame (Unabridged), Ada Quill" is that book by that author; "The First Flame, Part 2" is not.</summary>
    private static bool Exactly(string? label, string title, string? author)
    {
        var (found, wanted) = (NameParser.Normalize(NameWithoutNotes(label ?? "")), NameParser.Normalize(title));
        if (found == wanted) return true;
        return author != null && found.StartsWith(wanted + " ") && found[(wanted.Length + 1)..] is var rest && SameAuthor(rest, author) == true && rest.Split(' ').Length <= NameParser.Normalize(author).Split(' ').Length + 1;
    }

    /// <summary>The same for the wide picture of a page, at the sources that know the book itself. The films and the series made from it are looked for by <see cref="BannerService"/>.</summary>
    public async Task<bool> ChosenBannerAsync(AppDb db, Series s, Item? only, CancellationToken ct)
    {
        var lib = s.Library!;
        var subject = only != null ? SubjectOf(lib, s, only) : new Subject(lib, s, null, [], NameWithoutNotes(s.Name), FirstAuthor(s.Authors), ParseIds(s.ProviderIds));
        foreach (var key in PictureOrder(lib.Kind))
            if (providers.FirstOrDefault(x => x.Key == key && x.IsConfigured && Allowed(x)) is { } p and not IPictureSource && PicturesOf(p, lib.Kind).Contains(ImageKind.Backdrop))
                foreach (var wide in (await SureAsync(subject, p, ct)).Where(x => x.Kind is ImageKind.Backdrop).Take(3))
                    if (await TakeBannerAsync(db, s, wide, key, ct)) return true;
        return false;
    }

    /// <summary>The covers of a source for exactly this one.</summary>
    private async Task<List<RemoteImage>> SureAsync(Subject s, IMetadataProvider p, CancellationToken ct)
    {
        try
        {
            if (p is CommunityArtProvider gifts) return await gifts.FindAsync(s.Ids, Isbn.Clean(s.Item?.Isbn), s.Title, s.Author, ct);
            if (p is PenguinProvider penguin) return s.Saga ? [] : [.. await penguin.FindPicturesAsync(new(s.Kind, ImageKind.Cover, s.Title, s.Author) { Isbns = new[] { Isbn.Clean(s.Item?.Isbn) }.OfType<string>().ToList() }, ct)];
            if (p is DeezerProvider deezer) return [.. (await deezer.FindPicturesAsync(new(s.Kind, ImageKind.Cover, s.Title, s.Author), ct)).Where(i => Exactly(i.Label, s.Title, s.Author))];
            // Words alone are not enough for the others that are asked for pictures only.
            if (p is IPictureSource) return [];
            if (s.Saga) return s.Ids.GetValueOrDefault(p.Key) is { } saga && await GetSagaAsync(p.Key, saga, ct) is { } whole ? [.. whole.Entry.Images] : [];
            if (s.Ids.GetValueOrDefault(p.Key) is { } known) return await SafeGet(p, known, ct) is { } r ? [.. r.Images] : [];
            var q = s.Item != null ? ItemQuery(s.Item, s.Series, s.Lib) : SeriesQuery(s.Series, s.Lib);
            foreach (var ask in q.Isbn != null ? new[] { q, q with { Isbn = null, Title = s.Title } } : [q with { Title = s.Title }])
                if ((await SafeSearch(p, ask, ct)).Where(c => ask.Isbn != null || !PerItem(s.Kind) || SameAuthor(ask.Author, c.Author) == true).OrderByDescending(c => Weigh(ask, c)).FirstOrDefault() is { } best && Weigh(ask, best) >= MinScore && await SafeGet(p, best.ExternalId, ct) is { } found)
                    return [.. found.Images];
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "Cover at {Provider}", p.Key); }
        return [];
    }
}
