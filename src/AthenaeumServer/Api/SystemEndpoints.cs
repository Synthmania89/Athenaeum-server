using System.Reflection;
using System.Text.RegularExpressions;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Plugins;
using AthenaeumServer.Scanning;

namespace AthenaeumServer.Api;

public static partial class SystemEndpoints
{
    private static readonly DateTime Started = DateTime.UtcNow;
    public static string Version => typeof(SystemEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    public static void MapSystem(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/health", (ScanStatus scan, HttpContext ctx) => Results.Ok(new
        {
            name = "Athenaeum Server", version = Version, uptimeSeconds = (int)(DateTime.UtcNow - Started).TotalSeconds,
            os = ctx.User.IsAdmin() ? Environment.OSVersion.VersionString : null, scanning = scan.LibraryId != null,
        })).AllowAnonymous();

        // Development login: only when AllowDevLogin is true in appsettings.json.
        app.MapPost("/api/auth/dev-login", (DevLoginInput input, AppOptions options, TokenService tokens, HttpContext ctx) =>
        {
            if (!options.AllowDevLogin) return Results.NotFound();
            var token = tokens.Issue(input.Id, input.Name, input.Role, TimeSpan.FromDays(30));
            SetCookie(ctx, token);
            return Results.Ok(new { token });
        }).AllowAnonymous();

        app.MapPost("/api/auth/logout", (HttpContext ctx) =>
        {
            ctx.Response.Cookies.Delete(TokenService.CookieName, new CookieOptions { Path = "/", Secure = ctx.Request.IsHttps });
            return Results.NoContent();
        }).AllowAnonymous();

        // Plugins: client assets for every page, and the admin list with settings forms.
        app.MapGet("/api/plugins/client", (PluginManager pm, PluginWords words) =>
        {
            var all = pm.Plugins.Where(p => p.Error == null).SelectMany(p => p.Plugin.ClientAssets);
            return Results.Ok(words.Asset is { } w ? all.Prepend(w) : all);
        }).RequireAuthorization();
        app.MapGet("/api/plugins/words/{lang}", (string lang, PluginWords words, HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return Results.Bytes(words.Of(lang), "application/json; charset=utf-8");
        }).RequireAuthorization();

        // Their themes: for everybody, the sign-in page wears the one the administrator chose.
        app.MapGet("/api/themes", (IEnumerable<Athenaeum.Plugins.IThemeSource> sources, HttpContext ctx, ILoggerFactory log) =>
        {
            ctx.Response.Headers.CacheControl = "no-cache";
            var all = new Dictionary<string, Athenaeum.Plugins.InterfaceTheme>();
            foreach (var source in sources)
                try { foreach (var x in source.Themes.Where(Sound)) all.TryAdd(x.Id, x); }
                catch (Exception e) { log.CreateLogger("Plugins").LogWarning(e, "The themes of {Source} cannot be read", source.GetType().FullName); }
            return Results.Ok(all.Values);
        }).AllowAnonymous();

        // And their logos, which the sign-in page may wear too. The page draws them as pictures: nothing in them can run.
        app.MapGet("/api/logos", (IEnumerable<Athenaeum.Plugins.ILogoSource> sources, HttpContext ctx, ILoggerFactory log) =>
        {
            ctx.Response.Headers.CacheControl = "no-cache";
            var all = new List<object>();
            foreach (var source in sources)
                try { all.Add(new { source.Name, source.Names, drawings = source.Drawings.Where(d => LogoId().IsMatch(d.Id) && (d.Mark.StartsWith('<') ? d.Mark.Length < 40_000 : LogoPicture().IsMatch(d.Mark)) && LogoPath().IsMatch(d.Word)).ToList(), mixes = source.Mixes.Where(m => LogoId().IsMatch(m.Id) && m.Colours.Count is 0 or 5 && m.Colours.All(c => Hex().IsMatch(c))).ToList() }); }
                catch (Exception e) { log.CreateLogger("Plugins").LogWarning(e, "The logos of {Source} cannot be read", source.GetType().FullName); }
            return Results.Ok(all);
        }).AllowAnonymous();

