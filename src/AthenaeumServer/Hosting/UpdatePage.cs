using System.Diagnostics;
using System.Text.Json;
using AthenaeumServer.Api;
using AthenaeumServer.Data;
using Microsoft.Extensions.FileProviders;

namespace AthenaeumServer.Hosting;

/// <summary>
/// Answers at the address of the server while the database is brought to a new version: whoever comes sees what is going on instead of an error, and the
/// page opens the library by itself once it is ready. Programs get 503 and a moment to come back. It knows nothing of what is in the library.
/// </summary>
public sealed class UpdatePage : IAsyncDisposable
{
    /// <summary>Said by every answer that is not the page itself, so that a page already open goes to it.</summary>
    public const string Header = "X-Athenaeum-Updating";

    private readonly WebApplication _app;
    private readonly Stopwatch _since = Stopwatch.StartNew();
    private readonly string _nonce = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
    private volatile string _step = "copy";
    /// <summary>copy, update or tidy.</summary>
    public string Step { set => _step = value; }

    private UpdatePage(WebApplication app) => _app = app;

    /// <summary>Null when it cannot listen: the update does not depend on it.</summary>
    public static async Task<UpdatePage?> StartAsync(string[] args, AppOptions options)
    {
        WebApplication? app = null;
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
            builder.Logging.ClearProviders();
            ServerConfig.AddTo(builder.Configuration);
            if (!ServerConfig.HasExplicitUrls(builder.Configuration)) builder.WebHost.UseUrls(ServerConfig.DefaultUrls);
            builder.WebHost.ConfigureKestrel(k => { k.Limits.MaxRequestBodySize = 64 * 1024; k.AddServerHeader = false; });
            app = builder.Build();
            var page = new UpdatePage(app);
            var root = "/" + (string.IsNullOrWhiteSpace(options.BaseUrl) || options.BaseUrl == "/" ? "" : options.BaseUrl.Trim('/') + "/");
            using var file = typeof(UpdatePage).Assembly.GetManifestResourceStream("updating.html")!;
            using var reader = new StreamReader(file);
            // As JSON, which leaves no "<" as it is: it goes in a script.
            var html = (await reader.ReadToEndAsync()).Replace("\"{{BASE}}\"", JsonSerializer.Serialize(root)).Replace("<script>", $"<script nonce=\"{page._nonce}\">");

            var font = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot", "assets")) ? Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "wwwroot", "assets"), "outfit-latin-wght-normal*.woff2").FirstOrDefault() : null;
            html = html.Replace("/*FONT*/", font == null ? "" : $"@font-face {{ font-family: Outfit; src: url({root}assets/{Path.GetFileName(font)}) format('woff2'); font-weight: 100 900; font-display: swap; }}");

            if (root != "/") app.UsePathBase(root.TrimEnd('/'));
            var web = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            // Its owl and its letters, nothing else.
            foreach (var part in new[] { "logo", "assets" })
                if (Directory.Exists(Path.Combine(web, part))) app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(Path.Combine(web, part)), RequestPath = "/" + part });
            app.Run(ctx => page.AnswerAsync(ctx, html));
            await app.StartAsync();
            return page;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (app != null) await app.DisposeAsync();
            return null;
        }
    }

    private async Task AnswerAsync(HttpContext ctx, string html)
    {
        var h = ctx.Response.Headers;
        h.CacheControl = "no-store"; h.XContentTypeOptions = "nosniff"; h.XFrameOptions = "SAMEORIGIN"; h["Referrer-Policy"] = "same-origin";
        h.ContentSecurityPolicy = $"default-src 'self'; style-src 'unsafe-inline'; script-src 'nonce-{_nonce}'; object-src 'none'; base-uri 'none'; frame-ancestors 'self'";
        var path = ctx.Request.Path;
        if (path == "/api/health")
        {
            await ctx.Response.WriteAsJsonAsync(new { name = "Athenaeum Server", version = SystemEndpoints.Version, status = "updating", step = _step, seconds = (int)_since.Elapsed.TotalSeconds });
            return;
        }
        // 200 for a page: a proxy in front, or an app, would show an error of its own in the place of anything else.
        if (HttpMethods.IsGet(ctx.Request.Method) && !path.StartsWithSegments("/api") && !path.StartsWithSegments("/img") && ctx.Request.Headers.Accept.ToString().Contains("text/html"))
        {
            h["X-Robots-Tag"] = "noindex";
            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.WriteAsync(html);
            return;
        }
        h[Header] = "1"; h.RetryAfter = "5";
        ctx.Response.StatusCode = 503;
        await ctx.Response.WriteAsJsonAsync(new { error = "Athenaeum se met à jour. Revenez dans un instant.", updating = true });
    }

    public async ValueTask DisposeAsync()
    {
        // The port has to be free for the server itself.
        using var soon = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await _app.StopAsync(soon.Token); } catch (OperationCanceledException) { }
        await _app.DisposeAsync();
    }
}
