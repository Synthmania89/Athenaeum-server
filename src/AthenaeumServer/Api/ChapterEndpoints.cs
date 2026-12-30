using System.Text.RegularExpressions;
using System.Xml.Linq;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

public record ChapterInput(string? Title, double Start);
public record ChaptersInput(List<ChapterInput> Chapters);
public record AnchorInput(int Part, int Letter, double Second);

/// <summary>The chapters of a recording put right by hand, with the wave of the sound to hear and see where they begin; and what ties a text to its recording, sentence by sentence.</summary>
public static partial class ChapterEndpoints
{
    public const string Lock = "chapters";
    [GeneratedRegex(@"^\W*(?:(?:chapter|chapitre|kapitel|cap[ií]tulo|capitolo|глава|track|piste|part|file|cd)?\W*\d+|unknown|sans titre|untitled)\W*$", RegexOptions.IgnoreCase)] private static partial Regex Bare();

    /// <summary>Why the chapters of a long recording look wrong. Null: they look right.</summary>
    public static string? Doubt(double duration, IReadOnlyList<(string Title, double Start, double End)> all, int tracks)
    {
        if (duration < 3600) return null;
        if (all.Count <= 1) return "none";
        if (duration / all.Count > 7200) return "few";
        if (all.Count > 8 && duration / all.Count < 60) return "many";
        if (all.Any(c => c.End - c.Start > 3 * 3600)) return "long";
        // A file each, all as long as one another: cut by a clock, not by the author.
        if (tracks == all.Count && all.Count > 5) { var lengths = all.Take(all.Count - 1).Select(c => c.End - c.Start).ToList(); if (lengths.Max() - lengths.Min() < 20) return "even"; }
        return null;
    }

