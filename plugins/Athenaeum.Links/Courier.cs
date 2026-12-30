using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Athenaeum.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Links;

public record News(string Title, string Text, string? Link, string? Cover, string Kind);

/// <summary>
/// Carries the news to where each person wants them. What comes within the same minute goes together: ten volumes at night are one message. A way that fails keeps
/// the reason, and the others go on.
/// </summary>
public class Courier(People people, INoticeHost news, ILibraryHost library, IOutsideHost outside, IMailHost mail, ILogger<Courier> log) : BackgroundService
{
    public static readonly string[] ForAll = ["new", "arrived"], ForAdmins = ["asked", "scan", "security", "quay"];
    private readonly Channel<HostNotice> _line = System.Threading.Channels.Channel.CreateBounded<HostNotice>(new BoundedChannelOptions(2000) { FullMode = BoundedChannelFullMode.DropOldest });
    private void On(HostNotice n) => _line.Writer.TryWrite(n);
    public static TimeSpan Wait { get; } = TimeSpan.FromSeconds(int.TryParse(Environment.GetEnvironmentVariable("ATHENAEUM_LINKS_WAIT"), out var s) ? s : 45);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        news.Said += On;
        try
        {
            while (await _line.Reader.WaitToReadAsync(ct))
            {
                await Task.Delay(Wait, ct); var all = new List<HostNotice>(); while (all.Count < 500 && _line.Reader.TryRead(out var n)) all.Add(n);
                try { await CarryAsync(all, ct); } catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "The news could not be carried"); }
            }
        }
        catch (OperationCanceledException) { }
        finally { news.Said -= On; }
    }

    private async Task CarryAsync(List<HostNotice> all, CancellationToken ct)
    {
        var admins = (await library.PeopleAsync(ct)).Where(p => p.Admin).Select(p => p.Id).ToHashSet();
        foreach (var user in people.Everybody)
        {
            var me = people.Of(user); if (!me.Channels.Any(c => c.On)) continue; var mine = all.Where(n => n.UserId == user || n.UserId == null && admins.Contains(user)).ToList(); if (mine.Count == 0) continue;
            foreach (var c in me.Channels.Where(c => c.On))
            {
                var some = mine.Where(n => c.Kinds.Contains(n.Kind) || !ForAll.Contains(n.Kind) && !ForAdmins.Contains(n.Kind)).ToList(); if (some.Count == 0) continue;
                await SendAsync(user, c, Write(me.Language, some), admins.Contains(user), ct);
            }
        }
    }

    public News Write(string language, List<HostNotice> some)
    {
        string? Link(string? path) => path != null && news.Address.Length > 0 ? news.Address + path : null; string? Cover(string? key) => key != null && news.Address.Length > 0 ? $"{news.Address}/img/{key}/400" : null;
        string Line(HostNotice n) => n.Kind == "new" ? n.Count == 1 && n.Detail != null ? Words.Say(language, "new", 1, n.Detail) : Words.Say(language, "new+", n.Count) : Words.Say(language, n.Kind, n.Count, n.Detail ?? n.Name);
        string Name(HostNotice n) => n.Kind is "security" or "quay" ? Words.Say(language, n.Kind + "=") : n.Name;
        if (some.Count == 1) return new(Name(some[0]), Line(some[0]), Link(some[0].Path), Cover(some[0].Cover), some[0].Kind);
        return new(Words.Say(language, "several"), string.Join("\n", some.Take(8).Select(n => $"{Name(n)} · {Line(n)}")) + (some.Count > 8 ? "\n" + Words.Say(language, "more", some.Count - 8) : ""), Link("/"), Cover(some[0].Cover), some[0].Kind);
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, Queue<DateTime>> _tries = new();
    /// <summary>Thirty tries an hour: enough to find a mistake, too few to bother anybody with.</summary>
    public bool MayTry(int user) { var q = _tries.GetOrAdd(user, _ => new()); lock (q) { while (q.Count > 0 && q.Peek() < DateTime.UtcNow.AddHours(-1)) q.Dequeue(); if (q.Count >= 30) return false; q.Enqueue(DateTime.UtcNow); return true; } }

    /// <summary>Null when it went.</summary>
    public async Task<string?> SendAsync(int user, Channel c, News n, bool admin, CancellationToken ct)
    {
        string? error;
        try { error = await GoAsync(c, n, admin, ct); }
        catch (Exception ex) when (ex is HttpRequestException or FormatException or UriFormatException or InvalidOperationException or OperationCanceledException && !ct.IsCancellationRequested) { error = ex is OperationCanceledException ? "Pas de réponse." : ex.Message; }
        // A browser that took its permission back is gone for good.
        people.Change(user, p => p with { Channels = error == "gone" ? [.. p.Channels.Where(x => x.Id != c.Id)] : [.. p.Channels.Select(x => x.Id == c.Id ? x with { LastAt = error == null ? DateTime.UtcNow : x.LastAt, Error = error } : x)] });
        return error;
    }

    /// <summary>For the tests: another address for a service.</summary>
    internal static string Host(string name, string real) => Environment.GetEnvironmentVariable("ATHENAEUM_LINKS_" + name) ?? real;

    private async Task<string?> GoAsync(Channel c, News n, bool admin, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromSeconds(20)); var client = admin ? outside.Open : outside.Guarded;
        HttpRequestMessage ask;
        switch (c.Type)
        {
            case "mail": return await mail.SendAsync(c.To ?? "", n.Title, n.Text + (n.Link != null ? $"\n\n{n.Link}" : ""), null, ct);
            case "ntfy":
                ask = new(HttpMethod.Post, Host("NTFY", (c.Url ?? "https://ntfy.sh").TrimEnd('/')) + "/") { Content = JsonContent.Create(new Dictionary<string, object?> { ["topic"] = c.To, ["title"] = n.Title, ["message"] = n.Text, ["click"] = n.Link, ["icon"] = n.Cover }.Where(x => x.Value != null).ToDictionary()) };
                if (c.Secret is { Length: > 0 }) ask.Headers.TryAddWithoutValidation("Authorization", "Bearer " + c.Secret); break;
            case "telegram": ask = new(HttpMethod.Post, $"{Host("TELEGRAM", "https://api.telegram.org")}/bot{Uri.EscapeDataString(c.Secret ?? "").Replace("%3A", ":")}/sendMessage") { Content = JsonContent.Create(new { chat_id = c.To, text = $"{n.Title}\n{n.Text}{(n.Link != null ? "\n" + n.Link : "")}", link_preview_options = new { is_disabled = true } }) }; break;
            case "discord":
                if (!IsDiscord(c.Secret)) return "Cette adresse n'est pas celle d'un webhook Discord.";
                ask = new(HttpMethod.Post, Environment.GetEnvironmentVariable("ATHENAEUM_LINKS_DISCORD") ?? c.Secret) { Content = JsonContent.Create(new { embeds = new[] { new { title = Cut(n.Title, 250), description = Cut(n.Text, 1800), url = n.Link, color = 0xd4a843, thumbnail = n.Cover == null ? null : new { url = n.Cover } } }, allowed_mentions = new { parse = Array.Empty<string>() } }) }; break;
            case "pushover": ask = new(HttpMethod.Post, Host("PUSHOVER", "https://api.pushover.net") + "/1/messages.json") { Content = new FormUrlEncodedContent(new Dictionary<string, string?> { ["token"] = c.Secret, ["user"] = c.To, ["title"] = Cut(n.Title, 240), ["message"] = Cut(n.Text, 1000), ["url"] = n.Link }.Where(x => x.Value != null)!) }; break;
            case "webhook":
                ask = new(HttpMethod.Post, c.Url) { Content = JsonContent.Create(new { app = "athenaeum", kind = n.Kind, title = n.Title, text = n.Text, link = n.Link, at = DateTime.UtcNow }) };
                if (c.Secret is { Length: > 0 }) ask.Headers.TryAddWithoutValidation("Authorization", "Bearer " + c.Secret); break;
            case "browser":
                var keys = (c.Secret ?? "").Split(' '); if (keys.Length != 2) return "gone"; using (var key = people.BrowserKey()) ask = Browser.Letter(c.Url!, keys[0], keys[1], JsonSerializer.Serialize(new { title = n.Title, body = n.Text, link = n.Link, icon = n.Cover }), key, news.Address.StartsWith("https://") ? news.Address : "https://github.com/Synthmania89/athenaeum-server"); break;
            default: return "?";
        }
        using (ask)
        {
            using var r = await client.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (r.IsSuccessStatusCode) return null; if (c.Type == "browser" && (int)r.StatusCode is 404 or 410) return "gone";
            // The words of the service, short, without the key that it may repeat.
            var said = (await r.Content.ReadAsStringAsync(limit.Token)) is { Length: > 0 } t ? Cut(t, 160) : ""; if (c.Secret is { Length: > 6 } s) said = said.Replace(s, "…"); return $"{(int)r.StatusCode} {said}".Trim();
        }
    }
    public static bool IsDiscord(string? url) => url != null && Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host is "discord.com" or "discordapp.com" or "ptb.discord.com" or "canary.discord.com" && u.AbsolutePath.StartsWith("/api/webhooks/");
    private static string Cut(string s, int max) => s.Length > max ? s[..max] + "…" : s;
}
