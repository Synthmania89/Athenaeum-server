using Athenaeum.Plugins;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AthenaeumServer.Plugins;

/// <summary>The words of a book, and the letter where a person is (<see cref="ITextHost"/>).</summary>
public class TextHost(IDbContextFactory<AppDb> dbf, UserService users, PdfService pdf, IMemoryCache cache, ILogger<TextHost> log) : ITextHost
{
    private sealed record Words(List<HostTextPart> Parts, List<BookText.Part>? Epub, List<int>? Pages);

    public async Task<HostText?> TextAsync(int itemId, int userId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct); var libs = users.AllowedLibraryIds(userId);
        Task<Item?> One(int id) => db.Items.AsNoTracking().Include(i => i.Series).Where(i => libs.Contains(i.LibraryId)).For(users.SeesAdult(userId)).FirstOrDefaultAsync(i => i.Id == id, ct);
        if (await One(itemId) is not { } item) return null; double? heard = null;
        if (item.Format == ItemFormat.Audio)
        {
            // An audiobook has the words of the text that it is linked to. A voice is never exactly where the letters are: a little less is taken as heard.
            var to = await db.ItemLinks.Where(l => l.AudioItemId == itemId).Select(l => (int?)l.BookItemId).FirstOrDefaultAsync(ct); if (to is not { } id || await One(id) is not { } text) return null;
            if (await db.Progress.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId && p.ItemId == itemId, ct) is { } at) heard = at.Finished ? 1 : item.Duration > 0 ? Math.Max(0, at.Position / item.Duration - .025) : 0; item = text;
        }
        if (item.Format is not (ItemFormat.Epub or ItemFormat.Pdf)) return null;
        if (await WordsAsync(item, ct) is not { Parts.Count: > 0 } words) return null;
        var place = await db.Progress.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId && p.ItemId == item.Id, ct); var done = place?.Finished == true || heard >= 1; var last = (words.Parts.Count - 1, words.Parts[^1].Text.Length);
        var here = done ? last : words.Pages != null ? Page(words, place?.Page ?? 0) : BookText.Locate(words.Epub!, place?.Pointer) ?? Share(words.Parts, place?.Percent ?? 0);
        // Listened further than read: that is known too.
        if (!done && heard is { } h && Share(words.Parts, h) is var there && (there.Item1 > here.Item1 || there.Item1 == here.Item1 && there.Item2 > here.Item2)) here = there;
        return new(item.Id, item.Title ?? item.Series!.Name, item.Authors ?? item.Series!.Authors, item.Language ?? item.Series!.Language, item.Signature, words.Parts) { Part = here.Item1, Letter = Math.Clamp(here.Item2, 0, words.Parts[here.Item1].Text.Length), Percent = done ? 1 : Math.Max(place?.Percent ?? 0, heard ?? 0), Finished = done };
    }

    private Task<Words?> WordsAsync(Item item, CancellationToken ct) => cache.GetOrCreateAsync($"words:{item.Id}:{item.Signature}", async e =>
    {
        e.Size = 8; e.SlidingExpiration = TimeSpan.FromMinutes(5);
        try
        {
            if (item.Format == ItemFormat.Epub)
            {
                var parts = await Task.Run(() => EpubService.Problem(item.Path) == null ? BookText.Epub(item.Path) : [], ct); double all = Math.Max(1, parts.Sum(p => (double)p.Text.Length)), at = 0; var list = new List<HostTextPart>();
                foreach (var p in parts) { list.Add(new(p.Title, p.Text, at / all)); at += p.Text.Length; }
                return at > 200 ? new Words(list, parts, null) : null;
            }
            // Some pages at a time: somebody who turns a page meanwhile does not wait for the whole book.
            var pages = new List<string>(); List<PdfChapter> toc = []; var count = 1;
            for (var from = 0; from < Math.Min(count, 5000); from += 25)
            {
                ct.ThrowIfCancellationRequested(); var start = from;
                var some = await pdf.AskAsync(item.Path, d => { if (start == 0) { count = d.Ok ? d.Pages : 0; if (d.Ok) toc = d.Outline(); } return Enumerable.Range(start, Math.Max(0, Math.Min(25, count - start))).Select(n => string.Join('\n', PdfWords.Lines(d.Letters(n)).Select(l => l.Text.Trim()))).ToList(); }); if (some == null) return null; pages.AddRange(some);
            }
            if (pages.Sum(p => p.Length) < 200) return null;
            // By its table of contents, else ten pages at a time.
            var cuts = toc.Where(c => c.Depth == 0 && c.Page >= 0 && c.Page < pages.Count).GroupBy(c => c.Page).ToDictionary(g => g.Key, g => (string?)g.First().Title); if (cuts.Count < 2) cuts = Enumerable.Range(0, (pages.Count + 9) / 10).ToDictionary(n => n * 10, _ => (string?)null); cuts.TryAdd(0, null);
            var starts = cuts.Keys.Order().ToList(); return new Words([.. starts.Select((p, i) => new HostTextPart(cuts[p], string.Join('\n', pages.Skip(p).Take((i + 1 < starts.Count ? starts[i + 1] : pages.Count) - p)), (double)p / pages.Count))], null, [.. Offsets(pages, starts)]);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException or NotSupportedException) { log.LogDebug(ex, "No words in {Path}", item.Path); return null; }
    });

    /// <summary>For each page: how many letters come before it in its part. The part itself is found by counting where the numbers begin again.</summary>
    private static IEnumerable<int> Offsets(List<string> pages, List<int> starts) { var at = 0; for (var n = 0; n < pages.Count; n++) { if (starts.Contains(n)) at = 0; yield return at; at += pages[n].Length + 1; } }
    private static (int, int) Page(Words w, int page) { var pages = w.Pages!; page = Math.Clamp(page, 0, pages.Count - 1); var part = 0; for (var n = 1; n <= page; n++) if (pages[n] == 0) part++; part = Math.Min(part, w.Parts.Count - 1); return (part, Math.Min(pages[page], w.Parts[part].Text.Length)); }

    /// <summary>Only a share of the book is known: the paragraph before it.</summary>
    private static (int, int) Share(List<HostTextPart> parts, double percent)
    {
        double all = parts.Sum(p => (double)p.Text.Length), left = Math.Clamp(percent, 0, 1) * all;
        for (var i = 0; i < parts.Count; i++) { var t = parts[i].Text; if (left <= t.Length) { var n = (int)left; return (i, n >= t.Length ? t.Length : n <= 0 ? 0 : t.LastIndexOf('\n', n - 1) + 1); } left -= t.Length; }
        return (parts.Count - 1, parts[^1].Text.Length);
    }
}
