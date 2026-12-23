using System.Reflection;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Plugins;
using AthenaeumServer.Scanning;

namespace AthenaeumServer.Api;

public static class SystemEndpoints
{
    private static readonly DateTime Started = DateTime.UtcNow;
    public static string Version => typeof(SystemEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    public static void MapSystem(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/health", (ScanStatus scan) => Results.Ok(new
        {
            name = "Athenaeum Server", version = Version, uptimeSeconds = (int)(DateTime.UtcNow - Started).TotalSeconds,
            os = Environment.OSVersion.VersionString, scanning = scan.LibraryId != null,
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
        app.MapGet("/api/plugins/client", (PluginManager pm) =>
            Results.Ok(pm.Plugins.Where(p => p.Error == null).SelectMany(p => p.Plugin.ClientAssets))).RequireAuthorization();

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

    public static void SetCookie(HttpContext ctx, string token) =>
        ctx.Response.Cookies.Append(TokenService.CookieName, token, new CookieOptions
        {
            HttpOnly = true, Secure = ctx.Request.IsHttps, SameSite = SameSiteMode.Lax, Path = "/", MaxAge = TimeSpan.FromDays(30),
        });

    private static bool IsSecret(Athenaeum.Plugins.IPlugin p, string key) => p.Settings.Any(s => s.Key == key && s.Type == Athenaeum.Plugins.SettingType.Password);

    public record DevLoginInput(int Id, string Name, string Role);
}
