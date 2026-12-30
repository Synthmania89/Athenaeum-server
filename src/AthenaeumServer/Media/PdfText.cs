using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AthenaeumServer.Data;

namespace AthenaeumServer.Media;

/// <summary>A line of a page and where it is on it, from 0 to 1.</summary>
public record PdfLine(string Text, double X, double Y, double W, double H);
public record PdfHit(int Page, string Before, string Match, string After, List<double[]> Boxes);
public record PdfChapter(string Title, int Page, int Depth);

/// <summary>
/// What a PDF says, and not only what it looks like: its words with their places, its table of contents. Straight from PDFium, which the pages are
/// drawn with too. Everything here is called with the gate of <see cref="PdfService"/> closed behind it: PDFium does one thing at a time.
/// </summary>
internal static class Pdfium
{
    private const string Lib = "pdfium";
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetBlock(IntPtr param, CULong position, IntPtr buffer, CULong size);
    [StructLayout(LayoutKind.Sequential)] private struct FileAccessBlock { public CULong Length; public IntPtr Read; public IntPtr Param; }

    [DllImport(Lib)] private static extern IntPtr FPDF_LoadCustomDocument(IntPtr access, [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);
    [DllImport(Lib)] private static extern void FPDF_CloseDocument(IntPtr doc);
    [DllImport(Lib)] private static extern CULong FPDF_GetLastError();
    [DllImport(Lib)] private static extern int FPDF_GetPageCount(IntPtr doc);
    [DllImport(Lib)] private static extern IntPtr FPDF_LoadPage(IntPtr doc, int index);
    [DllImport(Lib)] private static extern void FPDF_ClosePage(IntPtr page);
    [DllImport(Lib)] private static extern int FPDF_PageToDevice(IntPtr page, int x, int y, int w, int h, int rotate, double px, double py, out int dx, out int dy);
    [DllImport(Lib)] private static extern IntPtr FPDFText_LoadPage(IntPtr page);
    [DllImport(Lib)] private static extern void FPDFText_ClosePage(IntPtr text);
    [DllImport(Lib)] private static extern int FPDFText_CountChars(IntPtr text);
    [DllImport(Lib)] private static extern uint FPDFText_GetUnicode(IntPtr text, int index);
    [DllImport(Lib)] private static extern int FPDFText_GetCharBox(IntPtr text, int index, out double left, out double right, out double bottom, out double top);
    [DllImport(Lib)] private static extern IntPtr FPDFBookmark_GetFirstChild(IntPtr doc, IntPtr mark);
    [DllImport(Lib)] private static extern IntPtr FPDFBookmark_GetNextSibling(IntPtr doc, IntPtr mark);
    [DllImport(Lib)] private static extern CULong FPDFBookmark_GetTitle(IntPtr mark, byte[]? buffer, CULong length);
    [DllImport(Lib)] private static extern IntPtr FPDFBookmark_GetDest(IntPtr doc, IntPtr mark);
    [DllImport(Lib)] private static extern IntPtr FPDFBookmark_GetAction(IntPtr mark);
    [DllImport(Lib)] private static extern IntPtr FPDFAction_GetDest(IntPtr doc, IntPtr action);
    [DllImport(Lib)] private static extern int FPDFDest_GetDestPageIndex(IntPtr doc, IntPtr dest);

    /// <summary>A file that is open. It is read as it is asked for: a scan of two hundred megabytes is not taken into memory for one line.</summary>
    internal sealed class Doc : IDisposable
    {
        private readonly FileStream _file;
        private readonly GetBlock _read;
        private readonly IntPtr _doc;
        /// <summary>4: it wants a password.</summary>
        public int Error { get; }
        public bool Ok => _doc != IntPtr.Zero;
        public int Pages { get; }

        public Doc(string path, string? password)
        {
            _ = Docnet.Core.DocLib.Instance;
            _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            _read = (_, position, buffer, size) =>
            {
                try
                {
                    var n = checked((int)size.Value);
                    if (_buffer.Length < n) _buffer = new byte[n];
                    _file.Position = (long)position.Value;
                    if (_file.ReadAtLeast(_buffer.AsSpan(0, n), n, false) != n) return 0;
                    Marshal.Copy(_buffer, 0, buffer, n); return 1;
                }
                catch { return 0; }
            };
            var access = new FileAccessBlock { Length = new CULong(checked((nuint)_file.Length)), Read = Marshal.GetFunctionPointerForDelegate(_read) };
            _access = Marshal.AllocHGlobal(Marshal.SizeOf<FileAccessBlock>()); Marshal.StructureToPtr(access, _access, false);
            _doc = FPDF_LoadCustomDocument(_access, password);
            if (_doc == IntPtr.Zero) Error = (int)FPDF_GetLastError().Value; else Pages = FPDF_GetPageCount(_doc);
        }
        /// <summary>PDFium keeps the address of this block as long as the document is open.</summary>
        private readonly IntPtr _access;
        private byte[] _buffer = new byte[1 << 16];

        public void Dispose()
        {
            if (_doc != IntPtr.Zero) FPDF_CloseDocument(_doc);
            Marshal.FreeHGlobal(_access);
            _file.Dispose(); GC.KeepAlive(_read);
        }

        internal readonly record struct Letter(char C, double X, double Y, double R, double B);

        /// <summary>The letters of a page in the order they are read, a new line where there is one.</summary>
        public List<Letter> Letters(int index)
        {
            List<Letter> all = [];
            if (!Ok || index < 0 || index >= Pages) return all;
            var page = FPDF_LoadPage(_doc, index); if (page == IntPtr.Zero) return all;
            var text = FPDFText_LoadPage(page);
            try
            {
                if (text == IntPtr.Zero) return all;
                var count = Math.Min(FPDFText_CountChars(text), 60_000);
                const int whole = 100_000;
                for (var i = 0; i < count; i++)
                {
                    var u = FPDFText_GetUnicode(text, i);
                    if (u is 0 or 0xFFFE or 0xFFFF or 2) continue;
                    if (u is '\r' or '\n') { if (all.Count > 0 && all[^1].C != '\n') all.Add(new('\n', 0, 0, 0, 0)); continue; }
                    double x = 0, y = 0, r = 0, b = 0;
                    if (FPDFText_GetCharBox(text, i, out var left, out var right, out var bottom, out var top) != 0)
                    {
                        // The page as it is seen: turned, or cut at its edges.
                        FPDF_PageToDevice(page, 0, 0, whole, whole, 0, left, top, out var ax, out var ay);
                        FPDF_PageToDevice(page, 0, 0, whole, whole, 0, right, bottom, out var bx, out var by);
                        (x, r) = (Math.Min(ax, bx) / (double)whole, Math.Max(ax, bx) / (double)whole); (y, b) = (Math.Min(ay, by) / (double)whole, Math.Max(ay, by) / (double)whole);
                    }
                    foreach (var c in u <= 0xFFFF && !char.IsSurrogate((char)u) ? ((char)(u is 0xA0 or '\t' ? ' ' : u)).ToString() : u is > 0xFFFF and <= 0x10FFFF ? char.ConvertFromUtf32((int)u) : "") all.Add(new(c, x, y, r, b));
                }
            }
            finally { if (text != IntPtr.Zero) FPDFText_ClosePage(text); FPDF_ClosePage(page); }
            return all;
        }

        public List<PdfChapter> Outline()
        {
            List<PdfChapter> all = [];
            if (!Ok) return all;
            HashSet<IntPtr> seen = [];
            void Walk(IntPtr parent, int depth)
            {
                // A table that leads back to itself would never end.
                for (var m = FPDFBookmark_GetFirstChild(_doc, parent); m != IntPtr.Zero && all.Count < 3000 && seen.Add(m); m = FPDFBookmark_GetNextSibling(_doc, m))
                {
                    var length = (int)FPDFBookmark_GetTitle(m, null, new CULong(0)).Value;
                    var title = "";
                    if (length is > 2 and < 20_000) { var b = new byte[length]; FPDFBookmark_GetTitle(m, b, new CULong((nuint)length)); title = Encoding.Unicode.GetString(b, 0, length - 2).Trim('\0', ' ', '\r', '\n'); }
                    var dest = FPDFBookmark_GetDest(_doc, m);
                    if (dest == IntPtr.Zero && FPDFBookmark_GetAction(m) is var act && act != IntPtr.Zero) dest = FPDFAction_GetDest(_doc, act);
                    var page = dest == IntPtr.Zero ? -1 : FPDFDest_GetDestPageIndex(_doc, dest);
                    if (title.Length > 0 && page >= 0) all.Add(new(title.Length > 300 ? title[..300] : title, page, depth));
                    if (depth < 8) Walk(m, depth + 1);
                }
            }
            Walk(IntPtr.Zero, 0);
            return all;
        }
    }
}

/// <summary>The passwords of the PDF that have one, so that whoever may open the book reads it like the others. Written down with the secret of this server.</summary>
public class PdfKeys(AppOptions options)
{
    private readonly string _file = Path.Combine(options.DataDir, "pdf-keys.json");
    private readonly Lock _lock = new();
    private Dictionary<string, string>? _all;
    private byte[] Secret => SHA256.HashData(Encoding.UTF8.GetBytes("pdf-keys:" + options.TokenSecret));
    private Dictionary<string, string> All { get { try { return _all ??= File.Exists(_file) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_file)) ?? [] : []; } catch (Exception ex) when (ex is IOException or JsonException) { return _all = []; } } }

    public string? Of(string path)
    {
        lock (_lock)
        {
            if (!All.TryGetValue(path, out var kept)) return null;
            try
            {
                var b = Convert.FromBase64String(kept); var plain = new byte[b.Length - 28];
                using var aes = new AesGcm(Secret, 16); aes.Decrypt(b.AsSpan(0, 12), b.AsSpan(28), b.AsSpan(12, 16), plain);
                return Encoding.UTF8.GetString(plain);
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException or OverflowException) { return null; }
        }
    }

    public void Keep(string path, string password)
    {
        var plain = Encoding.UTF8.GetBytes(password); var b = new byte[28 + plain.Length];
        RandomNumberGenerator.Fill(b.AsSpan(0, 12));
        using (var aes = new AesGcm(Secret, 16)) aes.Encrypt(b.AsSpan(0, 12), plain, b.AsSpan(28), b.AsSpan(12, 16));
        lock (_lock)
        {
            All[path] = Convert.ToBase64String(b);
            var tmp = _file + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(All)); if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite); File.Move(tmp, _file, true);
        }
    }
}

