using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using AthenaeumServer.Data;

namespace AthenaeumServer.Hosting;

public record Letter(string To, string Subject, string Text, string? Html = null, IReadOnlyList<(string Name, string Mime, string Path)>? Files = null);

/// <summary>
/// Sends letters through the mail server an administrator chose: a forgotten password, a book for an e-reader, a notice. A small client of its own: TLS from the
/// start (465) or asked for (587), a name and a password, files attached as they are read, without the whole of them in memory.
/// </summary>
public class Mailer(SettingsService settings, ILogger<Mailer> log)
{
    public bool Ready => settings.Get("mail.host").Trim().Length > 0 && Clean(settings.Get("mail.from")).Contains('@');
    /// <summary>What most mail servers take, attachments included.</summary>
    public long MostBytes => Math.Clamp(settings.GetInt("mail.maxMb"), 1, 200) * 1024L * 1024;

    public static bool IsAddress(string? a) => a is { Length: > 4 and <= 254 } && System.Text.RegularExpressions.Regex.IsMatch(a, @"^[^\s@<>,;:""\\]+@[^\s@<>,;:""\\]+\.[A-Za-z0-9-]{2,}$");
    private static string Clean(string s) => new([.. s.Where(c => !char.IsControl(c))]);
    private static string Word(string s) => Clean(s) is var c && c.All(x => x is >= ' ' and < (char)127) ? c : "=?utf-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(c)) + "?=";