    public static void MapChapters(this IEndpointRouteBuilder app)
    {
        // A few seconds of sound for the wave: X-From says where it really begins.
        app.MapGet("/api/items/{id:int}/clip", async (int id, double from, double to, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var i = await db.Items.AsNoTracking().Where(x => x.Id == id && x.Format == ItemFormat.Audio).Select(x => new { x.LibraryId, Adult = x.Series!.Adult == true && !x.Series.Library!.Adult }).FirstOrDefaultAsync(ct);
            if (i == null || !users.CanOpen(ctx.User.UserId(), i.LibraryId, i.Adult) || !(from >= 0) || !(to > from) || to - from > 240) return Results.NotFound();
            var t = await db.AudioTracks.AsNoTracking().Where(x => x.ItemId == id && x.Offset <= from + 0.01).OrderByDescending(x => x.Offset).Select(x => new { x.Path, x.Offset, x.Duration }).FirstOrDefaultAsync(ct);
            if (t == null || !File.Exists(t.Path)) return Results.NotFound(); using var _ = Background.Courtesy.Serving();
            var clip = await Task.Run(() => Path.GetExtension(t.Path).ToLowerInvariant() switch { ".mp3" => Mp3Clip.Cut(t.Path, from - t.Offset, to - t.Offset), ".m4a" or ".m4b" or ".mp4" => Mp4Chapters.Adts(t.Path, from - t.Offset, to - t.Offset), _ => null }, ct);
            if (clip is not var (data, at)) return Results.NotFound();
            ctx.Response.Headers["X-From"] = (t.Offset + at).ToString(System.Globalization.CultureInfo.InvariantCulture); ctx.Response.Headers.CacheControl = "private, max-age=3600"; return Results.Bytes(data, t.Path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ? "audio/mpeg" : "audio/aac");
        }).RequireAuthorization();

        var admin = app.MapGroup("/api/admin/items/{id:int}/chapters").RequireAuthorization("admin");
        admin.MapGet("/", async (int id, AppDb db, CancellationToken ct) =>
        {
            var i = await db.Items.AsNoTracking().Include(x => x.Chapters).Include(x => x.Tracks).FirstOrDefaultAsync(x => x.Id == id && x.Format == ItemFormat.Audio, ct); if (i == null) return Results.NotFound();
            // The names of the chapters in the text of the same book, when it is here.
            var texts = await db.Items.AsNoTracking().Where(x => x.Format == ItemFormat.Epub && (i.WorkId != null && x.WorkId == i.WorkId || db.ItemLinks.Any(l => l.AudioItemId == id && l.BookItemId == x.Id))).Select(x => new { x.Id, x.Path, Title = x.Title ?? x.FileName }).Take(4).ToListAsync(ct); var names = new List<object>();
            foreach (var t in texts) if (await Task.Run(() => Toc(t.Path), ct) is { Count: > 1 } toc) names.Add(new { t.Id, t.Title, names = toc });
            return Results.Ok(new { i.Id, i.Duration, own = i.LockedFields.Split(',').Contains(Lock), doubt = Doubt(i.Duration, [.. i.Chapters.OrderBy(c => c.Start).Select(c => (c.Title, c.Start, c.End))], i.Tracks.Count), chapters = i.Chapters.OrderBy(c => c.Index).Select(c => new { c.Title, c.Start, c.End }), tracks = i.Tracks.OrderBy(t => t.Index).Select(t => new { start = t.Offset, t.Duration, name = Path.GetFileNameWithoutExtension(t.Path) }), texts = names });
        });
        admin.MapPut("/", async (int id, ChaptersInput input, AppDb db, CancellationToken ct) =>
        {
            var i = await db.Items.Include(x => x.Chapters).FirstOrDefaultAsync(x => x.Id == id && x.Format == ItemFormat.Audio, ct); if (i == null) return Results.NotFound();
            var all = input.Chapters.Where(c => double.IsFinite(c.Start) && c.Start >= 0 && c.Start < i.Duration).OrderBy(c => c.Start).DistinctBy(c => Math.Round(c.Start, 1)).Take(2000).ToList(); if (all.Count == 0) return Results.BadRequest(new { error = "Il faut au moins un chapitre." });
            db.AudioChapters.RemoveRange(i.Chapters);
            i.Chapters = [.. all.Select((c, n) => new AudioChapter { Index = n, Title = (c.Title?.Trim() is { Length: > 0 } t ? t.Length > 200 ? t[..200] : t : $"Chapitre {n + 1}"), Start = n == 0 && c.Start < 1 ? 0 : c.Start, End = n + 1 < all.Count ? all[n + 1].Start : i.Duration })];
            if (!i.LockedFields.Split(',').Contains(Lock)) i.LockedFields = i.LockedFields.Length == 0 ? Lock : i.LockedFields + "," + Lock;
            await db.SaveChangesAsync(ct); return Results.Ok(new { count = all.Count });
        });
        // Those of the file again.
        admin.MapDelete("/", async (int id, AppDb db, Scanning.LibraryScanner scanner, CancellationToken ct) =>
        {
            var i = await db.Items.FirstOrDefaultAsync(x => x.Id == id && x.Format == ItemFormat.Audio, ct); if (i == null) return Results.NotFound();
            i.LockedFields = string.Join(',', i.LockedFields.Split(',').Where(f => f != Lock)); await db.SaveChangesAsync(ct); await scanner.ReadAgainAsync(i.SeriesId, [id], ct); return Results.NoContent();
        });

        app.MapGet("/api/admin/care/chapters", async (AppDb db, CancellationToken ct) =>
        {
            var long_ = await db.Items.AsNoTracking().Where(i => i.Duration >= 3600 && i.Series!.Library!.Kind == LibraryKind.Audiobook && !i.LockedFields.Contains(Lock)).Select(i => new { i.Id, i.SeriesId, Title = i.Title ?? i.FileName, Series = i.Series!.Name, i.Duration, Cover = i.CoverKey ?? i.Series.CoverKey, Tracks = i.Tracks.Count, Chapters = i.Chapters.OrderBy(c => c.Start).Select(c => new { c.Title, c.Start, c.End }).ToList() }).ToListAsync(ct);
            return long_.Select(i => new { i.Id, i.SeriesId, i.Title, i.Series, i.Duration, i.Cover, chapters = i.Chapters.Count, why = Doubt(i.Duration, [.. i.Chapters.Select(c => (c.Title, c.Start, c.End))], i.Tracks) ?? (i.Chapters.Count > 3 && i.Chapters.All(c => Bare().IsMatch(c.Title)) ? "names" : null) }).Where(i => i.why != null).OrderBy(i => i.why == "names").ThenBy(i => i.Title).Take(500);
        }).RequireAuthorization("admin");

        // ---------------- the text that lights up while it is read aloud
        var tie = app.MapGroup("/api/items/{id:int}/spoken/{audio:int}").RequireAuthorization();
        async Task<bool> Both(int id, int audio, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) => (await db.Items.AsNoTracking().Where(i => i.Id == id || i.Id == audio).Select(i => new { i.LibraryId, i.Format, Adult = i.Series!.Adult == true && !i.Series.Library!.Adult }).ToListAsync(ct)) is { Count: 2 } two && two.All(i => users.CanOpen(ctx.User.UserId(), i.LibraryId, i.Adult));
        tie.MapGet("/", async (int id, int audio, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) => await Both(id, audio, ctx, db, users, ct) ? Results.Ok(await db.SpokenAnchors.AsNoTracking().Where(a => a.BookId == id && a.AudioId == audio).OrderBy(a => a.Part).ThenBy(a => a.Letter).Select(a => new { a.Id, a.Part, a.Letter, a.Second, mine = a.UserId == ctx.User.UserId() }).ToListAsync(ct)) : Results.NotFound());
        // "This sentence is said now." It serves everybody who reads this book with this voice; one that says the opposite of another takes its place.
        tie.MapPost("/", async (int id, int audio, AnchorInput input, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            if (!await Both(id, audio, ctx, db, users, ct)) return Results.NotFound(); if (input.Part < 0 || input.Letter < 0 || !double.IsFinite(input.Second) || input.Second < 0) return Results.BadRequest();
            var all = await db.SpokenAnchors.Where(a => a.BookId == id && a.AudioId == audio).ToListAsync(ct);
            foreach (var a in all) { var later = a.Part > input.Part || a.Part == input.Part && a.Letter > input.Letter; if (later != a.Second > input.Second || a.Part == input.Part && Math.Abs(a.Letter - input.Letter) < 300 || Math.Abs(a.Second - input.Second) < 8) db.SpokenAnchors.Remove(a); }
            if (all.Count > 5000) return Results.BadRequest(); var made = new SpokenAnchor { BookId = id, AudioId = audio, Part = input.Part, Letter = input.Letter, Second = input.Second, UserId = ctx.User.UserId() }; db.SpokenAnchors.Add(made); await db.SaveChangesAsync(ct); return Results.Ok(new { made.Id });
        });
        tie.MapDelete("/", async (int id, int audio, HttpContext ctx, AppDb db, CancellationToken ct) => { var uid = ctx.User.UserId(); var admin2 = ctx.User.IsAdmin(); await db.SpokenAnchors.Where(a => a.BookId == id && a.AudioId == audio && (admin2 || a.UserId == uid)).ExecuteDeleteAsync(ct); return Results.NoContent(); });
    }

