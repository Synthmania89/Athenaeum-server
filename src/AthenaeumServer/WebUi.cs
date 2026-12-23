using Microsoft.Extensions.FileProviders;
using Microsoft.Net.Http.Headers;

namespace AthenaeumServer;

/// <summary>
/// Serves the web interface from wwwroot: hashed assets cached
/// for a year, index.html never cached, and every unknown non-API path answered with index.html
/// (client-side routes). The page's &lt;base href&gt; follows the Base URL the request came in on.
/// </summary>
public static class WebUi
{
    private static string? _indexTemplate;

    public static void UseWebUi(WebApplication app)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        if (!Directory.Exists(root)) return;
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(root),
            OnPrepareResponse = ctx =>
            {
                var path = ctx.File.Name;
                ctx.Context.Response.Headers[HeaderNames.CacheControl] =
                    ctx.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable"
                    : path == "index.html" ? "no-cache" : "public, max-age=86400";
            },
        });
    }

    public static void MapWebUiFallback(WebApplication app)
    {
        app.MapFallback(async ctx =>
        {
            var path = ctx.Request.Path;
            if (path.StartsWithSegments("/api") || path.StartsWithSegments("/img") || Path.HasExtension(path.Value))
            {
                ctx.Response.StatusCode = 404;
                return;
            }
            var file = Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html");
            if (!File.Exists(file))
            {
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                await ctx.Response.WriteAsync("Athenaeum Server is running. The web interface is not installed (wwwroot is missing).");
                return;
            }
            _indexTemplate ??= await File.ReadAllTextAsync(file);
            var baseHref = ctx.Request.PathBase.HasValue ? ctx.Request.PathBase.Value!.TrimEnd('/') + "/" : "/";
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.Headers[HeaderNames.CacheControl] = "no-cache";
            await ctx.Response.WriteAsync(_indexTemplate.Replace("<base href=\"/\" />", $"<base href=\"{baseHref}\" />"));
        }).AllowAnonymous();
    }
}
