using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using Athenaeum.Plugins;
using AthenaeumServer.Hosting;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Plugins;

public record LoadedPlugin(IPlugin Plugin, string Source, string? Error, string? Folder = null);

/// <summary>meta.json written next to a plugin installed from a repository.</summary>
public record PluginMeta(string Guid, string Name, string Version, string? Repository, string? Description);

/// <summary>
/// plugin.json, in the zip next to the DLL: who the plugin is, readable without loading it. The guid is the plugin's for
/// life (the same as <see cref="IPlugin.Id"/>); a zip with a known guid is an update. targetAbi: the oldest server it runs on.
/// repository: the manifest.json where its new versions come out.
/// </summary>
public record PluginManifest(string Guid, string Name, string Version, string? TargetAbi = null, string? Description = null, string? Owner = null, string? Repository = null);

/// <summary>What an install did. Need: the server version that the plugin asks for, when this one is too old.</summary>
public record PluginInstallResult(string? Error, string? Id = null, string? Name = null, string? Version = null, string? Previous = null, string? Need = null);

/// <summary>A newer version of an installed plugin, found in a repository.</summary>
public record PluginUpdate(string Id, string Name, string Installed, string Version, string Repository, string? Changelog, string? Need, Dictionary<string, string>? Changelogs = null);

/// <summary>One row of the admin "Plugins" page.</summary>
public record InstalledPlugin(string Id, string Name, string Version, string? Description, string Source, string? Folder,
    bool BuiltIn, bool Enabled, bool Loaded, bool PendingRemoval, string? Error, string? Repository, bool HasSettings, string? PendingVersion = null, string? Logo = null);

/// <summary>
/// Loads built-in and external plugins. External plugins live in <c>data/plugins/&lt;Name&gt;/</c>, each in
/// its own load context so their dependencies cannot clash; the contracts assembly and the framework
/// are shared with the server.
/// </summary>
public class PluginManager(string root)
{
    private readonly string _root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
    /// <summary>More than any plugin needs: a zip of a few kilobytes can unpack to a full disk.</summary>
    private const long LargestUnpacked = 1L << 30;
    public const int LargestZip = 300 << 20;

    private const string DisabledMarker = ".disabled";
    private const string DeleteMarker = ".delete";
    /// <summary>When the folder was installed: of two folders with the same plugin, the last one installed is the one wanted.</summary>
    private const string InstalledMarker = ".installed";
    private static readonly System.Text.Json.JsonSerializerOptions MetaJson = new(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly List<LoadedPlugin> _plugins = [];
    public IReadOnlyList<LoadedPlugin> Plugins => _plugins;

    /// <summary>Set when a plugin was installed, removed, enabled or disabled since the server started.</summary>
    public bool RestartRequired { get; set; }

    private static PluginMeta? ReadMeta(string dir)
    {
        var f = Path.Combine(dir, "meta.json");
        try { return File.Exists(f) ? System.Text.Json.JsonSerializer.Deserialize<PluginMeta>(File.ReadAllText(f), MetaJson) : null; }
        catch { return null; }
    }

    private static PluginManifest? ReadManifest(string dir)
    {
        var f = Path.Combine(dir, "plugin.json");
        try { return File.Exists(f) ? System.Text.Json.JsonSerializer.Deserialize<PluginManifest>(File.ReadAllText(f), MetaJson) : null; }
        catch { return null; }
    }

    /// <summary>logo.webp, logo.png or logo.jpg next to the DLL: the square picture on the plugin's card.</summary>
    public static string? LogoFile(string dir) => new[] { "logo.webp", "logo.png", "logo.jpg" }.Select(n => Path.Combine(dir, n)).FirstOrDefault(File.Exists);

    public string? LogoOf(string folder) => ValidFolder(folder, out var dir) ? LogoFile(dir) : null;

    private static string? LogoUrl(string dir, string? version) => LogoFile(dir) == null ? null
        : $"api/admin/plugins/{Uri.EscapeDataString(Path.GetFileName(dir))}/logo?v={Uri.EscapeDataString(version ?? "")}";

    public static string ServerVersion { get; } = Text(typeof(PluginManager).Assembly.GetName().Version);

    /// <summary>"1.2" and "1.2.0.0" are both "1.2.0".</summary>
    public static string Text(Version? v) => v == null ? "?" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}" + (v.Revision > 0 ? $".{v.Revision}" : "");

