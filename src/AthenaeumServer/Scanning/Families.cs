using System.Text.RegularExpressions;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Scanning;

/// <summary>
/// The same series in several languages, or to read and to listen to, is one thing for whoever looks for it: its members share a <see cref="Series.FamilyId"/>,
/// one card stands for them, and their pages lead to one another. Each keeps its own page, files and progress underneath, so nothing is lost when it is undone.
/// </summary>
internal static partial class Families
{
    /// <summary>In <see cref="Series.LockedFields"/>: an administrator joined them, or said that they are not the same.</summary>
    internal const string Field = "family";
    private static readonly SemaphoreSlim One = new(1);

    // The sources that have one number for a work, whatever the language of the book. Those that number each edition say nothing here.
    private static readonly HashSet<string> SameNumber = new(StringComparer.OrdinalIgnoreCase) { "anilist", "mal", "myanimelist", "kitsu", "mangaupdates", "mangadex" };
    [GeneratedRegex(@"[\(\[\s](?<y>(?:19|20)\d\d)(?:\s*[-–]\s*(?:(?:19|20)\d\d)?)?[\)\]]?(?=\s|$|\(|\[)")] private static partial Regex Year();

    /// <summary>What it takes to know whether two series are the same one.</summary>
    internal sealed record Member(int Id, LibraryKind Kind, string Name, string? Original, string? Authors, string? Language, string ProviderIds, string Folder, int? Family, bool ByHand)
    {
        /// <summary>The works that its books are, when the sources know them.</summary>
        public HashSet<int> Works { get; init; } = [];
        internal int Way => Kind switch { LibraryKind.Audiobook => 1, LibraryKind.Book => 0, _ => 2 };
        internal string? Tongue => Languages.Two(Language);
        internal string? Dated => Year().Match(Folder) is { Success: true } m ? m.Groups["y"].Value : null;
    }

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]")] private static partial Regex Aside();
    private static string KeyOf(string? name) => string.IsNullOrWhiteSpace(name) ? "" : NameParser.Normalize(Aside().Replace(name, ""));

    /// <summary>
    /// Can they be on one page? What is drawn stays with what is drawn, and a text goes with a recording. Two that are read the same way must be in two languages
    /// that are known: "Batman" and "Batman" in English are two series, not one.
    /// </summary>
    internal static bool Fit(Member a, Member b) =>
        (a.Way == 2) == (b.Way == 2) && (a.Way != b.Way || a.Tongue != null && b.Tongue != null && a.Tongue != b.Tongue) && !(a.Dated is { } x && b.Dated is { } y && x != y);

    /// <summary>Who goes with whom. Every member is in the answer; null when it is alone.</summary>
    internal static Dictionary<int, int?> Sort(IReadOnlyList<Member> all)
    {
        var free = all.Where(m => !m.ByHand).ToList(); var sets = new Dictionary<int, List<Member>>(); var of = new Dictionary<int, int>();
        void Set(int key, List<Member> list) { sets[key] = list; foreach (var m in list) of[m.Id] = key; }
        // What somebody joined comes first, and is not discussed. What somebody set apart is not here at all.
        foreach (var g in all.Where(m => m is { ByHand: true, Family: not null }).GroupBy(m => m.Family!.Value)) Set(-g.Key - 1, [.. g]);
        foreach (var m in free) Set(m.Id, [m]);

        // One of each kind in each language: when there would be two, nobody knows which of them it is.
        void Join(Member a, Member b)
        {
            var (x, y) = (of[a.Id], of[b.Id]); if (x == y) return;
            var (one, two) = (sets[x], sets[y]); if (one.Any(m => two.Any(n => !Fit(m, n)))) return;
            // By hand stays the head.
            var (into, from) = x < 0 || y >= 0 && one.Min(m => m.Id) < two.Min(m => m.Id) ? (x, y) : (y, x); if (from < 0) return;
            var list = sets[from]; sets.Remove(from); Set(into, [.. sets[into], .. list]);
        }
        static bool Writers(Member a, Member b) => MetadataService.SamePerson(a.Authors, b.Authors) != false;
        void Pairs(IEnumerable<IGrouping<string, Member>> groups, Func<Member, Member, bool> agree, bool only = false)
        {
            foreach (var g in groups)
            {
                var some = g.DistinctBy(m => m.Id).OrderBy(m => m.Id).ToList(); if (some.Count is < 2 or > 24) continue;
                // Two called "Batman" in the same language, that nothing tells apart: a title is not enough to say which one goes with the others.
                bool Twin(Member m) => only && some.Any(o => o.Id != m.Id && o.Kind == m.Kind && o.Tongue == m.Tongue && o.Dated == m.Dated);
                // Those whose folders have the same year first: "Batman (2016) (FR)" goes with "Batman (2016) (EN)".
                foreach (var (a, b) in some.SelectMany((a, i) => some.Skip(i + 1).Select(b => (a, b))).OrderByDescending(p => p.a.Dated != null && p.a.Dated == p.b.Dated)) if (Fit(a, b) && !Twin(a) && !Twin(b) && agree(a, b)) Join(a, b);
            }
        }
        var here = all.Where(m => of.ContainsKey(m.Id)).ToList();
        // The same number in a source; then the same works; then the same title, in its language or in that of the original.
        Pairs(here.SelectMany(m => MetadataService.ParseIds(m.ProviderIds).Where(x => SameNumber.Contains(x.Key) && x.Value.Length > 0).Select(x => (Key: $"{x.Key}:{x.Value}", m))).GroupBy(x => x.Key, x => x.m), (_, _) => true);
        Pairs(here.SelectMany(m => m.Works.Select(w => (Key: w.ToString(System.Globalization.CultureInfo.InvariantCulture), m))).GroupBy(x => x.Key, x => x.m), (a, b) => a.Works.Count(b.Works.Contains) * 2 >= Math.Min(a.Works.Count, b.Works.Count));
        Pairs(here.SelectMany(m => new[] { KeyOf(m.Name), KeyOf(m.Original) }.Where(k => k.Length > 1).Distinct().Select(k => (Key: k, m))).GroupBy(x => x.Key, x => x.m), Writers, only: true);

        var answer = all.ToDictionary(m => m.Id, m => m.ByHand ? m.Family : null);
        foreach (var (key, list) in sets) if (list.Count > 1) { var number = key < 0 ? -key - 1 : list.Min(m => m.Id); foreach (var m in list) answer[m.Id] = number; }
        return answer;
    }

    /// <summary>Looks at everything again. How many pages changed family.</summary>
    internal static async Task<int> RefreshAsync(AppDb db, CancellationToken ct)
    {
        await One.WaitAsync(ct);
        try
        {
            // A recording and a text that somebody linked are one book: as if they had a number of their own that nobody else has.
            var links = (await (from l in db.ItemLinks.AsNoTracking() join a in db.Items on l.AudioItemId equals a.Id join b in db.Items on l.BookItemId equals b.Id select new { A = a.SeriesId, B = b.SeriesId, W = -l.AudioItemId }).ToListAsync(ct))
                .SelectMany(l => new[] { (l.A, l.W), (l.B, l.W) }).ToLookup(x => x.Item1, x => x.W);
            var works = (await db.Items.AsNoTracking().Where(i => i.WorkId != null).Select(i => new { i.SeriesId, W = i.WorkId!.Value }).ToListAsync(ct)).ToLookup(x => x.SeriesId, x => x.W);
            var rows = await db.Series.AsNoTracking().Where(s => s.Library!.Kind != LibraryKind.Podcast && s.Library.Category != Issues.Category)
                .Select(s => new { s.Id, s.Library!.Kind, s.Name, s.OriginalName, s.Authors, s.Language, s.ProviderIds, s.FolderPath, s.FamilyId, s.LockedFields }).ToListAsync(ct);
            var all = rows.Select(s => new Member(s.Id, s.Kind, s.Name, s.OriginalName, s.Authors, s.Language, s.ProviderIds, Path.GetFileName(s.FolderPath), s.FamilyId, ByHand.Locks(s.LockedFields).Contains(Field)) { Works = [.. works[s.Id], .. links[s.Id]] }).ToList();
            var now = Sort(all); var changed = all.Where(m => now[m.Id] != m.Family).ToList();
            foreach (var g in changed.GroupBy(m => now[m.Id]))
                foreach (var some in g.Select(m => m.Id).Chunk(500)) await db.Series.Where(s => some.Contains(s.Id)).ExecuteUpdateAsync(u => u.SetProperty(s => s.FamilyId, g.Key), ct);
            return changed.Count;
        }
        finally { One.Release(); }
    }

    // ------------------------------------------------------------------ for whoever looks

    /// <summary>What a person chose on the page of a series: "tongue:12" = 34, the series 34 for the family 12.</summary>
    internal static Dictionary<int, int> ChosenBy(UserPreferences p) => p.Reader.Where(x => x.Key.StartsWith("tongue:", StringComparison.Ordinal) && x.Value.ValueKind is System.Text.Json.JsonValueKind.Number or System.Text.Json.JsonValueKind.String)
        .Select(x => (F: int.TryParse(x.Key["tongue:".Length..], out var f) ? f : 0, S: int.TryParse(x.Value.ToString(), out var s) ? s : 0)).Where(x => x.F > 0).DistinctBy(x => x.F).ToDictionary(x => x.F, x => x.S);

    /// <summary>The cards that go behind another one, and the languages that each one that stays has.</summary>
    internal sealed record Faces(HashSet<int> Drop, Dictionary<int, List<string>> Tongues, Dictionary<int, List<LibraryKind>> Also)
    {
        internal IQueryable<Series> Of(IQueryable<Series> query) { if (Drop.Count == 0) return query; var drop = Drop; return query.Where(s => !drop.Contains(s.Id)); }
    }

    /// <summary>
    /// Among the series that answer, the one of each family that this person sees: the one they chose, else the one they have begun, else the one in their language.
    /// With <paramref name="apart"/>, one for each library: a text and its recording each stand on their own shelf.
    /// </summary>
    internal static async Task<Faces> FacesAsync(AppDb db, UserService users, int uid, IQueryable<Series> query, CancellationToken ct, bool apart = false)
    {
        var some = await query.Where(s => s.FamilyId != null).Select(s => new { s.Id, Family = s.FamilyId!.Value, s.LibraryId, s.Language, s.Library!.Kind, Begun = db.Progress.Where(p => p.UserId == uid && p.SeriesId == s.Id).Max(p => (DateTime?)p.UpdatedAt) }).ToListAsync(ct);
        HashSet<int> drop = []; Dictionary<int, List<string>> tongues = []; Dictionary<int, List<LibraryKind>> also = [];
        if (some.Count == 0) return new(drop, tongues, also);
        var mine = users.Preferences(uid); var chosen = ChosenBy(mine); var tongue = users.TongueOf(uid, mine);
        foreach (var g in some.GroupBy(s => (s.Family, Shelf: apart ? s.LibraryId : 0)).Where(g => g.Count() > 1))
        {
            var face = g.OrderByDescending(s => chosen.GetValueOrDefault(s.Family) == s.Id).ThenByDescending(s => s.Begun != null).ThenByDescending(s => s.Begun).ThenByDescending(s => tongue != null && Languages.Two(s.Language) == tongue)
                .ThenBy(s => s.Kind == LibraryKind.Audiobook).ThenBy(s => s.Id).First();
            foreach (var s in g) if (s.Id != face.Id) drop.Add(s.Id);
            if (g.Select(s => s.Kind).Distinct().ToList() is { Count: > 1 } kinds) also[face.Id] = kinds;
            if (g.Select(s => Languages.Two(s.Language)).OfType<string>().Distinct().ToList() is { Count: > 1 } list) tongues[face.Id] = [.. list.OrderByDescending(l => l == Languages.Two(face.Language)).ThenBy(l => l, StringComparer.Ordinal)];
        }
        return new(drop, tongues, also);
    }

    /// <summary>The same, in one step: without the cards that another one stands for.</summary>
    internal static async Task<IQueryable<Series>> OneEachAsync(AppDb db, UserService users, int uid, IQueryable<Series> query, CancellationToken ct) => (await FacesAsync(db, users, uid, query, ct, apart: true)).Of(query);

    /// <summary>In a series that has its books in several languages, those that go with this one: its own language, and what says none.</summary>
    internal static List<T> Beside<T>(IEnumerable<T> books, string? language, Func<T, string?> of)
    {
        var mine = Languages.Two(language); var all = books.ToList();
        return mine == null ? all : [.. all.Where(b => Languages.Two(of(b)) is not { } l || l == mine)];
    }
}

