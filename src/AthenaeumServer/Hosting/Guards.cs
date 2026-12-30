using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog.Core;
using Serilog.Events;

namespace AthenaeumServer.Hosting;

/// <summary>What comes from outside, before it is used as the name of a file or a folder.</summary>
public static class SafePath
{
    /// <summary>
    /// The name of one file or folder: no way up, no other drive, nothing hidden. ".." as the name of a plugin would be the data folder itself,
    /// and an empty name the folder of all the plugins.
    /// </summary>
    public static bool IsName(string? name) =>
        name is { Length: > 0 and <= 200 } && name[0] != '.' && name[^1] != '.' && name.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or ' ' or '(' or ')' or '+');

    /// <summary>The same, made out of any text: what cannot be in a name becomes "_".</summary>
    public static string ToName(string? text, string otherwise)
    {
        var name = string.Concat((text ?? "").Take(120).Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_')).Trim('.');
        return name.Length == 0 ? otherwise : name;
    }

    /// <summary>A folder that an administrator chose: any folder of the machine or of the network, written plainly. Not "..", not a device.</summary>
    public static bool IsFolder(string? path) =>
        !string.IsNullOrWhiteSpace(path) && path.Length < 4000 && !path.Any(char.IsControl) && !path.StartsWith(@"\\.\", StringComparison.Ordinal) && !path.StartsWith(@"\\?\", StringComparison.Ordinal)
        && !path.Split('/', '\\').Contains("..");

    public static bool FolderExists(string? path)
    {
        if (!IsFolder(path)) return false;
        return Directory.Exists(path);
    }
}

public static class LogText
{
    /// <summary>One line, for the log: a title with a line break in it would write a line of its own, which looks like one of the server.</summary>
    public static string OneLine(this string? text) => (text ?? "").Replace("\r", " ").Replace("\n", " ");
    public static string OneLine(this string? text, int most) => text.OneLine() is var t && t.Length > most ? t[..most] + "…" : t;
}

/// <summary>The same for everything that is logged, by the plugins too.</summary>
public class OneLineEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent e, ILogEventPropertyFactory factory)
    {
        List<LogEventProperty>? changed = null;
        foreach (var (name, value) in e.Properties)
            if (value is ScalarValue { Value: string s } && s.Any(char.IsControl))
                (changed ??= []).Add(new LogEventProperty(name, new ScalarValue(string.Concat(s.Select(c => char.IsControl(c) ? ' ' : c)))));
        foreach (var p in changed ?? []) e.AddOrUpdateProperty(p);
    }
}

