using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.OtherApps;

/// <summary>
/// The library as an OPDS 1.2 catalog, for KOReader, Moon+ Reader, Librera, Panels, Chunky and others: folders to browse, a search, files to
/// download, and comics to read page by page without downloading them (OPDS-PSE).
/// </summary>
public static class Opds
{
    private static readonly XNamespace A = "http://www.w3.org/2005/Atom", O = "http://opds-spec.org/2010/catalog", Dc = "http://purl.org/dc/terms/", Pse = "http://vaemendis.net/opds-pse/ns", S = "http://a9.com/-/spec/opensearch/1.1/";
    private const string Nav = "application/atom+xml;profile=opds-catalog;kind=navigation", Acq = "application/atom+xml;profile=opds-catalog;kind=acquisition";
    private const int PageSize = 50;

    public static void MapOpds(this IEndpointRouteBuilder app)
    {
        var opds = app.MapGroup("/opds").RequireAuthorization().AddEndpointFilter(async (c, next) =>
            c.HttpContext.RequestServices.GetRequiredService<SettingsService>().GetBool("apps.others") ? await next(c) : Results.NotFound());

        opds.MapGet("", (HttpContext ctx, Shelf shelf, SettingsService settings) =>
        {
            var w = new Words(ctx);
            var entries = new List<XElement> { Folder(ctx, "continue", w.Continue, w.ContinueHelp, "continue", Acq), Folder(ctx, "new", w.New, w.NewHelp, "new", Acq) };
            entries.AddRange(shelf.Libraries(ctx.User.UserId()).Where(l => l.Kind is not (LibraryKind.Podcast or LibraryKind.Audiobook)).Select(l => Folder(ctx, $"library-{l.Id}", l.Name, null, $"library/{l.Id}")));
            return Feed(ctx, "root", settings.Get("site.name") is { Length: > 0 } n ? n : "Athenaeum", Nav, entries);
        });

        // The three smallest feeds: what is being read, what came in, what a search finds.
        opds.MapGet("/continue", async (HttpContext ctx, Shelf shelf, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            var ids = await shelf.Db.Progress.AsNoTracking().Where(p => p.UserId == uid && !p.Finished && p.Percent > 0 && p.AsideAt == null).OrderByDescending(p => p.UpdatedAt).Take(60).Select(p => p.ItemId).ToListAsync(ct);
            var found = await Books(shelf, uid).Where(i => ids.Contains(i.Id)).ToListAsync(ct);
            return Feed(ctx, "continue", new Words(ctx).Continue, Acq, await Entries(ctx, shelf, found.OrderBy(i => ids.IndexOf(i.Id)).ToList(), ct));
        });
        opds.MapGet("/new", async (HttpContext ctx, Shelf shelf, CancellationToken ct) =>
            Feed(ctx, "new", new Words(ctx).New, Acq, await Entries(ctx, shelf, await Books(shelf, ctx.User.UserId()).OrderByDescending(i => i.AddedAt).Take(PageSize).ToListAsync(ct), ct)));
        opds.MapGet("/search", async (HttpContext ctx, Shelf shelf, CancellationToken ct, string q = "", int page = 1) =>
        {
            var words = NameParser.Normalize(q).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var query = Books(shelf, ctx.User.UserId());
            foreach (var word in words) query = query.Where(i => i.SearchText.Contains(word) || i.Series!.SearchText.Contains(word));
            var total = words.Length == 0 ? 0 : await query.CountAsync(ct);
            var list = total == 0 ? [] : await query.OrderBy(i => i.Series!.SortName).ThenBy(i => i.SortKey).Skip((Math.Max(1, page) - 1) * PageSize).Take(PageSize).ToListAsync(ct);
            return Feed(ctx, "search", q, Acq, await Entries(ctx, shelf, list, ct), page, total, $"search?q={Uri.EscapeDataString(q)}");
        });
        opds.MapGet("/opensearch.xml", (HttpContext ctx) => Xml(new XElement(S + "OpenSearchDescription", new XElement(S + "ShortName", "Athenaeum"), new XElement(S + "Description", "Athenaeum"), new XElement(S + "InputEncoding", "UTF-8"),
            new XElement(S + "Url", new XAttribute("type", Acq), new XAttribute("template", Link(ctx, "search?q={searchTerms}"))), new XElement(S + "Url", new XAttribute("type", "application/atom+xml"), new XAttribute("template", Link(ctx, "search?q={searchTerms}")))), "application/opensearchdescription+xml"));

        // A library: its series. A series of one book goes straight to the book.
        opds.MapGet("/library/{id:int}", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct, int page = 1) =>
        {
            var uid = ctx.User.UserId();
            if (shelf.Libraries(uid).FirstOrDefault(l => l.Id == id) is not { } lib) return Results.NotFound();
            var all = shelf.Series(uid).Where(s => s.LibraryId == id);
            var total = await all.CountAsync(ct);
            var list = await all.OrderBy(s => s.SortName).Skip((Math.Max(1, page) - 1) * PageSize).Take(PageSize).ToListAsync(ct);
            var ids = list.Where(s => s.ItemCount == 1).Select(s => s.Id).ToList();
            var alone = (await Entries(ctx, shelf, await Books(shelf, uid).Where(i => ids.Contains(i.SeriesId)).ToListAsync(ct), ct)).ToDictionary(e => e.Annotation<Of>()!.Series);
            var w = new Words(ctx);
            return Feed(ctx, $"library-{id}", lib.Name, Acq, list.Select(s => alone.GetValueOrDefault(s.Id) ?? Folder(ctx, $"series-{s.Id}", s.Name, s.Summary, $"series/{s.Id}", Acq, s.CoverKey, w.Books(s.ItemCount), s.UpdatedAt)), page, total, $"library/{id}?");
        });
        opds.MapGet("/series/{id:int}", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct, int page = 1) =>
        {
            var uid = ctx.User.UserId();
            var s = await shelf.Series(uid).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null) return Results.NotFound();
            var all = Books(shelf, uid).Where(i => i.SeriesId == id);
            var total = await all.CountAsync(ct);
            return Feed(ctx, $"series-{id}", s.Name, Acq, await Entries(ctx, shelf, await all.OrderBy(i => i.SortKey).Skip((Math.Max(1, page) - 1) * PageSize).Take(PageSize).ToListAsync(ct), ct), page, total, $"series/{id}?");
        });

        opds.MapGet("/cover/{key}/{w:int}", async (string key, int w, HttpContext ctx, Shelf shelf, CancellationToken ct) =>
        {
            if (await shelf.Cover(key.All(char.IsAsciiHexDigit) ? key : null, Math.Clamp(w, 100, 1200), ct) is not { } jpg) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=604800";
            return Results.File(jpg, "image/jpeg");
        });
        opds.MapGet("/page/{id:int}/{n}", async (int id, string n, HttpContext ctx, Shelf shelf, CancellationToken ct, string? width = null) =>
        {
            var i = await shelf.Item(ctx.User.UserId(), id, ct);
            // Some apps leave {pageNumber} or {maxWidth} as they are when they do not use them.
            if (i == null || !int.TryParse(n, out var page) || await shelf.Page(i, page, int.TryParse(width, out var w) && w > 0 ? w : null, SkiaSharp.SKEncodedImageFormat.Jpeg, ct) is not { } p) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(p.Data, p.Mime);
        });
        // The name at the end is for the apps that take the name of the file from the address.
        opds.MapGet("/file/{id:int}/{name?}", async (int id, HttpContext ctx, Shelf shelf, KoreaderIndex index, CancellationToken ct) =>
        {
            if (!shelf.Users.May(ctx.User, Rights.Download)) return Results.StatusCode(403);
            var i = await shelf.Item(ctx.User.UserId(), id, ct);
            if (i == null) return Results.NotFound();
            if (i.Format == ItemFormat.ImageFolder) return Results.Stream(s => Zip(i, s, ct), "application/vnd.comicbook+zip", FileName(i));
            if (!File.Exists(i.Path)) return Results.NotFound();
            // KOReader will ask where this very file was left: its digest is known from now on.
            await index.Add(i, ct);
            return Results.File(i.Path, Mime(i), FileName(i), enableRangeProcessing: true);
        });
    }

    private static IQueryable<Item> Books(Shelf shelf, int user)
    {
        var libs = shelf.Libraries(user).Where(l => l.Kind is not (LibraryKind.Podcast or LibraryKind.Audiobook)).Select(l => l.Id).ToList();
        var adult = shelf.Users.SeesAdult(user);
        // Only what is read: these apps do not play audiobooks.
        return shelf.Db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => libs.Contains(i.LibraryId) && (adult || i.Series!.Adult != true || i.Series.Library!.Adult) && i.Format != ItemFormat.Audio);
    }

    private static async Task Zip(Item i, Stream to, CancellationToken ct)
    {
        // ZipArchive writes its directory when it closes, without waiting: into memory first, page by page.
        var pages = (i.Pages ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await using var file = new FileStream(Path.GetTempFileName(), FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
            foreach (var p in pages)
            {
                var path = Path.Combine(i.Path, p);
                if (!File.Exists(path)) continue;
                await using var e = zip.CreateEntry(p.Replace('\\', '/'), CompressionLevel.NoCompression).Open();
                await using var from = File.OpenRead(path);
                await from.CopyToAsync(e, ct);
            }
        file.Position = 0;
        await file.CopyToAsync(to, ct);
    }

    // ================================================================== Atom

    private record Of(int Series);

    private static string Base(HttpContext ctx) => $"{ctx.Request.PathBase}/opds";
    private static string Link(HttpContext ctx, string path) => $"{Base(ctx)}/{path}";
    private static string Stamp(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
    private static XElement L(string rel, string href, string type, params object[] more) => new(A + "link", new XAttribute("rel", rel), new XAttribute("href", href), new XAttribute("type", type), more);

    private static XElement Folder(HttpContext ctx, string id, string title, string? about, string path, string type = Nav, string? cover = null, string? note = null, DateTime? at = null) => new(A + "entry",
        new XElement(A + "title", Clean(title)), new XElement(A + "id", $"urn:athenaeum:{id}"), new XElement(A + "updated", Stamp(at ?? DateTime.UtcNow)),
        new XElement(A + "content", new XAttribute("type", "text"), Clean(string.Join("\n\n", new[] { note, about }.Where(x => !string.IsNullOrWhiteSpace(x))))),
        L("subsection", Link(ctx, path), type), Covers(ctx, cover));

    private static object? Covers(HttpContext ctx, string? key) => key == null ? null : new[] { L("http://opds-spec.org/image", Link(ctx, $"cover/{key}/800"), "image/jpeg"), L("http://opds-spec.org/image/thumbnail", Link(ctx, $"cover/{key}/300"), "image/jpeg") };

    private static async Task<List<XElement>> Entries(HttpContext ctx, Shelf shelf, List<Item> items, CancellationToken ct)
    {
        var uid = ctx.User.UserId();
        var ids = items.Select(i => i.Id).ToList();
        var progress = await shelf.Db.Progress.AsNoTracking().Where(p => p.UserId == uid && ids.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
        var order = Titles.Order(ctx.RequestServices.GetRequiredService<SettingsService>().Get(Titles.Setting));
        return items.Select(i =>
        {
            var s = i.Series!;
            var p = progress.GetValueOrDefault(i.Id);
            var name = s.ItemCount == 1 && i.Saga == null ? s.Name : Titles.Text(Titles.Of(i, s, s.Library!.Kind), order);
            var e = new XElement(A + "entry", new XElement(A + "title", Clean(name)), new XElement(A + "id", $"urn:athenaeum:item-{i.Id}"), new XElement(A + "updated", Stamp(i.UpdatedAt)),
                $"{i.Authors ?? s.Authors},{i.Artists ?? s.Artists}".Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Take(6).Select(a => new XElement(A + "author", new XElement(A + "name", Clean(a)))),
                (i.Genres ?? s.Genres ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(g => new XElement(A + "category", new XAttribute("term", Clean(g)), new XAttribute("label", Clean(g)))),
                (i.Language ?? s.Language) is { Length: > 0 } ? new XElement(Dc + "language", Clean(i.Language ?? s.Language!)) : null, (i.Publisher ?? s.Publisher) is { Length: > 0 } ? new XElement(Dc + "publisher", Clean(i.Publisher ?? s.Publisher!)) : null,
                (i.Year ?? s.Year) is > 0 ? new XElement(Dc + "issued", (i.Year ?? s.Year).ToString()) : null, i.Isbn is { Length: > 0 } isbn ? new XElement(Dc + "identifier", $"urn:isbn:{Clean(isbn)}") : null,
                new XElement(A + "summary", new XAttribute("type", "text"), Clean(ByHand.Summary(i, s) ?? "")), Covers(ctx, i.CoverKey ?? s.CoverKey));
            // An open link: it can be downloaded without buying or borrowing anything.
            e.Add(L("http://opds-spec.org/acquisition/open-access", Link(ctx, $"file/{i.Id}/{Uri.EscapeDataString(FileName(i))}"), Mime(i), i.Format == ItemFormat.ImageFolder ? "" : new XAttribute("length", i.Size), new XAttribute("title", FileName(i))));
            if (i.PageCount > 0 && i.Format is (ItemFormat.Archive or ItemFormat.ImageFolder or ItemFormat.Pdf))
                e.Add(new XElement(A + "link", new XAttribute("rel", "http://vaemendis.net/opds-pse/stream"), new XAttribute("type", "image/jpeg"), new XAttribute("href", Link(ctx, $"page/{i.Id}/{{pageNumber}}?width={{maxWidth}}")),
                    new XAttribute(Pse + "count", i.PageCount), p is { Percent: > 0 } ? new[] { new XAttribute(Pse + "lastRead", p.Finished ? i.PageCount : p.Page + 1), new XAttribute(Pse + "lastReadDate", Stamp(p.UpdatedAt)) } : null));
            e.AddAnnotation(new Of(s.Id));
            return e;
        }).ToList();
    }

    private static string FileName(Item i) => i.Format == ItemFormat.ImageFolder ? Podcasts.FeedReader.FileName(i.FileName) + ".cbz" : Path.GetFileName(i.Path);
    private static string Mime(Item i) => i.Format == ItemFormat.ImageFolder ? "application/vnd.comicbook+zip" : Path.GetExtension(i.Path).ToLowerInvariant() switch
    {
        ".epub" or ".kepub" => "application/epub+zip", ".mobi" or ".azw" or ".prc" => "application/x-mobipocket-ebook", ".azw3" => "application/vnd.amazon.ebook", ".fb2" => "application/x-fictionbook+xml", ".txt" => "text/plain", ".djvu" or ".djv" => "image/vnd.djvu", ".pdf" => "application/pdf", ".cbz" or ".zip" => "application/vnd.comicbook+zip", ".cbr" or ".rar" => "application/vnd.comicbook-rar", ".cb7" or ".7z" => "application/x-cb7",
        ".mp3" => "audio/mpeg", ".m4a" or ".m4b" or ".mp4" => "audio/mp4", ".ogg" or ".opus" => "audio/ogg", ".flac" => "audio/flac", _ => "application/octet-stream",
    };

    private static IResult Feed(HttpContext ctx, string id, string title, string kind, IEnumerable<XElement> entries, int page = 1, int total = -1, string? again = null)
    {
        var self = $"{ctx.Request.PathBase}{ctx.Request.Path}{ctx.Request.QueryString}";
        var pages = total < 0 ? 1 : Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        XElement? Turn(string rel, int n) => again == null || n < 1 || n > pages || n == page ? null : L(rel, Link(ctx, $"{again}{(again.EndsWith('?') ? "" : "&")}page={n}"), kind);
        return Xml(new XElement(A + "feed", new XAttribute(XNamespace.Xmlns + "opds", O), new XAttribute(XNamespace.Xmlns + "dc", Dc), new XAttribute(XNamespace.Xmlns + "pse", Pse), new XAttribute(XNamespace.Xmlns + "opensearch", S),
            new XElement(A + "id", $"urn:athenaeum:{id}"), new XElement(A + "title", Clean(title)), new XElement(A + "updated", Stamp(DateTime.UtcNow)), new XElement(A + "author", new XElement(A + "name", "Athenaeum")),
            L("self", self, kind), L("start", Base(ctx), Nav), L("search", Link(ctx, "opensearch.xml"), "application/opensearchdescription+xml"),
            Turn("first", 1), Turn("previous", page - 1), Turn("next", page + 1), Turn("last", pages),
            total < 0 ? null : new[] { new XElement(S + "totalResults", total), new XElement(S + "itemsPerPage", PageSize), new XElement(S + "startIndex", (page - 1) * PageSize + 1) }, entries), kind);
    }

    private static IResult Xml(XElement root, string type) => Results.Bytes(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + root.ToString(SaveOptions.DisableFormatting)), type + ";charset=utf-8");

    /// <summary>Descriptions sometimes hold characters that XML refuses.</summary>
    private static string Clean(string s) => s.All(c => System.Xml.XmlConvert.IsXmlChar(c)) ? s : new string(s.Where(System.Xml.XmlConvert.IsXmlChar).ToArray());

    /// <summary>The few words of the catalog, in the language the app asks for.</summary>
    private class Words(HttpContext ctx)
    {
        private readonly string _lang = (ctx.Request.Headers.AcceptLanguage.FirstOrDefault() ?? "en").ToLowerInvariant();
        private static readonly Dictionary<string, string[]> All = new()
        {
            ["en"] = ["Continue", "What you are reading", "Recently added", "The last books that came in", "{0} books"],
            ["fr"] = ["Continuer", "Ce que vous lisez", "Ajouts récents", "Les derniers livres arrivés", "{0} livres"],
            ["es"] = ["Continuar", "Lo que estás leyendo", "Añadidos recientemente", "Los últimos libros que llegaron", "{0} libros"],
            ["it"] = ["Continua", "Quello che stai leggendo", "Aggiunti di recente", "Gli ultimi libri arrivati", "{0} libri"],
            ["pt"] = ["Continuar", "O que você está lendo", "Adicionados recentemente", "Os últimos livros que chegaram", "{0} livros"],
            ["de"] = ["Weiterlesen", "Was du gerade liest", "Neu hinzugefügt", "Die zuletzt eingetroffenen Bücher", "{0} Bücher"],
            ["ru"] = ["Продолжить", "Что вы читаете", "Недавно добавленные", "Последние поступления", "Книг: {0}"],
            ["ja"] = ["続きを読む", "読んでいる本", "最近追加", "新しく入った本", "{0} 冊"],
            ["ar"] = ["متابعة", "ما تقرؤه الآن", "أضيف حديثًا", "آخر الكتب الواردة", "عدد الكتب: {0}"],
        };
        private string[] W => All.GetValueOrDefault(_lang.Length >= 2 ? _lang[..2] : "en") ?? All["en"];
        public string Continue => W[0]; public string ContinueHelp => W[1]; public string New => W[2]; public string NewHelp => W[3];
        public string Books(int n) => string.Format(W[4], n);
    }
}
