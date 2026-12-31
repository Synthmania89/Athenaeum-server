using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AthenaeumServer.Data;
using AthenaeumServer.Plugins;
using AthenaeumServer.Hosting;

namespace AthenaeumServer.Api;

/// <param name="Existing">When the new data folder already holds an Athenaeum database: "use" it (default) or "replace" it (the old files go to a backup folder).</param>
public record PathsInput(string? DataDir, string? MetadataDir, string? CacheDir, bool Move, string? Existing = null);
public record PluginRepository(string Name, string Url);
public record PluginLinkInput(string? Url, string? Name);
public record PluginInstallInput(string Repository, string Guid, string Version);

/// <summary>
/// The General and Plugins pages of the administration: custom CSS, storage folders, restart,
/// and installing plugins from a repository or a zip.
/// </summary>
public static class SystemAdmin
{
    public const string ServiceName = "AthenaeumServer";
    public static readonly DateTime StartedAt = DateTime.UtcNow;

    public static void MapSystemAdmin(this IEndpointRouteBuilder app)
    {
        // Custom CSS (Dashboard › General › Branding): every page, the login page too.
        app.MapGet("/api/branding/css", (SettingsService settings, HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            return Results.Text(settings.Get("ui.customCss"), "text/css", Encoding.UTF8);
        }).AllowAnonymous();

        var admin = app.MapGroup("/api/admin/system").RequireAuthorization("admin");

        admin.MapGet("/info", (AppOptions o, PluginManager pm, IConfiguration cfg) => Results.Ok(new
        {
            version = typeof(SystemAdmin).Assembly.GetName().Version?.ToString(3),
            os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            runtime = Environment.Version.ToString(),
            service = RestartHelper.IsService,
            mode = RestartHelper.Mode,
            startedAt = StartedAt,
            restartRequired = pm.RestartRequired,
            port = ServerConfig.PortOf(cfg["urls"]),
            baseUrl = o.BaseUrl,
            dataDir = o.DataDir,
            configFile = ServerConfig.FilePath,
            machine = Environment.MachineName,
        }));

        // A newer Athenaeum Server on GitHub? Null when the administrator turned the question off.
        admin.MapGet("/update", async (UpdateCheck updates, CancellationToken ct, bool refresh = false) => Results.Ok(await updates.Look(refresh, ct)));

        admin.MapGet("/paths", (AppOptions o) => Results.Ok(new
        {
            dataDir = o.DataDir, metadataDir = o.MetadataRoot, cacheDir = o.CacheRoot,
            metadataCustom = o.MetadataDir.Length > 0, cacheCustom = o.CacheDir.Length > 0,
            logDir = o.LogDir, pluginsDir = o.PluginsDir, database = o.DbPath,
            configFile = ServerConfig.FilePath, configWritable = ServerConfig.Writable(),
            pending = Relocator.Pending(),
        }));

        // What a folder already holds, before choosing it: an older data folder is reused, never overwritten.
        admin.MapGet("/paths/inspect", (string dir, AppOptions o) =>
        {
            if (string.IsNullOrWhiteSpace(dir) || !System.IO.Path.IsPathRooted(dir.Trim())) return Results.Ok(new { exists = false, hasDatabase = false, current = false });
            var i = DataFolder.Inspect(dir);
            return Results.Ok(new
            {
                exists = i.Exists, hasDatabase = i.HasDatabase, libraries = i.Libraries, users = i.Users, plugins = i.Plugins,
                databaseBytes = i.DatabaseBytes, lastWrite = i.LastWrite, current = Same(i.Path, o.DataDir),
            });
        });

        admin.MapPut("/paths", (PathsInput input, AppOptions o, PluginManager pm) =>
        {
            if (new[] { input.DataDir, input.MetadataDir, input.CacheDir }.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && !SafePath.IsFolder(p.Trim())) is { } bad) return Results.BadRequest(new { error = $"Dossier introuvable : {bad}" });
            string? Norm(string? p) => string.IsNullOrWhiteSpace(p) ? null : System.IO.Path.GetFullPath(p.Trim());
            var data = Norm(input.DataDir) ?? o.DataDir;
            var meta = Norm(input.MetadataDir);
            var cache = Norm(input.CacheDir);
            // The defaults stay "empty" in the configuration so they keep following DataDir.
            if (meta != null && Same(meta, data)) meta = null;
            if (cache != null && Same(cache, System.IO.Path.Combine(data, "cache"))) cache = null;

            foreach (var dir in new[] { data, meta, cache }.Where(d => d != null))
                if (Writable(dir!) is { } problem) return Results.BadRequest(new { error = $"{dir} : {problem}" });
            if (!ServerConfig.Writable()) return Results.BadRequest(new { error = $"Le fichier de configuration n'est pas modifiable : {ServerConfig.FilePath}" });

            // Another Athenaeum data folder (an older install): used as it is unless asked to replace it.
            var target = DataFolder.Inspect(data);
            var reuse = !Same(o.DataDir, data) && target.HasDatabase && input.Existing != "replace";
            var moves = new List<Relocator.Move>();
            var newMetaRoot = meta ?? data;
            var newCacheRoot = cache ?? System.IO.Path.Combine(data, "cache");
            if (input.Move && !reuse)
            {
                var backup = target.HasDatabase && input.Existing == "replace";
                // Images first (they may sit inside the data folder), then everything else of the data folder.
                if (!Same(o.MetadataRoot, newMetaRoot)) moves.Add(new(o.MetadataRoot, newMetaRoot, ["thumbs", "uploads"], backup));
                if (!Same(o.CacheRoot, newCacheRoot)) moves.Add(new(o.CacheRoot, newCacheRoot, ["pages"], backup));
                if (!Same(o.DataDir, data)) moves.Add(new(o.DataDir, data, ["*"], backup));
            }
            ServerConfig.Update(a =>
            {
                a["DataDir"] = data;
                a["MetadataDir"] = meta ?? "";
                a["CacheDir"] = cache ?? "";
            });
            Relocator.Save(moves);
            pm.RestartRequired = true;
            return Results.Ok(new { restartRequired = true, moves = moves.Count, reused = reuse });
        });

