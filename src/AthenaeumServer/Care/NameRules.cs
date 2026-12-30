using System.Text.Json;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Care;

/// <summary>What an administrator said about a name: it is written so, it is two names, or it is never taken. An empty <see cref="To"/>: never.</summary>
/// <param name="Field">"people", "genres", "tags" or "publisher".</param>
public record NameRule(string Field, string From, List<string> To);

/// <summary>
/// The names of the library, tidied for good: a rule changes the books that are there, and is remembered for those that come, whatever file or source they
/// come from. The rules are applied where every book is written (<see cref="AppDb.SaveChanges(bool)"/>), so that nothing gets past them.
/// </summary>
public static class NameRules
{
    public const string Setting = "names.rules";
    private static volatile Dictionary<(string, string), List<string>> _rules = [];
    private static volatile List<NameRule> _list = [];
    public static IReadOnlyList<NameRule> All => _list;
    private static string Key(string s) => s.Trim().ToLowerInvariant();

    public static List<NameRule> Read(string? json) { try { return string.IsNullOrWhiteSpace(json) ? [] : [.. (JsonSerializer.Deserialize<List<NameRule>>(json, Web) ?? []).Where(r => r is { From.Length: > 0, To: not null })]; } catch (JsonException) { return []; } }
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public static string Write(IEnumerable<NameRule> rules) => JsonSerializer.Serialize(rules, Web);

    /// <summary>A rule that leads to a name that has one itself goes on to the end of it; one that comes back to its start stops there.</summary>
    public static void Load(string? json)
    {
        var list = Read(json); var map = new Dictionary<(string, string), List<string>>();
        foreach (var r in list) map[(r.Field, Key(r.From))] = r.To;
        foreach (var k in map.Keys.ToList())
        {
            var seen = new HashSet<string> { k.Item2 }; List<string> Go(string name) => map.TryGetValue((k.Item1, Key(name)), out var next) && seen.Add(Key(name)) ? [.. next.SelectMany(Go)] : [name];
            map[k] = [.. map[k].SelectMany(Go).Distinct(StringComparer.OrdinalIgnoreCase)];
        }
        _rules = map; _list = list;
    }