    /// <summary>The names of the chapters of an EPUB, the first floor of its table.</summary>
    internal static List<string> Toc(string path)
    {
        try
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(OtherBooks.Real(path)); static string One(string s) => Regex.Replace(s, @"\s+", " ").Trim();
            if (zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".ncx", StringComparison.OrdinalIgnoreCase)) is { } ncx) { using var s = ncx.Open(); var map = Xml.Load(s).Descendants().FirstOrDefault(e => e.Name.LocalName == "navMap"); var names = map?.Elements().Where(e => e.Name.LocalName == "navPoint").Select(p => One(p.Elements().FirstOrDefault(e => e.Name.LocalName == "navLabel")?.Value ?? "")).Where(t => t.Length > 0).ToList() ?? []; if (names.Count > 1) return names; }
            foreach (var e in zip.Entries.Where(e => e.FullName.Contains("nav", StringComparison.OrdinalIgnoreCase) && e.FullName.EndsWith("html", StringComparison.OrdinalIgnoreCase)))
            {
                using var s = e.Open(); var nav = Xml.Load(s).Descendants().FirstOrDefault(x => x.Name.LocalName == "nav" && x.Attributes().Any(a => a.Name.LocalName == "type" && a.Value.Contains("toc"))); var list = nav?.Elements().FirstOrDefault(x => x.Name.LocalName == "ol");
                if (list != null) return [.. list.Elements().Select(li => One(li.Elements().FirstOrDefault(x => x.Name.LocalName is "a" or "span")?.Value ?? "")).Where(t => t.Length > 0)];
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Xml.XmlException or UnauthorizedAccessException) { }
        return [];
    }
}