        admin.MapPost("/restart", (IHostApplicationLifetime life, ILoggerFactory lf) =>
        {
            RestartHelper.Restart(life, lf.CreateLogger("System"));
            return Results.Ok(new { service = RestartHelper.IsService, mode = RestartHelper.Mode, comesBack = true });
        });

        admin.MapPost("/shutdown", (IHostApplicationLifetime life, ILoggerFactory lf) =>
        {
            RestartHelper.Shutdown(life, lf.CreateLogger("System"));
            return Results.Ok(new { service = RestartHelper.IsService, mode = RestartHelper.Mode, serviceName = ServiceName });
        });

        MapPlugins(app);
    }

    private static bool Same(string a, string b) =>
        string.Equals(System.IO.Path.GetFullPath(a).TrimEnd('\\', '/'), System.IO.Path.GetFullPath(b).TrimEnd('\\', '/'),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>Null when the folder can be created and written, otherwise why not.</summary>
    private static string? Writable(string dir)
    {
        try
        {
            if (!System.IO.Path.IsPathRooted(dir)) return "chemin absolu requis";
            Directory.CreateDirectory(dir);
            var probe = System.IO.Path.Combine(dir, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    // ------------------------------------------------------------------ plugins

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private static void MapPlugins(IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/plugins").RequireAuthorization("admin");

        admin.MapGet("/installed", (PluginManager pm, AppOptions o) => Results.Ok(new
        {
            restartRequired = pm.RestartRequired,
            folder = o.PluginsDir,
            plugins = pm.Installed(),
        }));

        admin.MapPost("/{folder}/enabled", (string folder, bool enabled, PluginManager pm, AppOptions o) =>
            pm.SetEnabled(folder, enabled) ? Results.NoContent() : Results.NotFound());

        admin.MapGet("/{folder}/logo", (string folder, PluginManager pm, AppOptions o, HttpContext ctx) =>
        {
            if (pm.LogoOf(folder) is not { } file) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(file, System.IO.Path.GetExtension(file) switch { ".png" => "image/png", ".jpg" => "image/jpeg", _ => "image/webp" });
        });

        admin.MapDelete("/{folder}", (string folder, PluginManager pm, AppOptions o) =>
            pm.Uninstall(folder) ? Results.NoContent() : Results.NotFound());

        // A zip with the plugin DLL and its dependencies (what "dotnet publish" makes).
        admin.MapPost("/upload", async (IFormFile file, PluginManager pm, AppOptions o, CancellationToken ct) =>
        {
            if (!file.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return Results.BadRequest(new { error = "Envoyez un fichier .zip." });
            await using var s = file.OpenReadStream();
            var name = System.IO.Path.GetFileNameWithoutExtension(file.FileName);
            return Installed(pm.InstallZip(name, s, null));
        }).DisableAntiforgery();

        admin.MapGet("/repositories", (SettingsService settings) => Results.Ok(Repositories(settings)));
        admin.MapPut("/repositories", (List<PluginRepository> repos, SettingsService settings) =>
        {
            var clean = repos.Where(r => Uri.TryCreate(r.Url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https")
                .Select(r => new PluginRepository(string.IsNullOrWhiteSpace(r.Name) ? new Uri(r.Url).Host : r.Name.Trim(), r.Url.Trim()))
                .DistinctBy(r => r.Url).ToList();
            settings.Save(new Dictionary<string, string> { ["plugins.repositories"] = JsonSerializer.Serialize(clean, JsonOpts) });
            return Results.NoContent();
        });

        // "Add by link": the address of a manifest.json, a GitHub project that has one, or the .zip of a plugin.
        admin.MapPost("/link", async (PluginLinkInput input, SettingsService settings, IHttpClientFactory http, PluginManager pm, AppOptions o, CancellationToken ct) =>
        {
            if (!Uri.TryCreate(input.Url?.Trim(), UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https")) return Results.BadRequest(new { error = "Ce lien n'est pas valide." });
            if (url.AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var client = http.CreateClient();
                    client.Timeout = TimeSpan.FromMinutes(2);
                    client.MaxResponseContentBufferSize = PluginManager.LargestZip;
                    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", Metadata.ProviderBase.UserAgent);
                    using var ms = new MemoryStream(await client.GetByteArrayAsync(url, ct));
                    return Installed(pm.InstallZip(System.IO.Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(url.Segments[^1])), ms, null));
                }
                catch (HttpRequestException ex) { return Results.BadRequest(new { error = "Ce lien ne répond pas.", detail = ex.Message }); }
            }
            var tries = new List<string>();
            var parts = url.AbsolutePath.Trim('/').Split('/');
            if (url.Host is "github.com" or "www.github.com" && parts.Length >= 2 && !url.AbsolutePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                var project = $"{parts[0]}/{parts[1].Replace(".git", "")}";
                tries.Add($"https://github.com/{project}/releases/latest/download/manifest.json");
                tries.Add($"https://raw.githubusercontent.com/{project}/main/manifest.json");
                tries.Add($"https://raw.githubusercontent.com/{project}/master/manifest.json");
            }
            // The page of a file on GitHub, not the file itself.
            else if (url.Host is "github.com" or "www.github.com" && parts.Length > 4 && parts[2] == "blob") tries.Add($"https://raw.githubusercontent.com/{parts[0]}/{parts[1]}/{string.Join('/', parts[3..])}");
            else tries.Add(url.ToString());

            string? detail = null;
            foreach (var t in tries)
            {
                List<JsonObject> found;
                try { found = (await FetchManifest(http, t, ct)).Where(p => Str(p, "guid") != null && p["versions"] is JsonArray { Count: > 0 }).ToList(); }
                catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException or TaskCanceledException && !ct.IsCancellationRequested) { detail = UpdateCheck.Explain(ex); continue; }
                if (found.Count == 0) continue;
                // Other servers use the same format for their own plugins, which do not run here. Theirs ask for version 10 or later.
                if (found.All(p => ((JsonArray)p["versions"]!).OfType<JsonObject>().All(v => PluginManager.Compare(Str(v, "targetAbi"), "10.0") >= 0)))
                    return Results.BadRequest(new { error = "Ce dépôt est fait pour un autre serveur : ses plugins ne fonctionnent pas dans Athenaeum." });
                var list = Repositories(settings);
                var known = list.FirstOrDefault(r => r.Url == t);
                var repo = known ?? new PluginRepository(string.IsNullOrWhiteSpace(input.Name) ? Str(found[0], "owner") ?? new Uri(t).Host : input.Name.Trim(), t);
                if (known == null) settings.Save(new Dictionary<string, string> { ["plugins.repositories"] = JsonSerializer.Serialize(list.Append(repo), JsonOpts) });
                return Results.Ok(new { repository = repo, already = known != null, plugins = found.Select(p => Str(p, "name")) });
            }
            return Results.BadRequest(new { error = "Aucun plugin trouvé à cette adresse.", detail });
        });

        // Every repository's manifest: [{ guid, name, description, overview, owner, category, imageUrl, versions: [...] }].
        admin.MapGet("/catalog", async (SettingsService settings, IHttpClientFactory http, PluginManager pm, AppOptions o, CancellationToken ct) =>
        {
            var installed = pm.Installed();
            var result = new List<object>();
            var errors = new List<object>();
            foreach (var repo in Repositories(settings))
            {
                try
                {
                    var manifest = await FetchManifest(http, repo.Url, ct);
                    foreach (var p in manifest)
                    {
                        var guid = Str(p, "guid") ?? "";
                        var versions = p["versions"] is JsonArray va ? va.OfType<JsonObject>().Select(v => new
                        {
                            version = Str(v, "version"), changelog = Str(v, "changelog"), targetAbi = Str(v, "targetAbi"), timestamp = Str(v, "timestamp"),
                        }).Where(v => v.version != null).ToList() : [];
                        var mine = installed.FirstOrDefault(i => string.Equals(i.Id, guid, StringComparison.OrdinalIgnoreCase));
                        result.Add(new
                        {
                            repository = repo.Url, repositoryName = repo.Name, guid, name = Str(p, "name"), description = Str(p, "description"), overview = Str(p, "overview"),
                            owner = Str(p, "owner"), category = Str(p, "category"), texts = Texts(p), imageUrl = Str(p, "imageUrl"), versions,
                            installedVersion = mine?.Version,
                        });
                    }
                }
                catch (Exception ex) { errors.Add(new { repository = repo.Url, error = UpdateCheck.Explain(ex) }); }
            }
            return Results.Ok(new { plugins = result, errors });
        });

        // Newer versions of the installed plugins, recognized by their id. Asked again after an hour, or at once with ?refresh=true.
        admin.MapGet("/updates", async (SettingsService settings, IHttpClientFactory http, PluginManager pm, AppOptions o, CancellationToken ct, bool refresh = false) =>
        {
            var repos = Repositories(settings);
            var key = string.Join('\n', repos.Select(r => r.Url));
            if (refresh || _found.Key != key || DateTime.UtcNow - _found.At > TimeSpan.FromHours(1))
            {
                var all = new List<(string Repository, JsonObject Plugin)>();
                var errors = new List<object>();
                foreach (var repo in repos)
                    try { all.AddRange((await FetchManifest(http, repo.Url, ct)).Select(p => (repo.Url, p))); }
                    catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { errors.Add(new { repository = repo.Url, error = UpdateCheck.Explain(ex) }); }
                _found = (key, DateTime.UtcNow, all, errors);
            }
            var updates = new List<PluginUpdate>();
            foreach (var mine in pm.Installed().Where(i => !i.BuiltIn && !i.PendingRemoval))
            {
                var have = mine.PendingVersion ?? mine.Version;
                // The newest one that runs on this server; failing that, the newest, with the server version it asks for.
                // A plugin is updated from the repository it comes from: another one cannot slip in a plugin with the same id.
                var home = repos.Any(r => r.Url == mine.Repository) ? mine.Repository : null;
                var newer = _found.All.Where(x => (home == null || x.Repository == home) && string.Equals(Str(x.Plugin, "guid"), mine.Id, StringComparison.OrdinalIgnoreCase) && x.Plugin["versions"] is JsonArray)
                    .SelectMany(x => ((JsonArray)x.Plugin["versions"]!).OfType<JsonObject>().Select((v, i) => (x.Repository, V: v, Version: Str(v, "version") ?? "", Need: Str(v, "targetAbi"),
                        // The other languages of a manifest tell of its newest version, the first of the list.
                        Changelogs: i > 0 ? null : Texts(x.Plugin)?.Where(l => l.Value.ContainsKey("changelog")).ToDictionary(l => l.Key, l => l.Value["changelog"]))))
                    .Where(x => PluginManager.Compare(x.Version, have) > 0)
                    .OrderBy(x => PluginManager.Compare(x.Need, PluginManager.ServerVersion) > 0).ThenByDescending(x => x.Version, Comparer<string>.Create(PluginManager.Compare)).ToList();
                if (newer.Count == 0) continue;
                var n = newer[0];
                updates.Add(new PluginUpdate(mine.Id, mine.Name, have, n.Version, n.Repository, Str(n.V, "changelog"), PluginManager.Compare(n.Need, PluginManager.ServerVersion) > 0 ? n.Need : null, n.Changelogs));
            }
            return Results.Ok(new { checkedAt = _found.At, updates, errors = _found.Errors });
        });

        admin.MapPost("/install", async (PluginInstallInput input, SettingsService settings, IHttpClientFactory http, PluginManager pm, AppOptions o, CancellationToken ct) =>
        {
            if (!Repositories(settings).Any(r => r.Url == input.Repository)) return Results.BadRequest(new { error = "Dépôt inconnu." });
            var manifest = await FetchManifest(http, input.Repository, ct);
            var p = manifest.FirstOrDefault(x => string.Equals(Str(x, "guid"), input.Guid, StringComparison.OrdinalIgnoreCase));
            var v = (p?["versions"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(x => Str(x, "version") == input.Version);
            if (v != null && PluginManager.Compare(Str(v, "targetAbi"), PluginManager.ServerVersion) > 0)
                return Results.BadRequest(new { error = "Ce plugin demande une version plus récente d'Athenaeum Server.", need = Str(v, "targetAbi") });
            if (p == null || v == null || Str(v, "sourceUrl") is not { } source) return Results.BadRequest(new { error = "Version introuvable dans le dépôt." });
            using var client = http.CreateClient();
            client.Timeout = TimeSpan.FromMinutes(2);
            client.MaxResponseContentBufferSize = PluginManager.LargestZip;
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", Metadata.ProviderBase.UserAgent);
            var bytes = await client.GetByteArrayAsync(source, ct);
            // The manifest carries the SHA-256 of the zip, or only its MD5 (older ones).
            if (Str(v, "sha256") is { Length: > 0 } sha && !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), sha, StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest(new { error = "Somme de contrôle incorrecte : téléchargement refusé." });
            if (Str(v, "checksum") is { Length: > 0 } sum && !string.Equals(Convert.ToHexString(MD5.HashData(bytes)), sum, StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest(new { error = "Somme de contrôle incorrecte : téléchargement refusé." });
            using var ms = new MemoryStream(bytes);
            var folder = $"{Safe(Str(p, "name") ?? input.Guid)}_{Safe(input.Version)}";
            return Installed(pm.InstallZip(folder, ms, new PluginMeta(input.Guid, Str(p, "name") ?? folder, input.Version, input.Repository, Str(p, "description"))));
        });
    }

    private static (string? Key, DateTime At, List<(string Repository, JsonObject Plugin)> All, List<object> Errors) _found = (null, default, [], []);

    private static IResult Installed(PluginInstallResult r) => r.Error == null
        ? Results.Ok(new { restartRequired = true, id = r.Id, name = r.Name, version = r.Version, previous = r.Previous })
        : Results.BadRequest(new { error = r.Error, need = r.Need });

    private static string Safe(string s) => new(s.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray());
    private static string? Str(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : o[key]?.ToString();

    /// <summary>What a manifest says of a plugin in other languages: "texts": { "fr": { "overview": "…", "description": "…", "changelog": "…" } }.</summary>
    private static Dictionary<string, Dictionary<string, string>>? Texts(JsonObject p) => p["texts"] is not JsonObject all ? null
        : all.Where(l => l.Key.Length is >= 2 and <= 7 && l.Value is JsonObject).Take(40).ToDictionary(l => l.Key, l => new[] { "overview", "description", "changelog" }
            .Select(k => (k, v: ((JsonObject)l.Value!)[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null)).Where(x => x.v is { Length: > 0 }).ToDictionary(x => x.k, x => x.v!));

    private static List<PluginRepository> Repositories(SettingsService settings)
    {
        try { return JsonSerializer.Deserialize<List<PluginRepository>>(settings.Get("plugins.repositories"), JsonOpts) ?? []; }
        catch (JsonException) { return []; }
    }

    private static async Task<List<JsonObject>> FetchManifest(IHttpClientFactory http, string url, CancellationToken ct)
    {
        using var client = http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(20);
        client.MaxResponseContentBufferSize = 20 << 20;
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", Metadata.ProviderBase.UserAgent);
        var text = await client.GetStringAsync(url, ct);
        return JsonNode.Parse(text) is JsonArray arr ? arr.OfType<JsonObject>().ToList() : throw new InvalidDataException("Le manifeste n'est pas une liste JSON.");
    }
}

/// <summary>
/// Moves the data, metadata and cache folders chosen in the admin page. Runs at startup, before the
/// database or the log file is opened, from a plan written next to the program.
/// </summary>
public static class Relocator
{
    /// <param name="Backup">The destination may hold another install's files: put them aside first instead of mixing.</param>
    public record Move(string From, string To, string[] Entries, bool Backup = false);

    // Next to the machine configuration (the program folder may be read-only, e.g. /opt on Linux).
    private static string PlanFile => ServerConfig.StateFile("relocate.json");
    private static string LegacyPlanFile => System.IO.Path.Combine(AppContext.BaseDirectory, "relocate.json");
    private static string LogFile => ServerConfig.StateFile("relocate-log.txt");

    public static void Save(List<Move> moves)
    {
        if (File.Exists(LegacyPlanFile)) File.Delete(LegacyPlanFile);
        if (moves.Count == 0) { File.Delete(PlanFile); return; }
        File.WriteAllText(PlanFile, JsonSerializer.Serialize(moves, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static List<Move> Pending()
    {
        foreach (var file in new[] { PlanFile, LegacyPlanFile })
        {
            try { if (File.Exists(file)) return JsonSerializer.Deserialize<List<Move>>(File.ReadAllText(file)) ?? []; }
            catch { }
        }
        return [];
    }

    public static void Run()
    {
        var moves = Pending();
        if (moves.Count == 0) return;
        var log = new StringBuilder($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} moving folders\r\n");
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        foreach (var m in moves)
        {
            try
            {
                if (!Directory.Exists(m.From)) { log.Append($"skip {m.From}: missing\r\n"); continue; }
                // Never mix two servers: a data folder that already has its own database is left alone.
                if (m.Entries is ["*"] && !m.Backup && File.Exists(System.IO.Path.Combine(m.To, "athenaeum.db")))
                {
                    log.Append($"skip {m.From} -> {m.To}: the destination already holds an Athenaeum database, used as it is\r\n");
                    continue;
                }
                Directory.CreateDirectory(m.To);
                var names = m.Entries is ["*"]
                    ? Directory.EnumerateFileSystemEntries(m.From).Select(System.IO.Path.GetFileName).Where(n => n != null).Select(n => n!).ToArray()
                    : m.Entries;
                var backupDir = System.IO.Path.Combine(m.To, $"backup-{stamp}");
                // Replacing another server's data folder: everything it holds goes aside, so that no stray file
                // (a database journal above all) is mixed with the files moved in.
                if (m.Backup && m.Entries is ["*"])
                {
                    foreach (var old in Directory.EnumerateFileSystemEntries(m.To).ToList())
                    {
                        var n = System.IO.Path.GetFileName(old);
                        if (n.StartsWith("backup-", StringComparison.OrdinalIgnoreCase)) continue;
                        Directory.CreateDirectory(backupDir);
                        var aside = System.IO.Path.Combine(backupDir, n);
                        if (File.Exists(old)) File.Move(old, aside); else Directory.Move(old, aside);
                        log.Append($"kept {old} -> {aside}\r\n");
                    }
                }
                foreach (var name in names)
                {
                    var src = System.IO.Path.Combine(m.From, name);
                    var dst = System.IO.Path.Combine(m.To, name);
                    // Never move a folder into itself (new folder inside the old one).
                    if (dst.StartsWith(src + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!File.Exists(src) && !Directory.Exists(src)) continue;
                    if (m.Backup && (File.Exists(dst) || Directory.Exists(dst)))
                    {
                        Directory.CreateDirectory(backupDir);
                        var aside = System.IO.Path.Combine(backupDir, name);
                        if (File.Exists(dst)) File.Move(dst, aside); else Directory.Move(dst, aside);
                        log.Append($"kept {dst} -> {aside}\r\n");
                    }
                    if (File.Exists(src)) { MoveFile(src, dst); log.Append($"file {src} -> {dst}\r\n"); }
                    else { MoveDir(src, dst); log.Append($"dir  {src} -> {dst}\r\n"); }
                }
            }
            catch (Exception ex) { log.Append($"ERROR {m.From} -> {m.To}: {ex.Message}\r\n"); }
        }
        File.AppendAllText(LogFile, log.ToString());
        foreach (var file in new[] { PlanFile, LegacyPlanFile })
            if (File.Exists(file)) File.Move(file, file + ".done", true);
    }

    private static void MoveFile(string src, string dst)
    {
        if (File.Exists(dst)) File.Move(dst, dst + ".bak", true);
        try { File.Move(src, dst); }
        catch (IOException) { File.Copy(src, dst, true); File.Delete(src); }
    }

    private static void MoveDir(string src, string dst)
    {
        if (!Directory.Exists(dst))
        {
            try { Directory.Move(src, dst); return; }
            catch (IOException) { /* another drive: copy below */ }
        }
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.EnumerateFiles(src))
            MoveFile(f, System.IO.Path.Combine(dst, System.IO.Path.GetFileName(f)));
        foreach (var d in Directory.EnumerateDirectories(src))
            MoveDir(d, System.IO.Path.Combine(dst, System.IO.Path.GetFileName(d)));
        Directory.Delete(src, false);
    }
}