    /// <summary>Null: it went. Else why not, as the mail server said it.</summary>
    public async Task<string?> SendAsync(Letter letter, CancellationToken ct)
    {
        if (!Ready) return "Aucun serveur de courriel n'est réglé.";
        if (!IsAddress(letter.To)) return "Cette adresse n'est pas valable.";
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromMinutes(letter.Files is { Count: > 0 } ? 10 : 1));
        try { await TalkAsync(letter, limit.Token); log.LogInformation("Letter sent: {Kind}", letter.Files is { Count: > 0 } f ? $"{f.Count} file(s)" : "text"); return null; }
        catch (MailRefused ex) { return ex.Message; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return "Le serveur de courriel ne répond pas."; }
        catch (Exception ex) when (ex is IOException or SocketException or System.Security.Authentication.AuthenticationException) { return ex.Message; }
    }

    private sealed class MailRefused(string m) : Exception(m);

    private async Task TalkAsync(Letter letter, CancellationToken ct)
    {
        var host = settings.Get("mail.host").Trim(); var port = settings.GetInt("mail.port"); var secure = settings.Get("mail.tls");
        var user = settings.Get("mail.user"); var password = settings.Get("mail.password"); var from = Clean(settings.Get("mail.from")).Trim();
        using var tcp = new TcpClient(); await tcp.ConnectAsync(host, port, ct);
        Stream wire = tcp.GetStream();
        async Task Dress() { var s = new SslStream(wire); await s.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, ct); wire = s; }
        if (secure == "ssl" || secure == "auto" && port == 465) await Dress();

        var buffer = new byte[8192]; int have = 0, at = 0;
        async Task<string> Line()
        {
            var line = new List<byte>(120);
            while (line.Count < 4000)
            {
                if (at >= have) { have = await wire.ReadAsync(buffer, ct); at = 0; if (have == 0) throw new IOException("Le serveur de courriel a raccroché."); }
                var b = buffer[at++]; if (b == '\n') break; if (b != '\r') line.Add(b);
            }
            return Encoding.UTF8.GetString([.. line]);
        }
        async Task<(int Code, List<string> Lines)> Answer() { var all = new List<string>(); while (true) { var l = await Line(); all.Add(l.Length > 4 ? l[4..] : ""); if (l.Length < 4 || l[3] != '-') return (int.TryParse(l.AsSpan(0, Math.Min(3, l.Length)), out var c) ? c : 0, all); } }
        Task Say(string what) => wire.WriteAsync(Encoding.UTF8.GetBytes(what + "\r\n"), ct).AsTask();
        async Task<List<string>> Ask(string what, params int[] good) { await Say(what); var (code, lines) = await Answer(); return good.Contains(code) ? lines : throw new MailRefused($"{code} {string.Join(" ", lines)}".OneLine(300)); }

        if ((await Answer()).Code != 220) throw new MailRefused("Le serveur de courriel n'est pas prêt.");
        var me = "EHLO athenaeum.local"; var can = await Ask(me, 250);
        if (secure != "ssl" && port != 465)
        {
            if (can.Any(c => c.StartsWith("STARTTLS", StringComparison.OrdinalIgnoreCase)) && secure != "none") { await Ask("STARTTLS", 220); have = at = 0; await Dress(); can = await Ask(me, 250); }
            // A password never goes in the open, unless an administrator said there is no encryption.
            else if (secure != "none") throw new MailRefused("Le serveur de courriel ne propose pas de connexion chiffrée.");
        }
        if (user.Length > 0)
        {
            var ways = can.FirstOrDefault(c => c.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase)) ?? "AUTH LOGIN";
            string B(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
            if (ways.Contains("PLAIN", StringComparison.OrdinalIgnoreCase)) await Ask("AUTH PLAIN " + B($"\0{user}\0{password}"), 235);
            else { await Ask("AUTH LOGIN", 334); await Ask(B(user), 334); await Ask(B(password), 235); }
        }
        await Ask($"MAIL FROM:<{from}>", 250); await Ask($"RCPT TO:<{letter.To}>", 250, 251); await Ask("DATA", 354);

        var edge = "ath-" + Guid.NewGuid().ToString("N"); var inner = edge + "-a"; var name = settings.Get("site.name");
        var head = new StringBuilder().Append($"From: {Word(name)} <{from}>\r\nTo: <{letter.To}>\r\nSubject: {Word(letter.Subject)}\r\nDate: {DateTimeOffset.UtcNow:r}\r\nMessage-ID: <{Guid.NewGuid():N}@{from.Split('@')[^1]}>\r\nMIME-Version: 1.0\r\nAuto-Submitted: auto-generated\r\n");
        head.Append($"Content-Type: multipart/mixed; boundary=\"{edge}\"\r\n\r\n--{edge}\r\nContent-Type: multipart/alternative; boundary=\"{inner}\"\r\n\r\n");
        void Part(string mime, string text) => head.Append($"--{inner}\r\nContent-Type: {mime}; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n{Convert.ToBase64String(Encoding.UTF8.GetBytes(text), Base64FormattingOptions.InsertLineBreaks)}\r\n");
        Part("text/plain", letter.Text); if (letter.Html != null) Part("text/html", letter.Html);
        head.Append($"--{inner}--\r\n"); await wire.WriteAsync(Encoding.UTF8.GetBytes(head.ToString()), ct);
        foreach (var f in letter.Files ?? [])
        {
            await Say($"--{edge}\r\nContent-Type: {f.Mime}; name=\"{Word(f.Name.Replace('"', '\''))}\"\r\nContent-Transfer-Encoding: base64\r\nContent-Disposition: attachment; filename=\"{Word(f.Name.Replace('"', '\''))}\"; filename*=utf-8''{Uri.EscapeDataString(f.Name)}\r\n");
            await using var file = File.OpenRead(f.Path); var piece = new byte[57 * 1024]; int n;
            while ((n = await file.ReadAtLeastAsync(piece, piece.Length, false, ct)) > 0) { await wire.WriteAsync(Encoding.ASCII.GetBytes(Convert.ToBase64String(piece, 0, n, Base64FormattingOptions.InsertLineBreaks) + "\r\n"), ct); }
        }
        await Ask($"--{edge}--\r\n.", 250); await Say("QUIT");
    }

    /// <summary>A letter in our colours: a title, a few lines, one button.</summary>
    public static string Page(string site, string title, string text, string? button = null, string? link = null)
    {
        string E(string s) => System.Net.WebUtility.HtmlEncode(s);
        return $"""<div dir="auto" style="background:#f3f1ec;padding:32px 12px;font-family:Georgia,serif;color:#24211c"><div style="max-width:520px;margin:auto;background:#fff;border-radius:14px;padding:32px"><p style="margin:0 0 18px;font-size:14px;color:#7a7266">{E(site)}</p><h1 style="margin:0 0 14px;font-size:24px;font-weight:600">{E(title)}</h1><p style="margin:0 0 22px;font-size:16px;line-height:1.6">{E(text).Replace("\n", "<br>")}</p>{(button != null && link != null ? $"""<p style="margin:0 0 20px"><a href="{E(link)}" style="display:inline-block;background:#24211c;color:#fff;text-decoration:none;padding:12px 20px;border-radius:10px;font-size:16px">{E(button)}</a></p><p style="margin:0;font-size:12px;color:#7a7266;word-break:break-all">{E(link)}</p>""" : "")}</div></div>""";
    }
}