/// <summary>The families are looked at after each scan. What the sources find in between, titles in the original language, numbers of works, is taken in from time to time.</summary>
public sealed class FamilyKeeper(IDbContextFactory<AppDb> dbf, ILogger<FamilyKeeper> log) : BackgroundService
{
    /// <summary>The books that were there before the server listened to their words: a few at a time, when nobody is waiting for the disk.</summary>
    private async Task HearAsync(CancellationToken stop)
    {
        var told = 0;
        while (true)
        {
            await using var db = await dbf.CreateDbContextAsync(stop);
            var some = await db.Items.Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => i.LanguageFrom == null && i.Format == ItemFormat.Epub).OrderBy(i => i.Id).Take(40).ToListAsync(stop); if (some.Count == 0) break;
            foreach (var i in some)
            {
                await Background.Courtesy.GiveWayAsync(stop);
                var was = i.Language; if (!File.Exists(i.Path)) { i.LanguageFrom = "file"; continue; }
                LibraryScanner.Hear(i, i.Series!.Library!);
                // What somebody wrote themselves stays.
                if (i.Custom || ByHand.Locks(i.LockedFields).Contains("language")) i.Language = was;
                if (Languages.Two(was) == Languages.Two(i.Language)) { i.Language = was ?? i.Language; continue; }
                told++; var s = i.Series; if (!s.Custom && !ByHand.Locks(s.LockedFields).Contains("language") && (s.ItemCount == 1 || s.Language == null)) s.Language = i.Language;
            }
            await db.SaveChangesAsync(stop);
        }
        if (told > 0) log.LogInformation("{Count} books said themselves which language they are in", told);
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await Task.Delay(TimeSpan.FromSeconds(25), stop);
        while (!stop.IsCancellationRequested)
        {
            try { await using var db = await dbf.CreateDbContextAsync(stop); await HearAsync(stop); if (await Families.RefreshAsync(db, stop) is > 0 and var n) log.LogInformation("{Count} series found their other languages", n); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "The languages of the series were not looked at"); }
            await Task.Delay(TimeSpan.FromHours(2), stop);
        }
    }
}