    /// <summary>-1, 0 or 1; a version that cannot be read is older than any other.</summary>
    public static int Compare(string? a, string? b)
    {
        static Version Parse(string? s) => Version.TryParse((s ?? "").TrimStart('v', 'V').Split('-', '+')[0], out var v)
            ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0)) : new Version(0, 0, 0, 0);
        return Parse(a).CompareTo(Parse(b));
    }

    /// <summary>The names under which a folder's plugins are known: guid when a manifest gives it, and DLL names.</summary>
    private static List<string> Identities(string dir) =>
        new[] { ReadManifest(dir)?.Guid, ReadMeta(dir)?.Guid }.OfType<string>().Concat(Contents(dir).Select(h => h.Name)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The plugins of a folder, read from the files without loading them: DLLs that use the plugin contracts.</summary>
    private static List<(string Name, Version Version)> Contents(string dir)
    {
        var list = new List<(string, Version)>();
        var contracts = typeof(IPlugin).Assembly.GetName().Name;
        foreach (var dll in Directory.GetFiles(dir, "*.dll"))
            try
            {
                using var pe = new PEReader(File.OpenRead(dll));
                if (!pe.HasMetadata) continue;
                var md = pe.GetMetadataReader();
                if (!md.IsAssembly || !md.AssemblyReferences.Any(r => md.GetString(md.GetAssemblyReference(r).Name) == contracts)) continue;
                var a = md.GetAssemblyDefinition();
                list.Add((md.GetString(a.Name), a.Version));
            }
            catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException) { }
        return list;
    }

    private static DateTime InstalledAt(string dir)
    {
        var f = Path.Combine(dir, InstalledMarker);
        try { if (File.Exists(f) && DateTime.TryParse(File.ReadAllText(f), null, System.Globalization.DateTimeStyles.RoundtripKind, out var at)) return at.ToUniversalTime(); }
        catch (IOException) { }
        return Directory.GetCreationTimeUtc(dir);
    }

    /// <summary>
    /// An update is a second folder with the same plugin, as the DLL of the first one is in use until the server stops.
    /// At the next start, before anything is loaded, the older folder goes away.
    /// </summary>
    private void RemoveReplaced(ILogger log)
    {
        var folders = Directory.GetDirectories(_root).Where(d => !File.Exists(Path.Combine(d, DeleteMarker)))
            .Select(d => new { Dir = d, Has = Contents(d), Guid = ReadManifest(d)?.Guid ?? ReadMeta(d)?.Guid, At = InstalledAt(d) }).Where(f => f.Has.Count > 0)
            .OrderByDescending(f => f.At).ThenByDescending(f => f.Has.Max(h => h.Version)).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in folders)
        {
            if (!(f.Guid != null && seen.Contains(f.Guid)) && !f.Has.All(h => seen.Contains(h.Name)))
            {
                seen.UnionWith(f.Has.Select(h => h.Name));
                if (f.Guid != null) seen.Add(f.Guid);
                continue;
            }
            try { Directory.Delete(f.Dir, true); log.LogInformation("Plugin folder replaced by a later install: {Dir}", f.Dir); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.LogWarning(ex, "Old plugin folder could not be removed: {Dir}", f.Dir); }
        }
    }

    /// <summary>The folder of a plugin, found among those that are there: a name from outside is only compared with theirs.</summary>
    private bool ValidFolder(string folder, out string dir)
    {
        dir = Directory.Exists(_root) ? Directory.GetDirectories(_root).FirstOrDefault(d => Path.GetFileName(d) == folder) ?? "" : "";
        return dir.Length > 0;
    }

    public List<InstalledPlugin> Installed()
    {
        var list = _plugins.Where(p => p.Folder == null).Select(p => new InstalledPlugin(p.Plugin.Id.ToString(), p.Plugin.Name, Text(p.Plugin.Version),
            p.Plugin.Description, p.Source, null, true, true, true, false, p.Error, null, p.Plugin.Settings.Count > 0, null, "plugins/metadata.webp")).ToList();
        if (!Directory.Exists(_root)) return list;
        foreach (var dir in Directory.GetDirectories(_root).Order())
        {
            var folder = Path.GetFileName(dir);
            var meta = ReadMeta(dir);
            var enabled = !File.Exists(Path.Combine(dir, DisabledMarker));
            var removal = File.Exists(Path.Combine(dir, DeleteMarker));
            var loaded = _plugins.Where(p => p.Folder == folder).ToList();
            if (loaded.Count == 0)
            {
                var file = Contents(dir).FirstOrDefault();
                var man = ReadManifest(dir);
                list.Add(new InstalledPlugin(man?.Guid ?? meta?.Guid ?? file.Name ?? folder, man?.Name ?? meta?.Name ?? file.Name ?? folder, man?.Version ?? meta?.Version ?? (file.Version == null ? "?" : Text(file.Version)),
                    man?.Description ?? meta?.Description, folder, folder, false, enabled, false, removal, null, meta?.Repository ?? man?.Repository, false, null, LogoUrl(dir, man?.Version)));
            }
            foreach (var p in loaded)
                list.Add(new InstalledPlugin(p.Plugin.Id.ToString(), p.Plugin.Name, Text(p.Plugin.Version), p.Plugin.Description, p.Source, folder,
                    false, enabled, true, removal, p.Error, meta?.Repository ?? ReadManifest(dir)?.Repository, p.Plugin.Settings.Count > 0, null, LogoUrl(dir, Text(p.Plugin.Version))));
        }
        // A newer folder that waits for the restart: shown on the plugin it will replace, not as a second plugin.
        var names = list.Where(p => p.Loaded && p.Folder != null).ToDictionary(p => p.Folder!, p => Identities(Path.Combine(_root, p.Folder!)).Append(p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase));
        foreach (var w in list.Where(p => !p.Loaded && p.Enabled && !p.PendingRemoval).OrderBy(p => InstalledAt(Path.Combine(_root, p.Folder!))).ToList())
        {
            var i = list.FindIndex(p => p.Loaded && p.Folder != null && Identities(Path.Combine(_root, w.Folder!)).Any(names[p.Folder].Contains));
            if (i < 0) continue;
            list[i] = list[i] with { PendingVersion = w.Version };
            list.Remove(w);
        }
        return list;
    }

    public bool SetEnabled(string folder, bool enabled)
    {
        if (!ValidFolder(folder, out var dir)) return false;
        var marker = Path.Combine(dir, DisabledMarker);
        if (enabled) File.Delete(marker); else File.WriteAllText(marker, "");
        RestartRequired = true;
        return true;
    }

    /// <summary>The DLLs are in use until the server stops: the folder is deleted at the next start.</summary>
    public bool Uninstall(string folder)
    {
        if (!ValidFolder(folder, out var dir)) return false;
        var loaded = _plugins.Any(p => p.Folder == folder);
        if (!loaded) { try { Directory.Delete(dir, true); return true; } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        File.WriteAllText(Path.Combine(dir, DeleteMarker), "");
        RestartRequired = true;
        return true;
    }

    /// <summary>Extracts a plugin zip into its own folder.</summary>
    public PluginInstallResult InstallZip(string folder, Stream zip, PluginMeta? meta)
    {
        try
        {
            Directory.CreateDirectory(_root);
            folder = SafePath.ToName(folder, "plugin");
            if (!SafePath.IsName(folder)) return new("Fichier zip illisible.");
            var target = Path.Combine(_root, folder);
            using var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Read);
            if (!archive.Entries.Any(e => e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))) return new("Le zip ne contient aucune DLL.");
            if (archive.Entries.Count > 20_000 || archive.Entries.Sum(e => e.Length) > LargestUnpacked) return new("Ce zip est trop gros pour un plugin.");
            PluginManifest? man = null;
            if (archive.Entries.Where(e => e.Name == "plugin.json").OrderBy(e => e.FullName.Length).FirstOrDefault() is { Length: < 1 << 20 } entry)
                try { using var r = entry.Open(); man = System.Text.Json.JsonSerializer.Deserialize<PluginManifest>(r, MetaJson); }
                catch (System.Text.Json.JsonException) { return new("Le plugin.json du zip est illisible."); }
            if (man?.TargetAbi is { Length: > 0 } need && Compare(need, ServerVersion) > 0)
                return new("Ce plugin demande une version plus récente d'Athenaeum Server.", man.Guid, man.Name, man.Version, null, need);
            // In use by the running plugin: the new one goes next to it, and takes its place at the next start.
            if (Directory.Exists(target) && _plugins.Any(p => p.Folder == Path.GetFileName(target))) target += $"_{DateTime.UtcNow:yyyyMMddHHmmss}";
            if (Directory.Exists(target)) Directory.Delete(target, true);
            Directory.CreateDirectory(target);
            // A zip with everything in one top folder is flattened.
            var prefix = archive.Entries.Select(e => e.FullName.Split('/')[0]).Distinct().Count() == 1 && archive.Entries.All(e => e.FullName.Contains('/'))
                ? archive.Entries[0].FullName.Split('/')[0] + "/" : "";
            foreach (var e in archive.Entries.Where(e => !e.FullName.EndsWith('/')))
            {
                var rel = e.FullName[prefix.Length..];
                var dest = Path.GetFullPath(Path.Combine(target, rel));
                if (!dest.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return new("Chemin invalide dans le zip.");
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                e.ExtractToFile(dest, true);
            }
            if (meta != null) File.WriteAllText(Path.Combine(target, "meta.json"), System.Text.Json.JsonSerializer.Serialize(meta, MetaJson));
            File.WriteAllText(Path.Combine(target, InstalledMarker), DateTime.UtcNow.ToString("O"));
            RestartRequired = true;
            var who = Identities(target);
            var before = _plugins.FirstOrDefault(p => p.Folder != null && (who.Contains(p.Plugin.Id.ToString(), StringComparer.OrdinalIgnoreCase)
                || Path.GetFileNameWithoutExtension(p.Source) is var dll && who.Contains(dll, StringComparer.OrdinalIgnoreCase)));
            var file = Contents(target).FirstOrDefault();
            return new(null, man?.Guid ?? meta?.Guid ?? before?.Plugin.Id.ToString(), man?.Name ?? meta?.Name ?? before?.Plugin.Name ?? file.Name ?? folder,
                man?.Version ?? meta?.Version ?? Text(file.Version), before == null ? null : Text(before.Plugin.Version));
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or EndOfStreamException) { return new("Fichier zip illisible."); }
        catch (Exception ex) { return new(ex.Message); }
    }

    public void AddBuiltIn(IPlugin plugin) => _plugins.Add(new LoadedPlugin(plugin, "built-in", null));

    public void LoadExternal(ILogger log)
    {
        if (!Directory.Exists(_root)) { Directory.CreateDirectory(_root); return; }
        RemoveReplaced(log);
        foreach (var dir in Directory.GetDirectories(_root))
        {
            if (File.Exists(Path.Combine(dir, DeleteMarker)))
            {
                try { Directory.Delete(dir, true); log.LogInformation("Plugin folder removed: {Dir}", dir); }
                catch (Exception ex) { log.LogWarning(ex, "Plugin folder could not be removed: {Dir}", dir); }
                continue;
            }
            if (File.Exists(Path.Combine(dir, DisabledMarker))) { log.LogInformation("Plugin disabled: {Dir}", dir); continue; }
            foreach (var dll in Directory.GetFiles(dir, "*.dll"))
            {
                try
                {
                    var ctx = new PluginLoadContext(dll);
                    var asm = ctx.LoadFromAssemblyPath(dll);
                    Type[] types;
                    try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray()!; }
                    foreach (var t in types.Where(t => typeof(IPlugin).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false }))
                    {
                        var plugin = (IPlugin)Activator.CreateInstance(t)!;
                        if (_plugins.Any(p => p.Plugin.Id == plugin.Id)) { log.LogWarning("Plugin {Name} skipped: duplicate id {Id}", plugin.Name, plugin.Id); continue; }
                        _plugins.Add(new LoadedPlugin(plugin, Path.GetRelativePath(_root, dll), null, Path.GetFileName(dir)));
                        log.LogInformation("Plugin loaded: {Name} {Version} from {Dll}", plugin.Name, plugin.Version, dll);
                    }
                }
                catch (Exception ex)
                {
                    log.LogError(ex, "Plugin DLL failed to load: {Dll}", dll);
                }
            }
        }
    }

    public void ConfigureServices(IServiceCollection services)
    {
        foreach (var p in _plugins.ToList())
        {
            try { p.Plugin.ConfigureServices(services); }
            catch (Exception ex) { _plugins[_plugins.IndexOf(p)] = p with { Error = ex.Message }; }
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder routes, ILogger log)
    {
        foreach (var p in _plugins.Where(p => p.Error == null).ToList())
        {
            // On a list of its own, and looked at right away: an address that cannot be made (a plugin written for another server) would stop
            // the whole server later, when it opens.
            var own = new Routes(routes);
            try { p.Plugin.MapEndpoints(own); foreach (var source in own.DataSources) _ = source.Endpoints.Count; foreach (var source in own.DataSources) routes.DataSources.Add(source); }
            catch (Exception ex)
            {
                log.LogError(ex, "Plugin {Name} failed to map endpoints", p.Plugin.Name);
                if (_plugins.IndexOf(p) is >= 0 and var at) _plugins[at] = p with { Error = ex.Message };
            }
        }
    }

    private sealed class Routes(IEndpointRouteBuilder of) : IEndpointRouteBuilder
    {
        public IServiceProvider ServiceProvider => of.ServiceProvider;
        public ICollection<EndpointDataSource> DataSources { get; } = [];
        public IApplicationBuilder CreateApplicationBuilder() => of.CreateApplicationBuilder();
    }

    private sealed class PluginLoadContext(string mainAssembly) : AssemblyLoadContext(isCollectible: false)
    {
        private readonly AssemblyDependencyResolver _resolver = new(mainAssembly);

        protected override Assembly? Load(AssemblyName name)
        {
            // Share the contracts and anything the server already loaded (framework, EF, logging).
            if (name.Name == typeof(IPlugin).Assembly.GetName().Name) return typeof(IPlugin).Assembly;
            var shared = Default.Assemblies.FirstOrDefault(a => a.GetName().Name == name.Name);
            if (shared != null) return shared;
            var path = _resolver.ResolveAssemblyToPath(name);
            return path != null ? LoadFromAssemblyPath(path) : null;
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return path != null ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
        }
    }
}