        var admin = app.MapGroup("/api/admin/plugins").RequireAuthorization("admin");
        admin.MapGet("/", (PluginManager pm, PluginSettingsStore store, IEnumerable<Athenaeum.Plugins.IMetadataProvider> providers) =>
            Results.Ok(pm.Plugins.Select(p => new
            {
                id = p.Plugin.Id, name = p.Plugin.Name, description = p.Plugin.Description, version = p.Plugin.Version.ToString(),
                source = p.Source, error = p.Error, settings = p.Plugin.Settings,
                values = store.All(p.Plugin.Id).ToDictionary(kv => kv.Key, kv => IsSecret(p.Plugin, kv.Key) && kv.Value.Length > 0 ? "••••••••" : kv.Value),
            })));
        admin.MapPut("/{id:guid}/settings", (Guid id, Dictionary<string, string> values, PluginManager pm, PluginSettingsStore store) =>
        {
            var plugin = pm.Plugins.FirstOrDefault(p => p.Plugin.Id == id)?.Plugin;
            if (plugin == null) return Results.NotFound();
            var allowed = plugin.Settings.Select(s => s.Key).ToHashSet();
            // A masked secret sent back unchanged keeps the stored value.
            store.Save(id, values.Where(kv => allowed.Contains(kv.Key) && kv.Value != "••••••••").ToDictionary(kv => kv.Key, kv => kv.Value));
            return Results.NoContent();
        });
    }

    /// <summary>What a theme says goes into the stylesheet of the page: colours and gradients, and nothing else.</summary>
    private static bool Sound(Athenaeum.Plugins.InterfaceTheme x)
    {
        static bool Colour(string? c) => c == null || Hex().IsMatch(c);
        return Slug().IsMatch(x.Id) && Hex().IsMatch(x.Background) && Hex().IsMatch(x.Text) && Hex().IsMatch(x.Accent) && Colour(x.Surface) && Colour(x.Dim)
            && Colour(x.AccentLight) && Colour(x.AccentDark) && Colour(x.Accent2) && Colour(x.Accent3) && (x.Gradient == null || Paint().IsMatch(x.Gradient));
    }
    [GeneratedRegex("^#[0-9a-fA-F]{6}$")] private static partial Regex Hex();
    [GeneratedRegex("^[a-z0-9-]{1,40}$")] private static partial Regex LogoId();
    [GeneratedRegex(@"^api/plugins/[a-z0-9-]+(/[a-z0-9_-]+)*/[a-z0-9_-]+\.(webp|png|svg)(\?v=[a-z0-9.]+)?$")] private static partial Regex LogoPicture();
    [GeneratedRegex("^[MmLlHhVvCcSsQqTtAaZzEe0-9 ,.+-]{1,60000}$")] private static partial Regex LogoPath();
    [GeneratedRegex("^[a-z0-9-]{1,60}$")] private static partial Regex Slug();
    [GeneratedRegex(@"^(?!.*url)[-#\w\s(),.%/]{1,1200}$", RegexOptions.IgnoreCase)] private static partial Regex Paint();

    public static void SetCookie(HttpContext ctx, string token) =>
        ctx.Response.Cookies.Append(TokenService.CookieName, token, new CookieOptions
        {
            HttpOnly = true, Secure = ctx.Request.IsHttps, SameSite = SameSiteMode.Lax, Path = "/", MaxAge = TokenService.Life,
        });

    private static bool IsSecret(Athenaeum.Plugins.IPlugin p, string key) => p.Settings.Any(s => s.Key == key && s.Type == Athenaeum.Plugins.SettingType.Password);

    public record DevLoginInput(int Id, string Name, string Role);
}
