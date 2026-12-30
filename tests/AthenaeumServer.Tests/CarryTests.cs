using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Athenaeum.Import;
using Athenaeum.Kobo;
using Athenaeum.Links;
using Athenaeum.Plugins;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>What goes between this server and other places: a notice that only one browser can read, a book for a Kobo, and a reading that comes from elsewhere.</summary>
public class CarryTests
{
    [Fact]
    public async Task A_notice_is_read_by_the_browser_that_it_is_for()
    {
        using var them = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256); var pub = Browser.Public(them.ExportParameters(false)); var auth = RandomNumberGenerator.GetBytes(16); using var mine = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        const string Text = """{"title":"Nouveau : été à Québec","body":"漫画","link":"/item/3"}"""; using var letter = Browser.Letter("https://push.example.com/send/abc", Browser.B64(pub), Browser.B64(auth), Text, mine, "https://books.example.com");
        // RFC 8291, from the side of the browser.
        var raw = await letter.Content!.ReadAsByteArrayAsync(); var salt = raw[..16]; Assert.Equal(4096u, BinaryPrimitives.ReadUInt32BigEndian(raw.AsSpan(16, 4))); Assert.Equal(65, raw[20]); var theirs = raw[21..86]; var shut = raw[86..];
        using var sender = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = theirs[1..33], Y = theirs[33..65] } }); var shared = them.DeriveRawSecretAgreement(sender.PublicKey);
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, auth, [.. "WebPush: info\0"u8, .. pub, .. theirs]); var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, "Content-Encoding: aes128gcm\0"u8.ToArray()); var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, "Content-Encoding: nonce\0"u8.ToArray());
        var open = new byte[shut.Length - 16]; using (var aes = new AesGcm(key, 16)) aes.Decrypt(nonce, shut[..^16], shut[^16..], open); Assert.Equal(2, open[^1]); Assert.Equal(Text, Encoding.UTF8.GetString(open[..^1]));
        // Signed for that service, and by the key that the browser was given.
        var vapid = letter.Headers.GetValues("Authorization").Single(); var t = vapid.Split("t=")[1].Split(',')[0].Split('.'); Assert.True(mine.VerifyData(Encoding.ASCII.GetBytes($"{t[0]}.{t[1]}"), Browser.Bytes(t[2]), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        Assert.Equal("https://push.example.com", (string)JsonNode.Parse(Browser.Bytes(t[1]))!["aud"]!); Assert.EndsWith("k=" + Browser.B64(Browser.Public(mine.ExportParameters(false))), vapid);
        Assert.Throws<FormatException>(() => Browser.Letter("https://push.example.com/x", Browser.B64([1, 2]), Browser.B64(auth), Text, mine, "x"));
    }

    [Fact]
    public void A_book_for_a_Kobo_has_the_same_words_and_its_places_come_back()
    {
        var dir = Directory.CreateTempSubdirectory("athenaeum-kobo-").FullName; var (from, to) = (Path.Combine(dir, "a.epub"), Path.Combine(dir, "a.kepub.epub"));
        using (var zip = ZipFile.Open(from, ZipArchiveMode.Create))
        {
            void Add(string n, string t) { using var w = new StreamWriter(zip.CreateEntry(n).Open()); w.Write(t); }
            Add("mimetype", "application/epub+zip"); Add("META-INF/container.xml", """<container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="b.opf" media-type="application/oebps-package+xml"/></rootfiles></container>""");
            Add("b.opf", """<package xmlns="http://www.idpf.org/2007/opf" version="3.0"><metadata/><manifest><item id="a" href="a.xhtml" media-type="application/xhtml+xml"/><item id="b" href="b.xhtml" media-type="application/xhtml+xml"/></manifest><spine><itemref idref="a"/><itemref idref="b"/></spine></package>""");
            foreach (var n in "ab") Add($"{n}.xhtml", $"<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>{n}</title></head><body><h1>Part {n}</h1>{string.Concat(Enumerable.Range(0, 20).Select(k => $"<p>First sentence {k}. Second one, <b>with weight</b>! “A third?” he said.</p>"))}</body></html>");
        }
        Kepub.Make(from, to); using var a = ZipFile.OpenRead(from); using var b = ZipFile.OpenRead(to); var (pa, pb) = (Kepub.Parts(a), Kepub.Parts(b)); Assert.Equal(pa.Count, pb.Count); Assert.Equal("mimetype", b.Entries[0].FullName); Assert.Equal(b.Entries[0].Length, b.Entries[0].CompressedLength);
        static string Words(System.Xml.Linq.XDocument? x) => string.Join(' ', x!.Root!.Elements().First(e => e.Name.LocalName == "body").Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); for (var n = 0; n < pa.Count; n++) Assert.Equal(Words(pa[n].Page), Words(pb[n].Page));
        var all = Kepub.Spans(pa[1].Page); Assert.True(all.Count > 60); Assert.Equal(all.Count, all.Select(x => x.Id).Distinct().Count());
        foreach (var x in all.Where((x, i) => i % 7 == 0 && x.To - x.From > 5)) { var place = Kepub.Pointer(1, x.Node, x.From + 2); var back = Kepub.Locate(pa, place); Assert.NotNull(back); Assert.Equal((1, x.Id, 2), (back.Value.Part, back.Value.Span.Id, back.Value.Letter)); Assert.Contains($"id=\"{x.Id}\"", pb[1].Page!.ToString()); }
        a.Dispose(); b.Dispose(); Directory.Delete(dir, true);
    }

    private sealed class Here(DeviceBook book) : IDeviceHost
    {
        public List<string> Did { get; } = [];
        public Task<IReadOnlyList<int>> FindAsync(string q, int u, int m, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<DeviceBook>> BooksAsync(IReadOnlyCollection<int> ids, int u, CancellationToken ct) => Task.FromResult<IReadOnlyList<DeviceBook>>(ids.Contains(1) ? [book] : []);
        public Task<int?> FileAsync(string f, long? s, int u, CancellationToken ct) => Task.FromResult<int?>(f == "ford.epub" ? 1 : null);
        public Task<int?> IsbnAsync(string i, int u, CancellationToken ct) => Task.FromResult<int?>(i == "9780141439761" ? 1 : null);
        public Task<IReadOnlyList<int>> ChangedAsync(int u, DateTime s, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> SavePlaceAsync(int u, int i, DevicePlace p, string via, string? d, double? s, CancellationToken ct) { Did.Add($"place {p.Percent:0.00}"); return Task.FromResult(true); }
        public Task<IReadOnlyList<DeviceMark>> MarksAsync(int u, int i, bool gone, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> SaveMarksAsync(int u, int i, IReadOnlyCollection<DeviceMark> m, string v, CancellationToken ct) { Did.Add($"marks {m.Count}"); return Task.FromResult(m.Count); }
        public Task<int> SaveReadingsAsync(int u, int i, IReadOnlyCollection<DeviceReading> r, CancellationToken ct) { Did.Add($"{r.First().State} {r.First().EndedAt:yyyy-MM-dd} {r.First().Rating}"); return Task.FromResult(1); }
        public Task<int> SaveSessionsAsync(int u, int i, IReadOnlyCollection<DeviceSession> s, string v, CancellationToken ct) => throw new NotSupportedException();
        public Task<byte[]?> CoverAsync(int i, int u, int w, int h, bool g, CancellationToken ct) => throw new NotSupportedException();
    }

    [Fact]
    public void A_list_from_another_site_is_read_whatever_is_in_it()
    {
        var all = Sources.List("\ufeffTitle,Author,ISBN13,My Rating,Date Read,Exclusive Shelf,My Review\r\n\"The Ford (The River, #1)\",Leo Marsh,\"=\"\"9780141439761\"\"\",4,2025/06/07,read,\"Lovely, \"\"really\"\"<br/>and long\r\nover two lines\"\r\nInk,Mara Quill,,0,,to-read,\r\n");
        Assert.Equal(2, all.Count); Assert.Equal(("The Ford", "Leo Marsh", "9780141439761", "finished", 4.0), (all[0].Title, all[0].Authors, all[0].Isbn, all[0].State, all[0].Rating)); Assert.Equal(new DateTime(2025, 6, 7), all[0].FinishedAt!.Value.Date); Assert.Equal("Lovely, \"really\"\nand long\r\nover two lines", all[0].Note); Assert.Equal(("want", null), (all[1].State, all[1].Rating));
        var other = Sources.List("Title,Authors,ISBN/UID,Read Status,Star Rating,Dates Read,Review\nInk,Mara Quill,,did-not-finish,2.5,2025/01/02-2025/01/09,\n"); Assert.Equal(("dropped", 2.5), (other[0].State, other[0].Rating)); Assert.Equal(new DateTime(2025, 1, 9), other[0].FinishedAt!.Value.Date);
        Assert.Throws<ImportException>(() => Sources.List("hello")); Assert.Throws<ImportException>(() => Sources.List("a,b\n1,2"));
    }

    [Fact]
    public async Task What_is_here_is_never_made_smaller()
    {
        async Task<(object Look, List<string> Did)> Try(DevicePlace? here, Found there) { var host = new Here(new(1, 1, 1, MediaKind.Book, "The Ford", "epub", "v") { Place = here }); var t = new Trials(host, null!); var look = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(await t.LookAsync(1, [there], default)))!; Assert.Null(await t.WriteAsync(2, new((string)look["id"]!), default)); await t.WriteAsync(1, new((string)look["id"]!), default); return (look, host.Did); }
        var day = new DateTime(2025, 6, 7, 12, 0, 0, DateTimeKind.Utc); var found = new Found("The Ford") { File = "ford.epub", State = "reading", Percent = .4, At = day };
        Assert.Equal(["place 0.40"], (await Try(null, found)).Did); Assert.Equal(["place 0.40"], (await Try(new(.1, false, day), found)).Did); Assert.Empty((await Try(new(.7, false, day.AddDays(-9)) { State = "reading" }, found)).Did);
        Assert.Equal(["finished 2025-06-07 4"], (await Try(new(.7, false, day), new Found("x") { Isbn = "9780141439761", State = "finished", Percent = 1, FinishedAt = day, Rating = 4 })).Did);
    }
}