public static class PdfWords
{
    /// <summary>Without accents nor capitals, letter for letter.</summary>
    internal static char Plain(char c)
    {
        if (c < 128) return char.ToLowerInvariant(c);
        if (c == '’') return '\'';
        var d = c.ToString().Normalize(NormalizationForm.FormD);
        return char.ToLowerInvariant(d.Length > 1 && CharUnicodeInfo.GetUnicodeCategory(d[1]) == UnicodeCategory.NonSpacingMark ? d[0] : c);
    }

    internal static List<PdfLine> Lines(List<Pdfium.Doc.Letter> letters)
    {
        List<PdfLine> lines = []; var b = new StringBuilder(); double x = 1, y = 1, r = 0, bottom = 0, last = 0;
        void End()
        {
            var t = b.ToString().TrimEnd(); b.Clear();
            if (t.Trim().Length > 0 && r > x) lines.Add(new(t, R(x), R(y), R(r - x), R(bottom - y)));
            (x, y, r, bottom) = (1, 1, 0, 0);
        }
        foreach (var l in letters)
        {
            if (l.C == '\n') { End(); continue; }
            var real = l.R > l.X && l.B > l.Y;
            // A wide gap: another column, or the page number at the end of a line of dots.
            if (real && r > 0 && b.Length > 0 && (l.X - last > .04 || l.X < last - .02 && l.Y > bottom)) End();
            b.Append(l.C);
            if (!real) continue;
            x = Math.Min(x, l.X); y = Math.Min(y, l.Y); r = Math.Max(r, l.R); bottom = Math.Max(bottom, l.B); last = l.R;
        }
        End();
        return lines;
    }