public static class Guards
{
    /// <summary>
    /// "X-Forwarded-For", "-Proto" and "-Host" say who asked the reverse proxy, and how. Anybody can write them: they are believed only from this machine
    /// and from private networks, where the proxy is, and from the addresses in "TrustedProxies" ("*" for all).
    /// </summary>
    public static void Trust(ForwardedHeadersOptions o, IEnumerable<string> proxies)
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
        var more = proxies.Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (more.Contains("*")) return;
        // One proxy in front, and as many as are named: each has to be one that is believed.
        o.ForwardLimit = more.Count > 0 ? null : 1;
        foreach (var n in new[] { "127.0.0.0/8", "::1/128", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16", "100.64.0.0/10", "fc00::/7", "fe80::/10" }) o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(n));
        foreach (var p in more)
            if (System.Net.IPNetwork.TryParse(p, out var network)) o.KnownIPNetworks.Add(network);
            else if (IPAddress.TryParse(p, out var address)) o.KnownProxies.Add(address);
    }

    // The addresses that Cloudflare publishes for its own machines (cloudflare.com/ips).
    private static readonly System.Net.IPNetwork[] Cloudflare = [.. "173.245.48.0/20 103.21.244.0/22 103.22.200.0/22 103.31.4.0/22 141.101.64.0/18 108.162.192.0/18 190.93.240.0/20 188.114.96.0/20 197.234.240.0/22 198.41.128.0/17 162.158.0.0/15 104.16.0.0/13 104.24.0.0/14 172.64.0.0/13 131.0.72.0/22 2400:cb00::/32 2606:4700::/32 2803:f800::/32 2405:b500::/32 2405:8100::/32 2a06:98c0::/29 2c0f:f248::/32".Split(' ').Select(System.Net.IPNetwork.Parse)];

    /// <summary>Behind Cloudflare, the visitor is not Cloudflare: it says who, and only it is believed.</summary>
    public static void UseRealVisitor(this WebApplication app) => app.Use((ctx, next) =>
    {
        if (ctx.Connection.RemoteIpAddress is { } edge && ctx.Request.Headers["CF-Connecting-IP"] is { Count: 1 } said && IPAddress.TryParse(said[0], out var visitor))
        {
            if (edge.IsIPv4MappedToIPv6) edge = edge.MapToIPv4();
            if (Cloudflare.Any(n => n.BaseAddress.AddressFamily == edge.AddressFamily && n.Contains(edge))) { ctx.Connection.RemoteIpAddress = visitor; ctx.Items["country"] = ctx.Request.Headers["CF-IPCountry"].ToString(); }
        }
        return next(ctx);
    });

    /// <summary>The country of the visitor ("CA"), when Cloudflare itself says so.</summary>
    public static string? Country(HttpContext ctx) => ctx.Items["country"] is string { Length: 2 } c && c.All(char.IsAsciiLetterUpper) && c != "XX" ? c : null;

    /// <summary>
    /// The browser adds the session to every request that goes to this server, also to one that another page made. "SameSite" stops those of other sites, but not those of
    /// another program on the same machine (another port) or under the same domain: they are neighbours, for a browser. So whoever changes something with a session has to
    /// come from a page of this server. Apps and scripts, which are not browsers, say nothing of a page and go through.
    /// </summary>
    public static void UseOwnPagesOnly(this WebApplication app) => app.Use(async (ctx, next) =>
    {
        if (!ctx.Request.Cookies.ContainsKey(Auth.TokenService.CookieName) || FromOwnPage(ctx.Request)) { await next(ctx); return; }
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        await ctx.Response.WriteAsJsonAsync(new { error = "Cette demande vient d'une autre page que celles d'Athenaeum." });
    });

    public static bool FromOwnPage(HttpRequest r)
    {
        if (HttpMethods.IsGet(r.Method) || HttpMethods.IsHead(r.Method) || HttpMethods.IsOptions(r.Method)) return true;
        // Said by the browser itself, over https and on this machine. No page can write it.
        if (r.Headers["Sec-Fetch-Site"].ToString() is { Length: > 0 } site) return site is "same-origin" or "none";
        if (r.Headers.Origin.ToString() is not { Length: > 0 } origin) return true;
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var from)) return false;
        // The name in the address bar, as this server got it, or as the proxy in front says it was. Another page cannot add these headers: the browser would ask first.
        var names = new[] { r.Host.Value, r.Headers["X-Original-Host"].ToString() }.Concat(r.Headers["X-Forwarded-Host"].ToString().Split(',')).Select(n => n?.Trim() ?? "").Where(n => n.Length > 0).ToList();
        if (names.Any(n => Uri.TryCreate($"{from.Scheme}://{n}", UriKind.Absolute, out var mine) && mine.Port == from.Port && string.Equals(mine.IdnHost, from.IdnHost, StringComparison.OrdinalIgnoreCase))) return true;
        // A proxy that changes the name and does not say which it was: nothing to compare with.
        return names.Count == 1 && new[] { "X-Forwarded-For", "X-Original-For", "CF-Connecting-IP", "Forwarded", "Via" }.Any(r.Headers.ContainsKey);
    }

    /// <summary>What every answer says to the browser: do not guess types, do not tell other sites which page was open, and who may show this server in a frame.</summary>
    public static void UseGuards(this WebApplication app)
    {
        var settings = app.Services.GetRequiredService<Data.SettingsService>();
        app.Use(async (ctx, next) =>
        {
            ctx.Response.OnStarting(() =>
            {
                var h = ctx.Response.Headers;
                h.XContentTypeOptions = "nosniff";
                h["Referrer-Policy"] = "same-origin";
                if (h.ContentSecurityPolicy.Count == 0)
                {
                    // Only the scripts that the server gives, its own and those of the plugins: words from a book or from a source can never become one.
                    // The portal that signs people in may show the server in a page of its own.
                    var portal = Uri.TryCreate(settings.Get("auth.portalUrl"), UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? " " + u!.GetLeftPart(UriPartial.Authority) : "";
                    // The worker that reads the letters of a photo is compiled code, and the only file here that may be.
                    var letters = ctx.Request.Path.Value is { } asked && asked.Contains("/assets/worker.min", StringComparison.Ordinal) ? " 'wasm-unsafe-eval'" : "";
                    h.ContentSecurityPolicy = $"script-src 'self'{letters}; object-src 'none'; base-uri 'self'; frame-ancestors 'self'{portal}";
                }
                return Task.CompletedTask;
            });
            await next();
        });
    }
}
