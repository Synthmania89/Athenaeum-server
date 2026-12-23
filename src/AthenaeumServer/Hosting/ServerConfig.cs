using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration.Json;

namespace AthenaeumServer.Hosting;

/// <summary>
/// The machine configuration file: port, Base URL and folders, kept outside the program folder so that
/// installers can replace the program without touching them.
/// <list type="bullet">
/// <item>--config &lt;file&gt; or ATHENAEUM_CONFIG wins.</item>
/// <item>athenaeum.json next to the program: portable install (a zip run as is).</item>
/// <item>Windows: %ProgramData%\Athenaeum Server\athenaeum.json.</item>
/// <item>Linux: /etc/athenaeum/athenaeum.json for a system install (root, or the file exists), else ~/.config/athenaeum/athenaeum.json.</item>
/// </list>
/// Same layout as appsettings.json ("Urls", "Athenaeum": {...}); read after it, before environment variables.
/// </summary>
public static class ServerConfig
{
    public const string FileName = "athenaeum.json";
    public const int DefaultPort = 8100;

    private static string? _path;
    public static string FilePath => _path ??= Resolve(null);
    public static string Dir => Path.GetDirectoryName(FilePath)!;
    /// <summary>appsettings.json shipped with the program: defaults only.</summary>
    public static string ProgramSettings => Path.Combine(AppContext.BaseDirectory, "appsettings.json");

    public static bool IsSystemInstall => !OperatingSystem.IsWindows() && FilePath.StartsWith("/etc/", StringComparison.Ordinal);

    public static void Init(string[] args) => _path = Resolve(args);

    private static string Resolve(string[]? args)
    {
        if (args != null)
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i] is "--config" or "-c" && i + 1 < args.Length) return Path.GetFullPath(args[i + 1]);
                if (args[i].StartsWith("--config=", StringComparison.Ordinal)) return Path.GetFullPath(args[i][9..]);
            }
        var env = Environment.GetEnvironmentVariable("ATHENAEUM_CONFIG");
        if (!string.IsNullOrWhiteSpace(env)) return Path.GetFullPath(env);
        var portable = Path.Combine(AppContext.BaseDirectory, FileName);
        if (File.Exists(portable)) return portable;
        return DefaultPath();
    }

    public static string DefaultPath()
    {
        if (OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Athenaeum Server", FileName);
        const string system = "/etc/athenaeum/" + FileName;
        if (File.Exists(system) || Environment.UserName == "root" || Environment.GetEnvironmentVariable("USER") == "root") return system;
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrWhiteSpace(xdg)) xdg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(xdg, "athenaeum", FileName);
    }

    /// <summary>Default data folder when none is configured.</summary>
    public static string DefaultDataDir()
    {
        // Docker image: the volume.
        if (Environment.GetEnvironmentVariable("ATHENAEUM_DATA") is { Length: > 0 } volume) return Path.GetFullPath(volume);
        if (OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Athenaeum");
        if (IsSystemInstall) return "/var/lib/athenaeum";
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, FileName))) return Path.Combine(AppContext.BaseDirectory, "data");
        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (string.IsNullOrWhiteSpace(xdg)) xdg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        return Path.Combine(xdg, "athenaeum");
    }

    /// <summary>Inserts the machine file right after the last JSON file source (appsettings*.json).</summary>
    public static void AddTo(IConfigurationBuilder config)
    {
        var source = new JsonConfigurationSource { Path = FilePath, Optional = true, ReloadOnChange = false };
        source.ResolveFileProvider();
        var last = -1;
        for (var i = 0; i < config.Sources.Count; i++)
            if (config.Sources[i] is JsonConfigurationSource) last = i;
        if (last >= 0) config.Sources.Insert(last + 1, source);
        else config.Sources.Add(source);
    }

    /// <summary>The effective configuration as the server sees it (program defaults, machine file, environment).</summary>
    public static IConfigurationRoot Effective() =>
        AddEnv(new ConfigurationBuilder().AddJsonFile(ProgramSettings, optional: true)).Build();

    private static IConfigurationBuilder AddEnv(IConfigurationBuilder b)
    {
        AddTo(b);
        return b.AddEnvironmentVariables();
    }

    public static bool HasExplicitUrls(IConfiguration c) =>
        !string.IsNullOrWhiteSpace(c["urls"]) || !string.IsNullOrWhiteSpace(c["http_ports"]) ||
        !string.IsNullOrWhiteSpace(c["https_ports"]) || c.GetSection("Kestrel:Endpoints").Exists();

    public static string DefaultUrls => $"http://0.0.0.0:{DefaultPort}";

    /// <summary>First port found in a Urls value ("http://0.0.0.0:8100;http://[::]:8100").</summary>
    public static int PortOf(string? urls)
    {
        if (string.IsNullOrWhiteSpace(urls)) return DefaultPort;
        foreach (var part in urls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = part.LastIndexOf(':');
            if (colon > 0 && int.TryParse(part[(colon + 1)..].TrimEnd('/'), out var p)) return p;
        }
        return DefaultPort;
    }

    // ------------------------------------------------------------------ editing the file

    private static readonly JsonDocumentOptions ReadOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static JsonObject Load(string? path = null)
    {
        path ??= FilePath;
        try { return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path), documentOptions: ReadOptions) as JsonObject ?? new JsonObject() : new JsonObject(); }
        catch (JsonException) { return new JsonObject(); }
    }

    public static JsonObject Section(JsonObject root)
    {
        if (root["Athenaeum"] is not JsonObject section) root["Athenaeum"] = section = new JsonObject();
        return section;
    }

    public static void Save(JsonObject root, string? path = null)
    {
        path ??= FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
        // It may hold the token secret: not readable by other accounts.
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        File.Move(tmp, path, true);
    }

    /// <summary>Changes the "Athenaeum" section of the machine file, keeping everything else.</summary>
    public static void Update(Action<JsonObject> change)
    {
        var root = Load();
        change(Section(root));
        Save(root);
    }

    public static bool Writable()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                using var _ = File.Open(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                return true;
            }
            Directory.CreateDirectory(Dir);
            var probe = Path.Combine(Dir, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    /// <summary>Folder for small server-owned files (relocation plan, startup error): next to the machine file.</summary>
    public static string StateFile(string name)
    {
        try { Directory.CreateDirectory(Dir); return Path.Combine(Dir, name); }
        catch { return Path.Combine(AppContext.BaseDirectory, name); }
    }
}
