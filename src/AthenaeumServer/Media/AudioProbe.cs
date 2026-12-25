using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using AthenaeumServer.Data;

namespace AthenaeumServer.Media;

public record AudioTags(double Duration, int Bitrate, string? Title, string? Album, string? Artist, string? AlbumArtist,
    string? Composer, int? Year, string? Genre, string? Comment, int Track, int Disc, byte[]? Picture);

public record ProbedChapter(string Title, double Start, double End);

/// <summary>
/// Audio metadata. TagLib reads tags, duration and embedded art in-process (fast enough for
/// thousands of MP3s). ffprobe, when there is one, is only asked for the chapters of files that this program cannot read itself.
/// </summary>
public class AudioProbe(AppOptions options, ILogger<AudioProbe> log)
{
    public static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".mp3", ".m4a", ".m4b", ".aac", ".flac", ".ogg", ".oga", ".opus", ".wav", ".wma", ".mka", ".mp4" };

    private string? _ffprobe;
    private bool _ffprobeChecked;

    public static string MimeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp3" => "audio/mpeg",
        ".m4a" or ".m4b" or ".mp4" => "audio/mp4",
        ".aac" => "audio/aac",
        ".flac" => "audio/flac",
        ".ogg" or ".oga" => "audio/ogg",
        ".opus" => "audio/ogg",
        ".wav" => "audio/wav",
        ".wma" => "audio/x-ms-wma",
        ".mka" => "audio/x-matroska",
        _ => "application/octet-stream",
    };

    public AudioTags? ReadTags(string path, bool withPicture)
    {
        try
        {
            using var f = TagLib.File.Create(path, TagLib.ReadStyle.Average);
            var t = f.Tag;
            byte[]? pic = null;
            if (withPicture && t.Pictures is { Length: > 0 })
            {
                var front = t.Pictures.FirstOrDefault(p => p.Type == TagLib.PictureType.FrontCover) ?? t.Pictures[0];
                pic = front.Data.Data;
            }
            var duration = f.Properties?.Duration.TotalSeconds ?? 0;
            var bitrate = f.Properties?.AudioBitrate ?? 0;
            // TagLib misreads LAME "Info" headers (32 kbps CBR, common for audiobooks) and reports ~half the length.
            if (path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) && Mp3Duration(path) is { } exact)
            {
                if (exact.Bitrate > 0) bitrate = exact.Bitrate;
                duration = exact.Seconds;
            }
            return new AudioTags(
                duration,
                bitrate,
                Blank(t.Title), Blank(t.Album), Blank(t.FirstPerformer), Blank(t.FirstAlbumArtist), Blank(t.FirstComposer),
                t.Year > 0 ? (int)t.Year : null, Blank(t.FirstGenre), Blank(t.Comment ?? t.Description),
                (int)t.Track, (int)t.Disc, pic);
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "No tags for {Path}", path);
            return null;
        }
    }

    private static readonly int[][] Mp3Bitrates =
    [
        [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320],   // MPEG-1 layer III
        [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160],        // MPEG-2/2.5 layer III
    ];
    private static readonly int[][] Mp3Rates = [[44100, 48000, 32000], [22050, 24000, 16000], [11025, 12000, 8000]];

    /// <summary>
    /// Exact MP3 length from the first frame: Xing/Info or VBRI frame count when present, otherwise
    /// CBR size / bitrate. Reads a few KB only.
    /// </summary>
    public static (double Seconds, int Bitrate)? Mp3Duration(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096);
            var head = new byte[10];
            long start = 0;
            if (fs.Read(head, 0, 10) == 10 && head[0] == 'I' && head[1] == 'D' && head[2] == '3')
                start = 10 + ((head[6] & 0x7F) << 21 | (head[7] & 0x7F) << 14 | (head[8] & 0x7F) << 7 | (head[9] & 0x7F)) + ((head[5] & 0x10) != 0 ? 10 : 0);
            fs.Position = start;
            var buf = new byte[16384];
            var n = fs.Read(buf, 0, buf.Length);
            for (var i = 0; i + 4 < n; i++)
            {
                if (buf[i] != 0xFF || (buf[i + 1] & 0xE0) != 0xE0) continue;
                var ver = (buf[i + 1] >> 3) & 3;          // 3 = MPEG1, 2 = MPEG2, 0 = MPEG2.5
                var layer = (buf[i + 1] >> 1) & 3;        // 1 = layer III
                var brIdx = buf[i + 2] >> 4;
                var srIdx = (buf[i + 2] >> 2) & 3;
                if (ver == 1 || layer != 1 || brIdx is 0 or 15 || srIdx == 3) continue;
                var mpeg1 = ver == 3;
                var sampleRate = Mp3Rates[ver == 3 ? 0 : ver == 2 ? 1 : 2][srIdx];
                var bitrate = Mp3Bitrates[mpeg1 ? 0 : 1][brIdx];
                var mono = (buf[i + 3] >> 6) == 3;
                var spf = mpeg1 ? 1152 : 576;
                var side = mpeg1 ? (mono ? 17 : 32) : (mono ? 9 : 17);
                var x = i + 4 + side;
                if (x + 12 < n && (Tag(buf, x, "Xing") || Tag(buf, x, "Info")) && (buf[x + 7] & 1) != 0)
                {
                    var frames = BigEndian(buf, x + 8);
                    if (frames > 0)
                    {
                        var secs = frames * (double)spf / sampleRate;
                        var audioBytes = (buf[x + 7] & 2) != 0 ? BigEndian(buf, x + 12) : fs.Length - start - i;
                        return (secs, (int)Math.Round(audioBytes * 8 / secs / 1000));
                    }
                }
                var v = i + 4 + 32;
                if (v + 18 < n && Tag(buf, v, "VBRI"))
                {
                    var frames = BigEndian(buf, v + 14);
                    if (frames > 0) return (frames * (double)spf / sampleRate, bitrate);
                }
                var tail = fs.Length >= 128 ? 128 : 0;   // assume an ID3v1 tag at the end; a 128 byte error is negligible
                var cbrBytes = fs.Length - start - i - tail;
                return cbrBytes > 0 ? (cbrBytes * 8.0 / (bitrate * 1000), bitrate) : null;
            }
        }
        catch (IOException) { }
        return null;

        static bool Tag(byte[] b, int o, string t) => b[o] == t[0] && b[o + 1] == t[1] && b[o + 2] == t[2] && b[o + 3] == t[3];
        static long BigEndian(byte[] b, int o) => (long)b[o] << 24 | (long)b[o + 1] << 16 | (long)b[o + 2] << 8 | b[o + 3];
    }

    public string? FfprobePath
    {
        get
        {
            if (_ffprobeChecked) return _ffprobe;
            _ffprobeChecked = true;
            if (!string.IsNullOrWhiteSpace(options.FfprobePath) && File.Exists(options.FfprobePath)) return _ffprobe = options.FfprobePath;
            var exe = OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe";
            var local = Path.Combine(AppContext.BaseDirectory, "tools", exe);
            if (File.Exists(local)) return _ffprobe = local;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                try { var p = Path.Combine(dir, exe); if (File.Exists(p)) return _ffprobe = p; } catch { }
            }
            return null;
        }
    }

    /// <summary>Chapter markers embedded in an M4B/M4A/MKA file. Empty when there are none.</summary>
    public List<ProbedChapter> ReadChapters(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is ".m4b" or ".m4a" or ".mp4")
            try { if (Mp4Chapters.Read(path) is { } own) return own; }
            catch (Exception ex) { log.LogDebug(ex, "Chapters of {Path}", path); }
        var ffprobe = FfprobePath;
        if (ffprobe == null) return [];
        try
        {
            var psi = new ProcessStartInfo(ffprobe)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            };
            foreach (var a in new[] { "-v", "quiet", "-print_format", "json", "-show_chapters", path }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            var json = p.StandardOutput.ReadToEnd();
            p.WaitForExit(30_000);
            using var doc = JsonDocument.Parse(json);
            var list = new List<ProbedChapter>();
            if (!doc.RootElement.TryGetProperty("chapters", out var chapters)) return list;
            var i = 0;
            foreach (var c in chapters.EnumerateArray())
            {
                i++;
                var start = double.Parse(c.GetProperty("start_time").GetString() ?? "0", CultureInfo.InvariantCulture);
                var end = double.Parse(c.GetProperty("end_time").GetString() ?? "0", CultureInfo.InvariantCulture);
                var title = c.TryGetProperty("tags", out var tags) && tags.TryGetProperty("title", out var tt) ? tt.GetString() : null;
                list.Add(new ProbedChapter(string.IsNullOrWhiteSpace(title) ? $"Chapitre {i}" : title!, start, end));
            }
            return list;
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "ffprobe chapters failed for {Path}", path);
            return [];
        }
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : Scanning.NameParser.Whole(s).Trim() is { Length: > 0 } t ? t : null;
}
