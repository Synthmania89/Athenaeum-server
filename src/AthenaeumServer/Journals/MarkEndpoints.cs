using System.Globalization;
using System.Text;
using AthenaeumServer.Api;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Journals;

public record MarkInput(string? Cfi = null, int? Page = null, string? Boxes = null, double? Position = null, double? Percent = null, string? Chapter = null, string? Text = null,
    string? Note = null, string? Color = null, string? Style = null, string? Pointer = null, string? PointerEnd = null);
public record ManyMarks(List<int> Ids, string Do, string? Color = null, string? Style = null);
public record MarkLine(string? Title, string? Author, string? Text, string? Note, string? Chapter, string? Color, string? Style, double? Percent, int? Page, DateTime? CreatedAt, int? ItemId = null);
public record MarkDto(int Id, int ItemId, int SeriesId, string Book, string? Cfi, string? Pointer, int? Page, string? Boxes, double? Position, double Percent, string? Chapter, string? Text, string? Note,
    string Color, string Style, string Via, DateTime CreatedAt, DateTime UpdatedAt, DateTime? DeletedAt, string? PointerEnd = null);

/// <summary>What people mark in their books: <c>/api/items/{id}/marks</c> for a book, <c>/api/me/marks</c> for all of them. Each person sees their own.</summary>
public static class MarkEndpoints
{
    private static readonly string[] Colors = ["yellow", "green", "blue", "pink", "violet"], Styles = ["fill", "line", "strike", "wave"];
    private const int Most = 20_000;