    private static double R(double v) => Math.Round(v, 5);

    internal static List<PdfHit> Find(int page, List<Pdfium.Doc.Letter> letters, string words, int most)
    {
        // A new line counts as a space, and a word that is cut at the end of a line is whole again.
        List<int> at = []; var b = new StringBuilder();
        for (var i = 0; i < letters.Count; i++)
        {
            var c = letters[i].C;
            if (c == '\n') { if (b.Length > 0 && b[^1] == '-' && i + 1 < letters.Count && char.IsLower(letters[i + 1].C)) { b.Length--; at.RemoveAt(at.Count - 1); continue; } c = ' '; }
            if (c == ' ' && b.Length > 0 && b[^1] == ' ') continue;
            b.Append(Plain(c)); at.Add(i);
        }
        var text = b.ToString(); List<PdfHit> hits = [];
        string Said(int from, int to) => string.Concat(at.Skip(from).Take(Math.Max(0, to - from)).Select(i => letters[i].C == '\n' ? ' ' : letters[i].C));
        for (var n = text.IndexOf(words, StringComparison.Ordinal); n >= 0 && hits.Count < most; n = text.IndexOf(words, n + words.Length, StringComparison.Ordinal))
        {
            List<double[]> boxes = [];
            foreach (var i in at.Skip(n).Take(words.Length))
            {
                var l = letters[i]; if (l.R <= l.X || l.B <= l.Y) continue;
                // One rectangle for each line that the words are on.
                if (boxes.Count > 0 && boxes[^1] is var q && Math.Abs(q[1] + q[3] / 2 - (l.Y + l.B) / 2) < Math.Max(q[3], l.B - l.Y) * .6)
                { var (r, bottom) = (Math.Max(q[0] + q[2], l.R), Math.Max(q[1] + q[3], l.B)); q[0] = Math.Min(q[0], l.X); q[1] = Math.Min(q[1], l.Y); q[2] = r - q[0]; q[3] = bottom - q[1]; }
                else boxes.Add([l.X, l.Y, l.R - l.X, l.B - l.Y]);
            }
            hits.Add(new(page, (n > 46 ? "…" : "") + Said(Math.Max(0, n - 46), n), Said(n, n + words.Length), Said(n + words.Length, n + words.Length + 70) + "…", boxes.Select(q => q.Select(R).ToArray()).ToList()));
        }
        return hits;
    }

    /// <summary>What somebody looks for, as the text of a page is looked through.</summary>
    internal static string Words(string q) => string.Join(' ', new string([.. q.Select(Plain)]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
