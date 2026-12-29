using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>A volume of a saga, and the book of this server that it is.</summary>
public record SagaVolume(double? Number, string Title, int? Year, int? ItemId);

/// <summary>
/// The page of a series of books is not that of its first volume: a saga or a trilogy has a title, a text, an author and an order of its own. This is
/// for libraries of books and audiobooks, where each book is identified by itself; comics and manga are series from the start.
/// </summary>
public partial class MetadataService
{
    /// <summary>How well a series answers to a name: "The Farseer Trilogy" is "Farseer", whatever its language.</summary>
    internal static double SagaScore(MetadataQuery q, IEnumerable<string> titles)
    {
        var key = SagaKey(q.Title);
        return Math.Round(titles.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => key.Length > 1 && SagaKey(t) == key ? .98 + (NameParser.Normalize(t) == NameParser.Normalize(q.Title) ? .02 : 0) : ProviderBase.TitleScore(q.Title, t) * .95).DefaultIfEmpty(0).Max(), 3);
    }

    /// <summary>The sources that have pages for series, in any library of books. Audible only where somebody chose to use it.</summary>
    private List<(IMetadataProvider Provider, IBookSeriesProvider Series)> SagaSources(Library lib, string? only = null)
    {
        var chosen = new[] { lib.MetadataProviders ?? "", settings.Get(OrderKey(LibraryKind.Book)), settings.Get(OrderKey(LibraryKind.Audiobook)) }.SelectMany(o => o.Split(',', StringSplitOptions.TrimEntries)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return providers.Where(p => p is IBookSeriesProvider && p.IsConfigured && Allowed(p) && (only == null ? chosen.Contains(p.Key) || p.Key is "inventaire" or "wikidata" : p.Key == only)).Select(p => (p, (IBookSeriesProvider)p)).ToList();
    }

    /// <summary>"Realm of the Elderlings (Robin Hobb)": the name, and who wrote it.</summary>
    private static MetadataQuery SagaQuery(Series s, Library lib, string? name = null, string? author = null)
    {
        name = (name ?? s.Name).Trim();
        var who = author ?? FirstAuthor(s.Authors);
        // In brackets, the author: the name of a folder says more than the name of a series.
        if (Regex.Match(name, @"^(.{2,}?)\s*[\(\[]([^\)\]]+)[\)\]]\s*$") is { Success: true } m)
        {
            name = m.Groups[1].Value;
            if (who == null && Regex.IsMatch(m.Groups[2].Value, @"^\p{Lu}[\p{L}.'’\-]+(?:\s+\p{Lu}?[\p{L}.'’\-]+){1,3}$")) who = m.Groups[2].Value;
        }
        // "Robin Hobb - Farseer"
        var parts = Regex.Split(name, @"\s+[-–—]\s+");
        if (parts.Length == 2 && who != null) name = SamePerson(parts[0], who) == true ? parts[1] : SamePerson(parts[1], who) == true ? parts[0] : name;
        return new(KindOf(lib.Kind), name.Trim(), who, null, null, lib.MetadataLanguage, null, null);
    }

    private async Task<List<MetadataCandidate>> SearchSagasAsync(Library lib, MetadataQuery q, string? provider, CancellationToken ct)
    {
        var all = await Task.WhenAll(SagaSources(lib, provider).Select(async p =>
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(20));
            try { return await p.Series.SearchSeriesAsync(q, limit.Token); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogDebug(ex, "Series of books at {Provider}", p.Provider.Key); MetadataContext.Miss(); return []; }
        }));
        return all.SelectMany(x => x).DistinctBy(c => (c.Provider, c.ExternalId)).OrderByDescending(c => c.Score).ThenByDescending(c => (c.Description == null ? 0 : 2) + (c.CoverUrl == null ? 0 : 1)).Take(40).ToList();
    }

    /// <summary>"Identify" on the page of a series of books, for the series itself.</summary>
    public async Task<List<FoundDto>> FindSagaAsync(int id, IdentifyInput input, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s?.Library == null) return [];
        Speak(input.Language);
        UseLanguageOf(s.Library);
        // The square picture of a recording is not the cover of a series of books.
        var paper = s.Library.Kind != LibraryKind.Audiobook;
        var heard = paper ? providers.Where(p => !p.Supports.Contains(MediaKind.Book)).Select(p => p.Key).ToHashSet() : [];
        return Together((await SearchSagasAsync(s.Library, SagaQuery(s, s.Library, input.Name, input.Author), input.Provider, ct)).Select(c => heard.Contains(c.Provider) ? c with { CoverUrl = null } : c).ToList(), sagas: true);
    }

    private async Task<BookSeriesResult?> GetSagaAsync(string provider, string id, CancellationToken ct)
    {
        if (providers.FirstOrDefault(p => p.Key == provider && p.IsConfigured && Allowed(p)) is not IBookSeriesProvider p) return null;
        try { return await p.GetSeriesAsync(id, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { log.LogDebug(ex, "Series {Id} at {Provider}", id.OneLine(), provider.OneLine()); MetadataContext.Miss(); return null; }
    }

    /// <summary>The books of a saga stand together on its page, wherever their files are; a page that is new is looked for at the sources, when its library asks them.</summary>
    public async Task<SagasArranged> ShelveAsync(int library, string? called, CancellationToken ct)
    {
        var done = await scanner.ArrangeSagasAsync(library, ct, called);
        if (done.Touched.Count == 0) return done;
        await using var db = await dbf.CreateDbContextAsync(ct);
        foreach (var id in done.Pages)
        {
            await RatingService.AverageAsync(db, id, ct);
            // Until a source has a word on the whole, the first volume begins the story.
            if (await db.Items.Where(i => i.SeriesId == id && i.Summary != null && i.Summary != "").OrderBy(i => i.SortKey).Select(i => i.Summary).FirstOrDefaultAsync(ct) is { } text)
                await db.Series.Where(s => s.Id == id && (s.Summary == null || s.Summary == "") && !s.LockedFields.Contains("summary")).ExecuteUpdateAsync(u => u.SetProperty(s => s.Summary, text), ct);
        }
        if (await db.Libraries.AnyAsync(l => l.Id == library && l.FetchMetadata, ct))
            foreach (var id in done.Pages) Later(id, t => { ByHand.Now = null; return RefreshSagaAsync(id, t); });
        return done;
    }

    /// <summary>What was chosen, completed by the same series at the other sources.</summary>
    public async Task<bool> ApplySagaAsync(int id, string provider, string externalId, IEnumerable<FoundAt>? also, CancellationToken ct, string? language = null, IReadOnlyCollection<string>? fields = null, bool hand = false)
    {
        Speak(language);
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s?.Library == null) return false;
        UseLanguageOf(s.Library);
        if (await GetSagaAsync(provider, externalId, ct) is not { } first) return false;
        var more = new List<BookSeriesResult>();
        foreach (var a in (also ?? []).Where(a => a.Provider != provider).Take(3)) if (await GetSagaAsync(a.Provider, a.ExternalId, ct) is { } r) more.Add(r);
        var was = (Series)db.Entry(s).CurrentValues.ToObject();
        Unlock(s, fields, hand);
        Forget(s, fields);
        await WriteSagaAsync(db, s, first, more, replace: true, images: fields?.Contains("cover") != false || fields.Contains("backdrop"), ct);
        if (fields != null) foreach (var f in Fields.OfSeries.Where(f => f != "ids" && !fields.Contains(f))) { Fields.Copy(was, s, f); s.Sources = Origin(s.Sources, was.Sources, f); }
        s.LockedFields = Kept(s.LockedFields, s.Library, "name", s.Summary);
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>What came with another identification goes: a saga was often taken for its first book. What is locked stays.</summary>
    private static void Forget(Series s, IReadOnlyCollection<string>? fields = null)
    {
        var from = ParseIds(s.Sources); var locked = Locks(s.LockedFields);
        bool Old(string field) => from.ContainsKey(field) && !locked.Contains(field) && fields?.Contains(field) != false;
        (s.Authors, s.Artists, s.Narrators) = WithoutOldNames(s.Authors, s.Artists, s.Narrators, s.Sources, s.LockedFields);
        if (Old("summary")) s.Summary = null;
        if (Old("genres")) s.Genres = null;
        if (Old("tags")) s.Tags = null;
        if (Old("publisher")) s.Publisher = null;
        if (Old("year")) s.Year = null;
        if (Old("status")) s.Status = null;
        if (Old("ageRating")) s.AgeRating = null;
        if (Old("originalName")) s.OriginalName = null;
        if (!locked.Contains("rating")) (s.Rating, s.RatingCheckedAt) = (null, null);
        (s.ProviderIds, s.Sources) = ("{}", "{}");
    }

    private async Task WriteSagaAsync(AppDb db, Series s, BookSeriesResult first, List<BookSeriesResult> more, bool replace, bool images, CancellationToken ct)
    {
        var books = await db.Items.Where(i => i.SeriesId == s.Id).OrderBy(i => i.SortKey).ToListAsync(ct);
        // The text of one of its books stood there for want of a better one.
        if (!Locks(s.LockedFields).Contains("summary") && s.Summary != null && books.Any(b => b.Summary == s.Summary)) s.Summary = null;
        // So did its year; the saga knows when it began.
        if (!Locks(s.LockedFields).Contains("year") && first.Entry.Year != null && books.Any(b => b.Year == s.Year)) s.Year = null;
        var called = s.Name;
        // The square picture of a recording is never the cover of a book; that of the paper is one for a recording that has none.
        var square = s.Library!.Kind == LibraryKind.Audiobook;
        MetadataResult Ready(BookSeriesResult r) => r.Entry with { InSeries = [], Narrators = [], Images = r.Entry.Images.Where(i => !IsCover(i) || i.Kind == ImageKind.AudiobookCover == square || (square && s.CoverKey == null)).ToList() };
        var entry = Ready(first);
        var cover = WantsCover(s, !replace, images);
        await ApplyToSeries(db, s, entry, fill: !replace, replaceImages: images && entry.Images.Any(IsCover), ct);
        foreach (var r in more) await ApplyToSeries(db, s, Ready(r), fill: true, replaceImages: false, ct);
        if (cover) await ChosenCoverAsync(db, s, null, ct);

        // The place of each volume.
        var places = Volumes(new[] { first }.Concat(more), books).Where(v => v.Book != null && v.Volume.Number != null).ToList();
        var name = first.Entry.Title ?? s.Name;
        foreach (var (v, book) in places)
            // "The Farseer Trilogy", 1, says more than "Realm of the Elderlings", 1: a trilogy inside this series stays.
            if (!Locks(book!.LockedFields).Contains("saga") && (book.Saga == null || (replace && (SameSaga(book.Saga, name) || SameSaga(book.Saga, called))))) (book.Saga, book.SagaNumber) = (name, v.Number);
        // Files that say nothing of their order are put in that of the series, when it is known for all of them.
        if (places.Count == books.Count && books.All(b => b.Number == null && !Locks(b.LockedFields).Contains("number")) && places.Select(p => p.Volume.Number).Distinct().Count() == books.Count)
        {
            foreach (var (v, book) in places) (book!.Number, book.NumberKind) = (v.Number, NumberKind.Volume);
        }
        Shelving.Number(books, s.Library.Kind);
        // No source has a word on the whole: the first volume begins the story.
        if (!Locks(s.LockedFields).Contains("summary"))
            s.Summary ??= books.Where(b => !b.IsSpecial).OrderBy(b => b.SortKey).Select(b => b.Summary).Concat(new[] { first }.Concat(more).SelectMany(r => r.Volumes).Select(v => v.Summary)).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
    }

    /// <summary>
    /// The volumes of the best informed source, and which of these books each one is: the same number at a source, the same title in any language, or
    /// a file whose name has the title in it.
    /// </summary>
    private static List<(SeriesVolume Volume, Item? Book)> Volumes(IEnumerable<BookSeriesResult> results, List<Item> books) =>
        results.Where(r => r.Volumes.Count > 0).Select(r => Match(r, books)).OrderByDescending(l => l.Count(v => v.Book != null)).ThenByDescending(l => l.Count(v => v.Volume.Number != null)).FirstOrDefault() ?? [];

    private static List<(SeriesVolume Volume, Item? Book)> Match(BookSeriesResult r, List<Item> books)
    {
        var saga = SagaKey(r.Entry.Title);
        // "Mistborn: The Final Empire" is "The Final Empire" in Mistborn.
        string Own(string title) => title.Split([": ", " : ", " - ", " – "], 2, StringSplitOptions.TrimEntries) is [var a, { Length: > 2 } b] && SagaKey(a) == saga ? b : title;
        string Key(string title) => NameParser.Normalize(Bare(Own(title)));
        // A box has the name of the series, and comes after its books: "Foundation" was the first one.
        var born = r.Volumes.Select(v => v.Year).Where(y => y != null).Min();
        var all = r.Volumes.Where(v => SagaKey(v.Title) != saga || v.Number != null || (born != null && v.Year == born)).Select(v => (V: v with { Title = Own(v.Title) }, Names: v.OtherTitles.Prepend(v.Title).SelectMany(t => t.Split(" / ")).Select(Key).Where(t => t.Length > 2).ToHashSet())).ToList();
        var mine = books.Select(b => (B: b, Ids: ParseIds(b.ProviderIds), Names: new[] { b.Title, Path.GetFileNameWithoutExtension(b.FileName) }.OfType<string>().Select(Key).Where(t => t.Length > 2).ToHashSet())).ToList();
        var found = new Dictionary<SeriesVolume, Item>(ReferenceEqualityComparer.Instance);
        void Pass(Func<(SeriesVolume V, HashSet<string> Names), (Item B, Dictionary<string, string> Ids, HashSet<string> Names), bool> same)
        {
            foreach (var v in all.Where(v => !found.ContainsKey(v.V)))
                if (mine.Where(m => !found.ContainsValue(m.B) && same(v, m)).Take(2).ToList() is [var only]) found[v.V] = only.B;
        }
        Pass((v, m) => v.V.ExternalId is { } id && (m.Ids.GetValueOrDefault(r.Entry.Provider) == id || (id.StartsWith("wd:") && m.Ids.GetValueOrDefault("wikidata") == id[3..])));
        Pass((v, m) => v.Names.Overlaps(m.Names));
        // "02 - Royal Assassin (Farseer 2)": two words at least, or "Foundation" would be in all of them.
        static bool Within(string a, string b) => a.Contains(' ') && $" {b} ".Contains($" {a} ");
        Pass((v, m) => v.Names.Any(t => m.Names.Any(x => Within(t, x) || Within(x, t))));

        // Books cut in two by a publisher, boxes and appendices share the numbers of the volumes: those the world knows stay.
        if (all.Where(v => v.V.Number != null).GroupBy(v => v.V.Number).Any(g => g.Count() > 1))
        {
            var most = all.Max(v => v.V.OtherTitles.Count);
            all = all.Where(v => found.ContainsKey(v.V) || v.V.OtherTitles.Count * 3 >= most).ToList();
            all = all.GroupBy(v => v.V.Number ?? -all.IndexOf(v) - 1).SelectMany(g => g.Any(v => found.ContainsKey(v.V)) ? g.Where(v => found.ContainsKey(v.V)) : g.OrderByDescending(v => v.V.OtherTitles.Count).Take(1)).ToList();
        }
        // Numbers on a few only say less than the years do.
        var numbered = all.Count(v => v.V.Number != null);
        if (numbered * 2 < all.Count) all = [.. all.OrderBy(v => v.V.Year ?? 9999).ThenBy(v => v.V.Number ?? 999)];
        else all = [.. all.Where(v => v.V.Number != null || found.ContainsKey(v.V)).OrderBy(v => v.V.Number ?? 999).ThenBy(v => v.V.Year ?? 9999)];
        // The same story twice, once as number 0.5: the round number stays.
        return all.GroupBy(v => Key(v.V.Title)).Select(g => g.OrderBy(v => found.ContainsKey(v.V) ? 0 : 1).ThenBy(v => v.V.Number % 1 == 0 ? 0 : 1).First()).OrderBy(all.IndexOf)
            .Select(v => (v.V, found.GetValueOrDefault(v.V))).ToList();
    }

    /// <summary>Every volume of the saga of a series, with the books that are here. Null: it has not been identified.</summary>
    public async Task<List<SagaVolume>?> SagaVolumesAsync(int id, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s?.Library == null || !PerItem(s.Library.Kind)) return null;
        UseLanguageOf(s.Library);
        var results = new List<BookSeriesResult>();
        foreach (var (key, value) in ParseIds(s.ProviderIds)) if (await GetSagaAsync(key, value, ct) is { Volumes.Count: > 0 } r) results.Add(r);
        if (results.Count == 0) return null;
        var books = await db.Items.AsNoTracking().Where(i => i.SeriesId == id).ToListAsync(ct);
        return Volumes(results, books).Select(v => new SagaVolume(v.Volume.Number, v.Volume.Title, v.Volume.Year, v.Book?.Id)).ToList();
    }

    /// <summary>The covers its volumes have at the sources that know it.</summary>
    private async Task<List<RemoteImageDto>> SagaImagesAsync(Dictionary<string, string> ids, CancellationToken ct)
    {
        var list = new List<RemoteImageDto>();
        foreach (var (key, value) in ids)
            if (await GetSagaAsync(key, value, ct) is { } r) list.AddRange(r.Entry.Images.Where(Allowed).Select(x => Dto(providers.First(p => p.Key == key), x)));
        return list;
    }

    /// <summary>
    /// For a series of several books that nobody has identified: its own page, when a source has one with that name, by that author, or with those very
    /// books. A folder named after its author is not a saga: nothing is found, and nothing changes.
    /// </summary>
    private async Task<bool> MatchSagaAsync(AppDb db, Series s, Library lib, bool replace, bool images, CancellationToken ct)
    {
        var books = await db.Items.Where(i => i.SeriesId == s.Id).ToListAsync(ct);
        s.MetadataCheckedAt = DateTime.UtcNow;
        // Its number at a source, when it is that of a series: before 2.3 it could be that of a book.
        BookSeriesResult? first = null; var more = new List<BookSeriesResult>();
        var missed = MetadataContext.Missed.Value = new(false);
        foreach (var (key, value) in ParseIds(s.ProviderIds)) if (await GetSagaAsync(key, value, ct) is { } r) { if (first == null) first = r; else more.Add(r); }
        // The source that knows it did not answer, or an administrator has the last word: it does not become another series.
        if (first == null && missed.Value)
        {
            // Not today: the next pass asks again.
            if (s.MetadataFetchedAt == null || !ByHand.Stays(s)) s.MetadataCheckedAt = null;
            return false;
        }
        if (first == null && ByHand.Stays(s) && s.MetadataFetchedAt != null) return false;
        var searched = first == null;
        if (first == null)
        {
            var q = SagaQuery(s, lib);
            // "Jules Verne": the shelf of an author.
            if (q.Author != null && SamePerson(q.Title, q.Author) == true && NameParser.Normalize(q.Title).Split(' ').Length <= NameParser.Normalize(q.Author).Split(' ').Length) return false;
            foreach (var c in (await SearchSagasAsync(lib, q, null, ct)).Where(c => c.Score >= .9 && (q.Author == null || c.Author == null || SamePerson(c.Author, q.Author) != false)).GroupBy(c => c.Provider).Select(g => g.First()).Take(3))
            {
                if (await GetSagaAsync(c.Provider, c.ExternalId, ct) is not { } r) continue;
                // The name is not enough: "Foundation" or "Millennium" are the name of more than one.
                var same = Volumes([r], books).Count(v => v.Book != null);
                if (same == 0 || (same == 1 && SamePerson(string.Join(", ", r.Entry.Authors), q.Author) != true && books.Count > 1)) continue;
                if (first == null) first = r; else more.Add(r);
            }
        }
        if (first == null)
        {
            if (missed.Value) s.MetadataCheckedAt = null;
            return false;
        }
        if (searched && s.ProviderIds != "{}") Forget(s);
        await WriteSagaAsync(db, s, first, more, replace, images, ct);
        return true;
    }
}