    public static void MapMarks(this IEndpointRouteBuilder app)
    {
        var book = app.MapGroup("/api/items/{id:int}/marks").RequireAuthorization();
        book.MapGet("", async (int id, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await OpenAsync(db, users, uid, id, ct) == null) return Results.NotFound();
            return Results.Ok((await db.Marks.AsNoTracking().Where(m => m.UserId == uid && m.ItemId == id && m.DeletedAt == null).OrderBy(m => m.Percent).ThenBy(m => m.Id).ToListAsync(ct)).Select(Dto));
        });
        book.MapPost("", async (int id, MarkInput input, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await OpenAsync(db, users, uid, id, ct) is not { } i) return Results.NotFound();
            if (input is { Cfi: null, Page: null, Position: null }) return Results.BadRequest(new { error = "Où, dans le livre ?" });
            if (await db.Marks.CountAsync(m => m.UserId == uid, ct) >= Most) return Results.BadRequest(new { error = "Il y a trop de passages." });
            var m = new Mark { UserId = uid, ItemId = id, SeriesId = i.SeriesId, Book = Journal.Of(i, uid).Title };
            Change(m, input); db.Marks.Add(m); await db.SaveChangesAsync(ct);
            return Results.Ok(Dto(m));
        });

        var me = app.MapGroup("/api/me/marks").RequireAuthorization();
        me.MapGet("", async (HttpContext ctx, AppDb db, UserService users, CancellationToken ct, string? q = null, string? color = null, string? style = null, string? via = null, int? item = null, bool notes = false, bool trash = false, string? order = null, int offset = 0, int limit = 100) =>
        {
            var uid = ctx.User.UserId(); var mine = await VisibleAsync(db, users, uid, ct);
            var live = mine.Where(m => m.DeletedAt == null);
            var counts = await live.GroupBy(m => m.Color).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
            var vias = await live.GroupBy(m => m.Via).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
            var books = await live.GroupBy(m => m.ItemId).Select(g => new { ItemId = g.Key, Count = g.Count(), Last = g.Max(m => m.CreatedAt) }).OrderByDescending(g => g.Last).Take(500).ToListAsync(ct);
            var some = trash ? mine.Where(m => m.DeletedAt != null) : live;
            if (item != null) some = some.Where(m => m.ItemId == item);
            if (Colors.Contains(color)) some = some.Where(m => m.Color == color);
            if (Styles.Contains(style)) some = some.Where(m => m.Style == style);
            if (!string.IsNullOrEmpty(via)) some = some.Where(m => m.Via == via);
            if (notes) some = some.Where(m => m.Note != null);
            if (!string.IsNullOrWhiteSpace(q)) { var like = $"%{q.Trim().Replace("%", "").Replace("_", "")}%"; some = some.Where(m => EF.Functions.Like(m.Text!, like) || EF.Functions.Like(m.Note!, like) || EF.Functions.Like(m.Book, like) || EF.Functions.Like(m.Chapter!, like)); }
            var total = await some.CountAsync(ct);
            var sorted = order switch { "oldest" => some.OrderBy(m => m.CreatedAt), "book" => some.OrderBy(m => m.Book).ThenBy(m => m.ItemId).ThenBy(m => m.Percent), _ => some.OrderByDescending(m => m.CreatedAt) };
            var page = await sorted.ThenBy(m => m.Id).Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 500)).ToListAsync(ct);
            var ids = page.Select(m => m.ItemId).Concat(books.Take(60).Select(b => b.ItemId)).Distinct().ToList();
            var covers = await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).Select(i => new { i.Id, i.CoverKey, i.Format }).ToDictionaryAsync(i => i.Id, ct);
            var names = await db.Marks.AsNoTracking().Where(m => m.UserId == uid && ids.Contains(m.ItemId)).GroupBy(m => m.ItemId).Select(g => new { g.Key, Book = g.Max(m => m.Book) }).ToDictionaryAsync(g => g.Key, g => g.Book, ct);
            return Results.Ok(new
            {
                total, trash = await mine.CountAsync(m => m.DeletedAt != null, ct), colors = counts, vias,
                books = books.Select(b => new { b.ItemId, name = names.GetValueOrDefault(b.ItemId), b.Count, cover = covers.GetValueOrDefault(b.ItemId)?.CoverKey }),
                marks = page.Select(m => new { mark = Dto(m), cover = covers.GetValueOrDefault(m.ItemId)?.CoverKey, here = covers.ContainsKey(m.ItemId), format = covers.GetValueOrDefault(m.ItemId)?.Format }),
            });
        });
        me.MapPut("/{id:int}", async (int id, MarkInput input, HttpContext ctx, AppDb db, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await db.Marks.FirstOrDefaultAsync(m => m.Id == id && m.UserId == uid, ct) is not { } m) return Results.NotFound();
            Change(m, input); await db.SaveChangesAsync(ct);
            return Results.Ok(Dto(m));
        });
        me.MapDelete("/{id:int}", async (int id, HttpContext ctx, AppDb db, CancellationToken ct, bool forever = false) =>
        {
            var uid = ctx.User.UserId(); var one = db.Marks.Where(m => m.Id == id && m.UserId == uid); var now = DateTime.UtcNow;
            var n = forever ? await one.ExecuteDeleteAsync(ct) : await one.ExecuteUpdateAsync(s => s.SetProperty(m => m.DeletedAt, now).SetProperty(m => m.UpdatedAt, now), ct);
            return n == 0 ? Results.NotFound() : Results.NoContent();
        });
        me.MapPost("/many", async (ManyMarks input, HttpContext ctx, AppDb db, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId(); var now = DateTime.UtcNow; var n = 0;
            foreach (var ids in (input.Ids ?? []).Distinct().Take(Most).Chunk(500))
            {
                var some = db.Marks.Where(m => m.UserId == uid && ids.Contains(m.Id));
                n += input.Do switch
                {
                    "color" when Colors.Contains(input.Color) => await some.ExecuteUpdateAsync(s => s.SetProperty(m => m.Color, input.Color).SetProperty(m => m.UpdatedAt, now), ct),
                    "style" when Styles.Contains(input.Style) => await some.ExecuteUpdateAsync(s => s.SetProperty(m => m.Style, input.Style).SetProperty(m => m.UpdatedAt, now), ct),
                    "delete" => await some.ExecuteUpdateAsync(s => s.SetProperty(m => m.DeletedAt, now).SetProperty(m => m.UpdatedAt, now), ct),
                    "restore" => await some.ExecuteUpdateAsync(s => s.SetProperty(m => m.DeletedAt, (DateTime?)null).SetProperty(m => m.UpdatedAt, now), ct),
                    "erase" => await some.Where(m => m.DeletedAt != null).ExecuteDeleteAsync(ct),
                    _ => 0,
                };
            }
            return Results.Ok(new { count = n });
        });
        me.MapGet("/export", async (HttpContext ctx, AppDb db, UserService users, CancellationToken ct, string format = "md", int? item = null) =>
        {
            var mine = (await VisibleAsync(db, users, ctx.User.UserId(), ct)).Where(m => m.DeletedAt == null && (item == null || m.ItemId == item));
            var all = await mine.OrderBy(m => m.Book).ThenBy(m => m.ItemId).ThenBy(m => m.Percent).ToListAsync(ct);
            var ids = all.Select(m => m.ItemId).Distinct().ToList();
            var makers = await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).Select(i => new { i.Id, Maker = i.Authors ?? i.Series!.Authors }).ToDictionaryAsync(i => i.Id, i => i.Maker, ct);
            string? Maker(Mark m) => makers.GetValueOrDefault(m.ItemId);
            var (text, mime, ext) = format switch
            {
                "csv" => (Csv(all, Maker), "text/csv", "csv"),
                "json" => (System.Text.Json.JsonSerializer.Serialize(all.Select(m => new MarkLine(m.Book, Maker(m), m.Text, m.Note, m.Chapter, m.Color, m.Style, Math.Round(m.Percent, 4), m.Page + 1, m.CreatedAt, m.ItemId)), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), "application/json", "json"),
                _ => (Markdown(all, Maker), "text/markdown", "md"),
            };
            return Results.File(Encoding.UTF8.GetPreamble().Take(ext == "csv" ? 3 : 0).Concat(Encoding.UTF8.GetBytes(text)).ToArray(), mime + "; charset=utf-8", $"marks.{ext}");
        });
        // The lines of a file, matched with the books by the page: this only says which book each title could be.
        me.MapPost("/import", async (List<MarkLine> lines, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId(); var libs = users.AllowedLibraryIds(uid);
            if (lines.Count > 5000) return Results.BadRequest(new { error = "5000 lignes au plus à la fois." });
            var books = await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => libs.Contains(i.LibraryId) && i.Series!.Library!.Kind != LibraryKind.Podcast).For(users.SeesAdult(uid)).ToListAsync(ct);
            var byName = books.ToLookup(i => Plain(Journal.Of(i, uid).Title)); var byTitle = books.ToLookup(i => Plain(i.Title ?? i.Series!.Name));
            var have = (await db.Marks.AsNoTracking().Where(m => m.UserId == uid).Select(m => new { m.ItemId, m.Text, m.Note, m.Page }).ToListAsync(ct)).Select(m => (m.ItemId, Plain(m.Text), Plain(m.Note), m.Page)).ToHashSet();
            int added = 0, known = 0; var lost = new Dictionary<string, int>();
            foreach (var l in lines)
            {
                if (string.IsNullOrWhiteSpace(l.Text) && string.IsNullOrWhiteSpace(l.Note)) continue;
                var name = Plain(l.Title); var by = Plain(l.Author);
                var found = l.ItemId is { } id && books.FirstOrDefault(b => b.Id == id) is { } b0 && (name.Length == 0 || Plain(Journal.Of(b0, uid).Title) == name) ? b0
                    : byName[name].Concat(byTitle[name]).OrderByDescending(b => by.Length > 0 && Plain(b.Authors ?? b.Series!.Authors).Contains(by)).ThenByDescending(b => b.Format == ItemFormat.Epub).FirstOrDefault();
                if (found == null || name.Length == 0 && l.ItemId == null) { var t = l.Title?.Trim() is { Length: > 0 } x ? x[..Math.Min(x.Length, 200)] : "?"; lost[t] = lost.GetValueOrDefault(t) + 1; continue; }
                var page = l.Page is > 0 ? l.Page - 1 : null;
                if (!have.Add((found.Id, Plain(l.Text), Plain(l.Note), page))) { known++; continue; }
                var m = new Mark { UserId = uid, ItemId = found.Id, SeriesId = found.SeriesId, Book = Journal.Of(found, uid).Title, Via = "file", CreatedAt = l.CreatedAt?.ToUniversalTime() is { } c && c < DateTime.UtcNow && c.Year > 1970 ? c : DateTime.UtcNow };
                Change(m, new MarkInput(Page: found.PageCount > 0 ? page : null, Percent: l.Percent, Chapter: l.Chapter, Text: l.Text, Note: l.Note, Color: l.Color, Style: l.Style));
                db.Marks.Add(m); added++;
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { added, known, lost = lost.OrderByDescending(x => x.Value).Select(x => new { title = x.Key, count = x.Value }) });
        });
    }

    internal static void Change(Mark m, MarkInput x)
    {
        if (x.Cfi != null) m.Cfi = Cut(x.Cfi, 4000);
        if (x.Pointer != null) { m.Pointer = Cut(x.Pointer, 2000); m.PointerEnd = Cut(x.PointerEnd, 2000); }
        if (x.Page is { } p) m.Page = Math.Clamp(p, 0, 1_000_000);
        if (x.Boxes != null) m.Boxes = Cut(x.Boxes, 8000);
        if (x.Position is { } s) m.Position = Math.Max(0, s);
        if (x.Percent is { } n) m.Percent = Math.Clamp(n, 0, 1);
        if (x.Chapter != null) m.Chapter = Cut(x.Chapter, 300);
        if (x.Text != null) m.Text = Cut(x.Text, 10_000);
        if (x.Note != null) m.Note = Cut(x.Note, 10_000);
        if (Colors.Contains(x.Color)) m.Color = x.Color!;
        if (Styles.Contains(x.Style)) m.Style = x.Style!;
        m.UpdatedAt = DateTime.UtcNow;
    }

    private static string? Cut(string? s, int max) => s?.Trim() is { Length: > 0 } t ? t.Length > max ? t[..max] : t : null;
    private static string Plain(string? s) => s == null ? "" : new string([.. s.Normalize(NormalizationForm.FormD).Where(c => char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(char.ToLowerInvariant)]);

    /// <summary>The marks of a person, without those in books that are closed to them now. Those of books that left the library stay.</summary>
    private static async Task<IQueryable<Mark>> VisibleAsync(AppDb db, UserService users, int uid, CancellationToken ct)
    {
        var libs = users.AllowedLibraryIds(uid); var adult = users.SeesAdult(uid);
        var open = db.Items.Where(i => libs.Contains(i.LibraryId)).For(adult); var closed = await db.Items.AsNoTracking().Where(i => db.Marks.Any(m => m.UserId == uid && m.ItemId == i.Id) && !open.Any(o => o.Id == i.Id)).Select(i => i.Id).ToListAsync(ct);
        return db.Marks.AsNoTracking().Where(m => m.UserId == uid && !closed.Contains(m.ItemId));
    }

    private static async Task<Item?> OpenAsync(AppDb db, UserService users, int uid, int id, CancellationToken ct)
    {
        var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(x => x!.Library).For(users.SeesAdult(uid)).FirstOrDefaultAsync(x => x.Id == id, ct);
        return i != null && users.CanOpen(uid, i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult) ? i : null;
    }

    internal static MarkDto Dto(Mark m) => new(m.Id, m.ItemId, m.SeriesId, m.Book, m.Cfi, m.Pointer, m.Page, m.Boxes, m.Position, m.Percent, m.Chapter, m.Text, m.Note, m.Color, m.Style, m.Via, m.CreatedAt, m.UpdatedAt, m.DeletedAt, m.PointerEnd);

    private static string Markdown(List<Mark> all, Func<Mark, string?> maker)
    {
        var b = new StringBuilder(); int? book = null; string? chapter = null;
        foreach (var m in all)
        {
            if (m.ItemId != book) { b.Append(book == null ? "" : "\n").Append("# ").Append(m.Book).Append("\n\n"); if (maker(m) is { } by) b.Append('*').Append(by).Append("*\n\n"); book = m.ItemId; chapter = null; }
            if (m.Chapter != null && m.Chapter != chapter) { b.Append("## ").Append(m.Chapter).Append("\n\n"); chapter = m.Chapter; }
            if (m.Text != null) b.Append("> ").Append(m.Text.ReplaceLineEndings("\n> ")).Append("\n\n");
            if (m.Note != null) b.Append(m.Note.ReplaceLineEndings("\n")).Append("\n\n");
        }
        return b.ToString();
    }

    /// <summary>A cell that begins like a formula is written as words: a spreadsheet would run it.</summary>
    private static string Cell(string? s) => s == null ? "" : $"\"{(s.Length > 0 && s[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" : "")}{s.Replace("\"", "\"\"")}\"";
    private static string Csv(List<Mark> all, Func<Mark, string?> maker) => "title,author,chapter,text,note,color,style,percent,page,createdAt\r\n" + string.Concat(all.Select(m =>
        string.Join(',', Cell(m.Book), Cell(maker(m)), Cell(m.Chapter), Cell(m.Text), Cell(m.Note), m.Color, m.Style, m.Percent.ToString("0.####", CultureInfo.InvariantCulture), m.Page + 1, m.CreatedAt.ToString("s", CultureInfo.InvariantCulture) + "Z") + "\r\n"));
}