    /// <summary>The names in a list, after the rules. The same object comes back when nothing changes.</summary>
    public static string? Apply(string field, string? value)
    {
        var rules = _rules; if (rules.Count == 0 || string.IsNullOrWhiteSpace(value)) return value;
        if (field == "publisher") return rules.TryGetValue((field, Key(value)), out var p) ? p.Count == 0 ? null : string.Join(", ", p) : value;
        var parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); var changed = false; var names = new List<string>();
        foreach (var part in parts) if (rules.TryGetValue((field, Key(part)), out var to)) { changed = true; names.AddRange(to); } else names.Add(part);
        if (!changed) return value;
        var all = string.Join(", ", names.Distinct(StringComparer.OrdinalIgnoreCase)); return all.Length > 0 ? all : null;
    }

    /// <summary>What is about to be written, seen by the rules first.</summary>
    public static void OnSave(AppDb db)
    {
        if (_rules.Count == 0) return;
        foreach (var e in db.ChangeTracker.Entries()) if (e.State is EntityState.Added or EntityState.Modified) Tidy(e.Entity);
    }

    private static void Tidy(object entry)
    {
        if (entry is Item i)
        {
            (i.Authors, i.Artists, i.Narrators, i.Guests) = (Apply("people", i.Authors), Apply("people", i.Artists), Apply("people", i.Narrators), Apply("people", i.Guests));
            (i.Genres, i.Tags, i.Publisher) = (Apply("genres", i.Genres), Apply("tags", i.Tags), Apply("publisher", i.Publisher));
        }
        else if (entry is Series s)
        {
            (s.Authors, s.Artists, s.Narrators) = (Apply("people", s.Authors), Apply("people", s.Artists), Apply("people", s.Narrators));
            (s.Genres, s.Tags, s.Publisher) = (Apply("genres", s.Genres), Apply("tags", s.Tags), Apply("publisher", s.Publisher));
        }
    }

    // ---------------------------------------------------------------- the lists, and what is done to them

    public record Named(string Name, int Books);
    /// <summary>Every name of a kind, and how many books have it.</summary>
    public static async Task<List<Named>> ListAsync(AppDb db, string field, CancellationToken ct)
    {
        var count = new Dictionary<string, (string Name, HashSet<int> Books)>(StringComparer.OrdinalIgnoreCase);
        void Add(int id, string? names) { foreach (var n in field == "publisher" ? names is { Length: > 0 } ? [names.Trim()] : [] : (names ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) { if (!count.TryGetValue(n, out var c)) count[n] = c = (n, []); c.Books.Add(id); } }
        var items = db.Items.AsNoTracking();
        if (field == "people") foreach (var i in await items.Select(i => new { i.Id, A = i.Authors ?? i.Series!.Authors, B = i.Artists ?? i.Series!.Artists, C = i.Narrators ?? i.Series!.Narrators, i.Guests }).ToListAsync(ct)) { Add(i.Id, i.A); Add(i.Id, i.B); Add(i.Id, i.C); Add(i.Id, i.Guests); }
        else foreach (var i in await (field == "genres" ? items.Select(i => new { i.Id, V = i.Genres ?? i.Series!.Genres }) : field == "tags" ? items.Select(i => new { i.Id, V = i.Tags ?? i.Series!.Tags }) : items.Select(i => new { i.Id, V = i.Publisher ?? i.Series!.Publisher })).ToListAsync(ct)) Add(i.Id, i.V);
        return [.. count.Values.Select(c => new Named(c.Name, c.Books.Count)).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>
    /// The new rule in all the books that have the name now: those that somebody wrote by hand too, since somebody asks for it. Returns how many entries changed.
    /// </summary>
    public static async Task<int> SweepAsync(AppDb db, string field, IReadOnlyCollection<string> from, CancellationToken ct)
    {
        var n = 0; var likes = from.Select(f => $"%{f.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%").ToList();
        db.Settling = true;
        try
        {
            foreach (var like in likes)
            {
                var items = field switch
                {
                    "people" => db.Items.Where(i => EF.Functions.Like(i.Authors!, like, "\\") || EF.Functions.Like(i.Artists!, like, "\\") || EF.Functions.Like(i.Narrators!, like, "\\") || EF.Functions.Like(i.Guests!, like, "\\")),
                    "genres" => db.Items.Where(i => EF.Functions.Like(i.Genres!, like, "\\")), "tags" => db.Items.Where(i => EF.Functions.Like(i.Tags!, like, "\\")), _ => db.Items.Where(i => EF.Functions.Like(i.Publisher!, like, "\\")),
                };
                var series = field switch
                {
                    "people" => db.Series.Where(i => EF.Functions.Like(i.Authors!, like, "\\") || EF.Functions.Like(i.Artists!, like, "\\") || EF.Functions.Like(i.Narrators!, like, "\\")),
                    "genres" => db.Series.Where(i => EF.Functions.Like(i.Genres!, like, "\\")), "tags" => db.Series.Where(i => EF.Functions.Like(i.Tags!, like, "\\")), _ => db.Series.Where(i => EF.Functions.Like(i.Publisher!, like, "\\")),
                };
                foreach (var i in await items.ToListAsync(ct)) { var was = (i.Authors, i.Artists, i.Narrators, i.Guests, i.Genres, i.Tags, i.Publisher); Tidy(i); if (was != (i.Authors, i.Artists, i.Narrators, i.Guests, i.Genres, i.Tags, i.Publisher)) { n++; if (field == "people") { i.Indexed = false; i.SearchText = Scanning.NameParser.Normalize($"{i.Title} {i.Saga} {i.FileName} {i.Authors} {i.Artists} {i.Narrators}"); } } }
                foreach (var s in await series.ToListAsync(ct)) { var was = (s.Authors, s.Artists, s.Narrators, s.Genres, s.Tags, s.Publisher); Tidy(s); if (was != (s.Authors, s.Artists, s.Narrators, s.Genres, s.Tags, s.Publisher)) { n++; if (field == "people") s.Indexed = false; } }
                await db.SaveChangesAsync(ct); db.ChangeTracker.Clear();
            }
        }
        finally { db.Settling = false; }
        return n;
    }
}