/// <summary>Plugin settings stored in the Settings table under "plugin:&lt;id&gt;:&lt;key&gt;".</summary>
public class PluginSettingsStore(IDbContextFactory<AppDb> dbf, PluginManager plugins) : IPluginSettings
{
    private Dictionary<string, string>? _cache;
    private readonly Lock _lock = new();

    private Dictionary<string, string> Load()
    {
        lock (_lock)
        {
            if (_cache != null) return _cache;
            using var db = dbf.CreateDbContext();
            return _cache = db.Settings.AsNoTracking().Where(s => s.Key.StartsWith("plugin:")).ToDictionary(s => s.Key, s => s.Value);
        }
    }

    public string? Get(Guid pluginId, string key)
    {
        if (Load().TryGetValue($"plugin:{pluginId}:{key}", out var v) && v.Length > 0) return v;
        return plugins.Plugins.FirstOrDefault(p => p.Plugin.Id == pluginId)?.Plugin.Settings.FirstOrDefault(s => s.Key == key)?.Default;
    }

    public IReadOnlyDictionary<string, string> All(Guid pluginId)
    {
        var prefix = $"plugin:{pluginId}:";
        var plugin = plugins.Plugins.FirstOrDefault(p => p.Plugin.Id == pluginId)?.Plugin;
        var result = new Dictionary<string, string>();
        foreach (var s in plugin?.Settings ?? []) if (s.Default != null) result[s.Key] = s.Default;
        foreach (var (k, v) in Load().Where(kv => kv.Key.StartsWith(prefix))) result[k[prefix.Length..]] = v;
        return result;
    }

    public void Save(Guid pluginId, IDictionary<string, string> values)
    {
        using var db = dbf.CreateDbContext();
        foreach (var (k, v) in values)
        {
            var key = $"plugin:{pluginId}:{k}";
            var row = db.Settings.Find(key);
            if (row == null) db.Settings.Add(new Setting { Key = key, Value = v });
            else row.Value = v;
        }
        db.SaveChanges();
        lock (_lock) _cache = null;
    }
}

/// <summary>data\plugin-data\&lt;plugin id&gt;: created on first use.</summary>
public class PluginStorage(string root) : IPluginStorage
{
    public string Folder(Guid pluginId)
    {
        var dir = Path.Combine(root, pluginId.ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }
}
