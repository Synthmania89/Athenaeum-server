using System.Text.Json;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>
/// The catalogue behind the shelves: people, works and editions. The names written on the books make the people; a title and an author, or an
/// id the sources share, make the works, so that a text, its recordings and its translations know each other. Then, slowly, it asks the
/// sources who these people are. It works in the background, and starts again with whatever has changed.
/// </summary>
public class CatalogService(IDbContextFactory<AppDb> dbf, SettingsService settings, MetadataService meta, IEnumerable<IMetadataProvider> providers, IPluginSettings pluginSettings,
    ILogger<CatalogService> log) : BackgroundService
{
    /// <summary>Ids of a whole work. The others belong to one edition: two of them can be the same book.</summary>
    private static readonly string[] WorkIds = ["wikidata", "openlibrary", "inventaire", "hardcover"];
    private readonly SemaphoreSlim _bell = new(0, 1);
    public string? Current { get; private set; }
    public void Nudge() { try { _bell.Release(); } catch (SemaphoreFullException) { } }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("ATHENAEUM_CATALOG_DELAY") is { } d && int.TryParse(d, out var s) ? s : 15), ct);
        while (!ct.IsCancellationRequested)
        {
            var worked = false;
            try
            {
                worked = await IndexAsync(ct);
                // Names first: a person is looked for by the books they wrote.
                if (!worked) worked = await MeetAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Catalogue pass failed"); await Task.Delay(TimeSpan.FromMinutes(1), ct); }
            Current = null;
            if (!worked) await _bell.WaitAsync(TimeSpan.FromSeconds(45), ct);
        }
    }

    // ------------------------------------------------------------------ people and works, from the shelves

    /// <summary>What has changed since last time, a hundred at once. True when there was something.</summary>
    public async Task<bool> IndexAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        // Comics, manga: their authors are written on the series.
        var series = await db.Series.Include(s => s.Library).Where(s => !s.Indexed).OrderBy(s => s.Id).Take(100).ToListAsync(ct);
        foreach (var s in series)
        {
            s.Indexed = true;
            if (MetadataService.PerItem(s.Library!.Kind)) { await db.Items.Where(i => i.SeriesId == s.Id && (i.Authors == null || i.Narrators == null)).ExecuteUpdateAsync(u => u.SetProperty(i => i.Indexed, false), ct); continue; }
            await db.Credits.Where(c => c.SeriesId == s.Id).ExecuteDeleteAsync(ct);
            if (s.Library.Kind != LibraryKind.Podcast) await CreditAsync(db, s.Id, null, s.Authors, s.Narrators, false, ct);
        }
        await db.SaveChangesAsync(ct);

        var items = await db.Items.Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => !i.Indexed).OrderBy(i => i.Id).Take(100).ToListAsync(ct);
        foreach (var i in items)
        {
            i.Indexed = true;
            if (!MetadataService.PerItem(i.Series!.Library!.Kind)) continue;
            await db.Credits.Where(c => c.ItemId == i.Id).ExecuteDeleteAsync(ct);
            await CreditAsync(db, i.SeriesId, i.Id, i.Authors ?? i.Series.Authors, i.Narrators ?? i.Series.Narrators, true, ct);
            i.WorkId = await WorkOfAsync(db, i, ct);
            await db.SaveChangesAsync(ct);
        }
        if (series.Count + items.Count > 0) { await Background.Courtesy.GiveWayAsync(ct); return true; }

        // Nobody and nothing left behind by a book that is gone.
        await db.People.Where(p => p.LockedFields == "" && !db.Credits.Any(c => c.PersonId == p.Id)).ExecuteDeleteAsync(ct);
        await db.Works.Where(w => !db.Items.Any(i => i.WorkId == w.Id)).ExecuteDeleteAsync(ct);
        return false;
    }

    private static async Task CreditAsync(AppDb db, int seriesId, int? itemId, string? authors, string? narrators, bool reversed, CancellationToken ct)
    {
        foreach (var (names, role) in new[] { (authors, CreditRole.Author), (narrators, CreditRole.Narrator) })
        {
            var n = 0;
            foreach (var name in Names.Split(names, reversed))
            {
                var key = Names.KeyOf(name);
                var person = db.People.Local.FirstOrDefault(p => p.Key == key) ?? await db.People.FirstOrDefaultAsync(p => p.Key == key, ct);
                if (person == null)
                {
                    person = new Person { Key = key, Name = name, SortName = Names.SortOf(name) };
                    db.People.Add(person);
                    await db.SaveChangesAsync(ct);
                }
                db.Credits.Add(new Credit { PersonId = person.Id, SeriesId = seriesId, ItemId = itemId, Role = role, Order = n++ });
            }
        }
    }

    /// <summary>The work this book is a form of: one that has an id in common, or the same title by the same author.</summary>
    private static async Task<int?> WorkOfAsync(AppDb db, Item i, CancellationToken ct)
    {
        var title = MetadataService.Bare(i.Title is { Length: > 0 } t ? t : i.Series!.ItemCount <= 1 ? i.Series.Name : $"{i.Series.Name} {i.Number}");
        var name = NameParser.Normalize(title);
        if (name.Length == 0) return null;
        var author = Names.Split(i.Authors ?? i.Series!.Authors, true).FirstOrDefault();
        // Without an author, "Selected poems" is only itself.
        var key = author != null ? $"{name}|{Names.SortOf(author).Split(' ')[0]}" : $"{name}|?{i.Id}";
        var ids = MetadataService.ParseIds(i.ProviderIds).Where(x => WorkIds.Contains(x.Key) && !x.Value.Contains("isbn:")).ToDictionary();

        var same = await db.Works.Where(w => w.Key == key).ToListAsync(ct);
        foreach (var (k, v) in ids)
        {
            var mark = $"\"{k}\":\"{v}\"";
            same.AddRange((await db.Works.Where(w => w.ProviderIds.Contains(mark)).ToListAsync(ct)).Where(w => same.All(x => x.Id != w.Id)));
        }
        var work = same.OrderBy(w => w.Id).FirstOrDefault();
        if (work == null)
        {
            work = new Work { Key = key, Title = title, Author = author };
            db.Works.Add(work);
        }
        // Two that turn out to be one.
        foreach (var other in same.Where(w => w.Id != work.Id))
        {
            await db.Items.Where(x => x.WorkId == other.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.WorkId, work.Id), ct);
            foreach (var (k, v) in MetadataService.ParseIds(other.ProviderIds)) ids.TryAdd(k, v);
            db.Works.Remove(other);
        }
        var known = MetadataService.ParseIds(work.ProviderIds);
        foreach (var (k, v) in ids) if (known.TryAdd(k, v)) work.EditionsAt = null;
        work.ProviderIds = JsonSerializer.Serialize(known);
        await db.SaveChangesAsync(ct);
        return work.Id;
    }

    // ------------------------------------------------------------------ who these people are

    /// <summary>One person nobody has asked about yet, the ones with the most books first; the ones who were not found, again after three months.</summary>
    private async Task<bool> MeetAsync(CancellationToken ct)
    {
        if (!settings.GetBool("people.search")) return false;
        await using var db = await dbf.CreateDbContextAsync(ct);
        var old = DateTime.UtcNow.AddDays(-90);
        var p = await db.People.Where(x => x.CheckedAt == null || (x.CheckedAt < old && (x.PortraitKey == null || x.Summary == null)))
            .OrderBy(x => x.CheckedAt).ThenByDescending(x => db.Credits.Count(c => c.PersonId == x.Id)).FirstOrDefaultAsync(ct);
        if (p == null) return false;
        Current = p.Name;
        await LookAsync(db, p, ct);
        await Background.Courtesy.GiveWayAsync(ct);
        return true;
    }

    private IEnumerable<(IMetadataProvider Provider, IPersonProvider People)> Knowing => providers.Where(p => p.IsConfigured && meta.Allowed(p)).OfType<IPersonProvider>()
        // Open Library ties a person to a title, and often knows their number at Wikidata: it goes first.
        .Select(p => (Provider: (IMetadataProvider)p, People: p)).OrderBy(x => x.Provider.Key switch { "openlibrary" => 0, "wikidata" => 1, _ => 2 });

    public async Task<bool> RefreshAsync(int id, bool forget, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.People.FindAsync([id], ct) is not { } p) return false;
        if (forget) p.ProviderIds = "{}";
        MetadataContext.Fresh.Value = true;
        await LookAsync(db, p, ct, again: true);
        return p.Summary != null || p.PortraitKey != null;
    }

    private async Task LookAsync(AppDb db, Person p, CancellationToken ct, bool again = false)
    {
        var credits = await db.Credits.AsNoTracking().Where(c => c.PersonId == p.Id).OrderBy(c => c.Order).Take(200).ToListAsync(ct);
        var role = credits.Count(c => c.Role == CreditRole.Narrator) > credits.Count(c => c.Role == CreditRole.Author) ? "narrator" : "author";
        var itemIds = credits.Where(c => c.ItemId != null).Select(c => c.ItemId!.Value).Take(12).ToList();
        var seriesIds = credits.Where(c => c.ItemId == null).Select(c => c.SeriesId).Take(12).ToList();
        var titles = (await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).Select(i => i.Title ?? i.Series!.Name).ToListAsync(ct))
            .Concat(await db.Series.AsNoTracking().Where(s => seriesIds.Contains(s.Id)).Select(s => s.Name).ToListAsync(ct)).Select(MetadataService.Bare).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();
        MetadataContext.Language.Value = null;
        var language = pluginSettings.Get(BuiltInMetadataPlugin.PluginId, "language") ?? "fr";
        var ids = MetadataService.ParseIds(p.ProviderIds);
        var found = new List<PersonInfo>();
        var waiting = false;
        foreach (var (provider, people) in Knowing)
        {
            try
            {
                if (await people.FindPersonAsync(new PersonQuery(p.Name, role, titles, language, ids), ct) is not { } info) { waiting |= provider is ProviderBase { Paused: true }; continue; }
                found.Add(info);
                ids[info.Provider] = info.ExternalId;
                foreach (var (k, v) in info.OtherIds) ids.TryAdd(k, v);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "{Provider} on {Person}", provider.Key, p.Name); }
        }
        var locked = p.LockedFields.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (found.Count > 0)
        {
            p.ProviderIds = JsonSerializer.Serialize(ids);
            p.Born = found.Select(f => f.Born).FirstOrDefault(y => y != null) ?? p.Born;
            p.Died = found.Select(f => f.Died).FirstOrDefault(y => y != null) ?? p.Died;
            // In the language of the server first; and an article before a note.
            if (!locked.Contains("summary") && (p.Summary == null || again) && found.Where(f => f.Summary is { Length: > 1 }).OrderBy(f => TextLanguage.IsNot(f.Summary, language) ? 1 : 0).ThenBy(f => f.Summary!.Length < 120 ? 1 : 0).ThenBy(f => f.Provider == "wikidata" ? 0 : 1).FirstOrDefault() is { } text)
                (p.Summary, p.SummaryCredit, p.SummaryUrl) = (text.Summary, text.SummaryCredit, text.SummaryUrl);
            if (!locked.Contains("portrait") && (p.PortraitKey == null || again))
                // The ones with a free licence and the name of their photographer first.
                foreach (var f in found.Where(f => f.Portrait != null && meta.Allowed(f.Portrait)).OrderBy(f => ProviderTerms.IsFree(f.Portrait!.License) ? 0 : 1))
                    if (await meta.DownloadAsync(f.Portrait!.Url, $"person:{f.Provider}:{f.ExternalId}", null, ct) is { } t)
                    {
                        (p.PortraitKey, p.PortraitBlurhash) = (t.Key, t.Blurhash);
                        await MetadataService.CreditAsync(db, t.Key, f.Provider, f.Portrait, ct);
                        break;
                    }
        }
        // A source that was refusing to answer: this one comes back tomorrow, and the others wait a little.
        p.CheckedAt = waiting && found.Count == 0 ? DateTime.UtcNow.AddDays(-89) : DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (waiting) await Task.Delay(TimeSpan.FromSeconds(30), ct);
    }

    // ------------------------------------------------------------------ editions

    /// <summary>The editions and recordings the sources know of this book. Asked when somebody opens the list, then kept for two months.</summary>
    public async Task<List<Edition>> EditionsAsync(int itemId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var item = await db.Items.AsNoTracking().Include(i => i.Series).FirstOrDefaultAsync(i => i.Id == itemId, ct);
        if (item?.WorkId is not { } id || await db.Works.FindAsync([id], ct) is not { } work) return [];
        if (work.EditionsAt < DateTime.UtcNow.AddDays(-60) || work.EditionsAt == null)
        {
            // The ids of the work, and those of the forms of it that are here.
            var ids = MetadataService.ParseIds(work.ProviderIds);
            foreach (var json in await db.Items.AsNoTracking().Where(i => i.WorkId == id).Select(i => i.ProviderIds).ToListAsync(ct))
                foreach (var (k, v) in MetadataService.ParseIds(json)) ids.TryAdd(k, v);
            var all = new List<Edition>();
            foreach (var p in providers.Where(p => p is IEditionProvider && p.IsConfigured && meta.Allowed(p) && ids.ContainsKey(p.Key)))
                try
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    limit.CancelAfter(TimeSpan.FromSeconds(20));
                    all.AddRange((await ((IEditionProvider)p).GetEditionsAsync(ids[p.Key], limit.Token)).Select(e => new Edition
                    {
                        WorkId = id, Provider = p.Key, Format = e.Format, ExternalId = e.ExternalId, Title = e.Title, Isbn = e.Isbn, Asin = e.Asin, Publisher = e.Publisher, Language = LanguageName(e.Language), Year = e.Year, Pages = e.Pages,
                        Duration = e.Duration, Abridged = e.Abridged, Narrators = e.Narrators.Count > 0 ? string.Join(", ", e.Narrators) : null, Url = e.Url,
                    }));
                }
                catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogDebug(ex, "Editions from {Provider}", p.Key); }
            if (all.Count > 0)
            {
                await db.Editions.Where(e => e.WorkId == id).ExecuteDeleteAsync(ct);
                db.Editions.AddRange(Distinct(all));
            }
            // Nothing at all is more often a line that was cut than a book without editions: asked again in an hour, and the old ones stay.
            work.EditionsAt = all.Count > 0 ? DateTime.UtcNow : DateTime.UtcNow.AddDays(-60).AddHours(1);
            await db.SaveChangesAsync(ct);
        }
        return await db.Editions.AsNoTracking().Where(e => e.WorkId == id).OrderBy(e => e.Format == "audiobook" ? 0 : 1).ThenByDescending(e => e.Year).ToListAsync(ct);
    }

    /// <summary>The same edition at two sources: the same number, or a recording by the same people, of the same length. What one does not say, the other does.</summary>
    internal static List<Edition> Distinct(List<Edition> all)
    {
        var kept = new List<Edition>();
        foreach (var e in all.OrderByDescending(e => (e.Isbn != null ? 2 : 0) + (e.Asin != null ? 2 : 0) + (e.Publisher != null ? 1 : 0) + (e.Year != null ? 1 : 0)))
        {
            var twin = kept.FirstOrDefault(k => k.Format == e.Format && ((e.Isbn != null && k.Isbn == e.Isbn) || (e.Asin != null && k.Asin == e.Asin)
                || (e.Format == "audiobook" && e.Duration > 0 && k.Duration > 0 && Math.Abs(e.Duration.Value - k.Duration.Value) < Math.Max(120, k.Duration.Value * .01) && MetadataService.SameAuthor(e.Narrators, k.Narrators) == true)
                || (e.Format != "audiobook" && e.Isbn == null && k.Isbn == null && e.Year != null && e.Year == k.Year && string.Equals(e.Publisher, k.Publisher, StringComparison.OrdinalIgnoreCase) && e.Language == k.Language)));
            if (twin == null) { kept.Add(e); continue; }
            twin.Isbn ??= e.Isbn; twin.Asin ??= e.Asin; twin.Publisher ??= e.Publisher; twin.Language ??= e.Language; twin.Year ??= e.Year; twin.Pages ??= e.Pages; twin.Duration ??= e.Duration; twin.Narrators ??= e.Narrators;
        }
        // Without a number, a publisher or a year, it says nothing.
        return kept.Where(e => e.Isbn != null || e.Asin != null || e.Publisher != null || e.Year != null).Take(120).ToList();
    }

    /// <summary>"eng", "English" and "en" are "en".</summary>
    internal static string? LanguageName(string? l) => l?.Trim().ToLowerInvariant() switch
    {
        null or "" or "und" or "mul" => null,
        "eng" or "english" => "en", "fre" or "fra" or "french" or "français" => "fr", "spa" or "spanish" => "es", "ita" or "italian" => "it", "por" or "portuguese" => "pt", "ger" or "deu" or "german" => "de", "rus" or "russian" => "ru",
        "jpn" or "japanese" => "ja", "ara" or "arabic" => "ar", "chi" or "zho" or "chinese" => "zh", "dut" or "nld" or "dutch" => "nl", "pol" or "polish" => "pl", "kor" or "korean" => "ko", "swe" or "swedish" => "sv",
        var x => x.Split('-')[0] is { Length: <= 12 } s ? s : null,
    };
}
