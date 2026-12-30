using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using AthenaeumServer.Api;

namespace AthenaeumServer.Hosting;

/// <summary>
/// Commands run by the installers (and usable by hand), so that every installer does the same thing:
/// <code>
///   AthenaeumServer setup     [--data-dir D] [--port N] [--base-url /x] [--metadata-dir D] [--cache-dir D]
///                             [--ffprobe F] [--migrate appsettings.json]... [--service install|skip]
///                             [--firewall localsubnet|any|off|keep] [--start] [--log FILE]
///   AthenaeumServer uninstall [--purge]
///   AthenaeumServer config    path | get KEY | inspect FOLDER
///   AthenaeumServer open      (opens the web interface in the browser)
///   AthenaeumServer --version
/// </code>
/// Exit codes: 0 ok, 1 error, 2 bad arguments, 3 port reserved by Windows, 4 port used by another program,
/// 5 the server did not answer after starting.
/// </summary>
public static class SetupCli
{
    public static readonly string[] Commands = ["setup", "uninstall", "config", "open", "--version", "version", "help", "--help"];
    public static bool Handles(string[] args) => args.Length > 0 && Commands.Contains(args[0], StringComparer.OrdinalIgnoreCase);

    private static StreamWriter? _log;

    public static int Run(string[] args)
    {
        try
        {
            ServerConfig.Init(args);
            // Installers read the output through a pipe in the OEM code page (accents of the French messages).
            if (OperatingSystem.IsWindows() && Console.IsOutputRedirected)
            {
                try
                {
                    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                    var oem = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                    Console.OutputEncoding = oem;
                }
                catch { /* keep the default */ }
            }
            var cmd = args[0].ToLowerInvariant();
            var opts = Parse(args.Skip(1).ToArray());
            if (opts.TryGetValue("log", out var log) && log.Count > 0 && log[0].Length > 0)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(log[0]))!);
                _log = new StreamWriter(log[0], append: true, new UTF8Encoding(false)) { AutoFlush = true };
                _log.WriteLine($"---- {DateTime.Now:yyyy-MM-dd HH:mm:ss} AthenaeumServer {string.Join(' ', args.Select(Quote))}");
            }
            return cmd switch
            {
                "setup" => Setup(opts),
                "uninstall" => Uninstall(opts),
                "config" => Config(args.Skip(1).ToArray()),
                "open" => Open(),
                "--version" or "version" => Print(SystemEndpoints.Version),
                _ => Help(),
            };
        }
        catch (ArgumentException ex) { Err(ex.Message); return 2; }
        catch (Exception ex) { Err(ex.ToString()); return 1; }
        finally { _log?.Dispose(); }
    }

    private static int Help()
    {
        Out("""
            Athenaeum Server
              AthenaeumServer                 start the server
              AthenaeumServer setup [options] write the configuration, register the service (installers use it)
                  --data-dir DIR --metadata-dir DIR --cache-dir DIR --port N --base-url /prefix --ffprobe FILE
                  --migrate OLD-appsettings.json  --service install|skip  --firewall localsubnet|any|off|keep  --start
              AthenaeumServer uninstall [--purge]   remove the service and the firewall rule (--purge: also the data)
              AthenaeumServer config path | get KEY | inspect FOLDER
              AthenaeumServer open            open the web interface
            Configuration file: --config FILE, ATHENAEUM_CONFIG, else
            """ + " " + ServerConfig.FilePath);
        return 0;
    }

    // ------------------------------------------------------------------ setup

    private static int Setup(Dictionary<string, List<string>> o)
    {
        Out($"Athenaeum Server {SystemEndpoints.Version}");
        Out($"Configuration : {ServerConfig.FilePath}");
        var root = ServerConfig.Load();
        var section = ServerConfig.Section(root);
        var fresh = !File.Exists(ServerConfig.FilePath);

        // 1. Settings of an older install (appsettings.json next to the program, before 1.3).
        var sources = new List<string>(Get(o, "migrate"));
        sources.Add(Path.Combine(AppContext.BaseDirectory, "appsettings.previous.json"));
        sources.Add(ServerConfig.ProgramSettings);
        if (OperatingSystem.IsWindows() && WindowsInstall.ServiceDir() is { } serviceDir && !SameDir(serviceDir, AppContext.BaseDirectory))
        {
            sources.Add(Path.Combine(serviceDir, "appsettings.json"));
            sources.Add(Path.Combine(serviceDir, "appsettings.previous.json"));
        }
        foreach (var src in sources.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var n = Migrate(src, root);
            if (n > 0) Out(T("  {0} setting(s) taken from {1}", n, src));
            if (Path.GetFileName(src).Equals("appsettings.previous.json", StringComparison.OrdinalIgnoreCase) && SameDir(Path.GetDirectoryName(src)!, AppContext.BaseDirectory))
                TryMove(src, Path.Combine(AppContext.BaseDirectory, $"appsettings.migrated-{DateTime.Now:yyyyMMdd-HHmmss}.json"));
        }

        // 2. What the installer asked for.
        if (One(o, "data-dir") is { Length: > 0 } dataDir) section["DataDir"] = Path.GetFullPath(dataDir);
        if (One(o, "metadata-dir") is { } metaDir) section["MetadataDir"] = metaDir.Length > 0 ? Path.GetFullPath(metaDir) : "";
        if (One(o, "cache-dir") is { } cacheDir) section["CacheDir"] = cacheDir.Length > 0 ? Path.GetFullPath(cacheDir) : "";
        if (One(o, "base-url") is { } baseUrl) section["BaseUrl"] = NormalizeBase(baseUrl);
        if (One(o, "ffprobe") is { } ff) section["FfprobePath"] = ff;
        if (One(o, "port") is { Length: > 0 } portText)
        {
            if (!int.TryParse(portText, out var p) || p is < 1 or > 65535) throw new ArgumentException(T("Invalid port: {0}", portText));
            root["Urls"] = $"http://0.0.0.0:{p}";
        }
        if (root["Urls"] is null) root["Urls"] = ServerConfig.DefaultUrls;
        if (string.IsNullOrWhiteSpace((string?)section["DataDir"])) section["DataDir"] = ServerConfig.DefaultDataDir();

        var data = (string)section["DataDir"]!;
        Directory.CreateDirectory(data);
        ServerConfig.Save(root);
        var port = ServerConfig.PortOf((string?)root["Urls"]);
        var basePath = (string?)section["BaseUrl"] ?? "";
        Out(T("  data folder: ") + data + (DataFolder.Inspect(data) is { HasDatabase: true } d ? T("  (existing data reused: {0} library(ies), {1} user(s), {2} plugin(s))", d.Libraries, d.Users, d.Plugins) : ""));
        Out($"  port : {port}   Base URL : {(basePath.Length > 0 ? basePath : T("(none)"))}");
        Out(fresh ? T("  configuration created") : T("  configuration updated"));
        if (OperatingSystem.IsWindows())
        {
            WindowsInstall.WriteRegistry(data, port, basePath);
            if (o.ContainsKey("adopt")) WindowsInstall.Adopt(Out);
        }

        var code = 0;
        if (OperatingSystem.IsWindows())
        {
            code = CheckPort(port);
            if (Get(o, "service").FirstOrDefault() != "skip")
            {
                ProtectProgram();
                Protect(data);
                Protect(Path.GetDirectoryName(ServerConfig.FilePath)!);
                InstallService();
            }
            // "keep": an update leaves the rule as it is (the port did not change).
            var fw = One(o, "firewall") ?? "localsubnet";
            if (fw != "keep") Firewall(fw, port, sources.Where(File.Exists).Select(PortFromFile).Append(port).Distinct());
        }
        if (o.ContainsKey("start") && code is 0 or 4)
        {
            if (OperatingSystem.IsWindows()) StartService();
            var ok = WaitHealthy(port, TimeSpan.FromSeconds(60));
            if (ok) Out(T("Athenaeum Server is answering: ") + $"http://localhost:{port}{basePath}");
            else { ReportStartupError(data); code = code == 0 ? 5 : code; }
        }
        return code;
    }

    /// <summary>Copies the values of an old appsettings.json that the machine file does not have yet.</summary>
    private static int Migrate(string file, JsonObject target)
    {
        var src = ServerConfig.Load(file);
        var count = 0;
        var urls = (string?)src["Urls"] ?? (string?)src["urls"];
        if (!string.IsNullOrWhiteSpace(urls) && target["Urls"] is null) { target["Urls"] = urls; count++; }
        if (src["Athenaeum"] is not JsonObject old) return count;
        var section = ServerConfig.Section(target);
        foreach (var (key, value) in old)
        {
            if (value is null || key == "SeedLibraries") continue;
            // Nothing to take from an empty, placeholder or "false" value.
            var empty = value is JsonValue v && (v.TryGetValue<string>(out var s) ? string.IsNullOrWhiteSpace(s) || s.StartsWith("CHANGE-ME", StringComparison.Ordinal) : v.TryGetValue<bool>(out var b) && !b);
            if (empty) continue;
            // The machine file wins when it already has a real value.
            var current = section[key];
            var currentEmpty = current is null || (current is JsonValue cv && cv.TryGetValue<string>(out var cs) && string.IsNullOrWhiteSpace(cs));
            if (!currentEmpty) continue;
            section[key] = value.DeepClone();
            count++;
        }
        return count;
    }

    private static int PortFromFile(string file) => ServerConfig.PortOf((string?)ServerConfig.Load(file)["Urls"]);

    private static string NormalizeBase(string b)
    {
        b = b.Trim().Trim('/');
        return b.Length == 0 ? "" : "/" + b;
    }

    // ------------------------------------------------------------------ Windows service and firewall

    private static int CheckPort(int port)
    {
        var (_, output) = Exec("netsh", "int ipv4 show excludedportrange protocol=tcp");
        foreach (var line in output.Split('\n'))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && int.TryParse(parts[0], out var a) && int.TryParse(parts[1], out var b) && port >= a && port <= b)
            {
                Err(T("Windows reserves ports {0}-{1} (Hyper-V / Docker / WSL): port {2} cannot be used. Choose another one.", a, b, port));
                return 3;
            }
        }
        if (!PortFree(port) && !OwnedByUs(port))
        {
            Err(T("Port {0} is already used by another program.", port));
            return 4;
        }
        return 0;
    }

    private static bool PortFree(int port)
    {
        try { var l = new TcpListener(IPAddress.Any, port); l.Start(); l.Stop(); return true; }
        catch (SocketException) { return false; }
    }

    private static bool OwnedByUs(int port)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            return http.GetStringAsync($"http://127.0.0.1:{port}/api/health").Result.Contains("Athenaeum");
        }
        catch { return false; }
    }

    /// <summary>
    /// The service works as the system itself and loads the plugins of its data folder: whoever can write there can do anything on this machine, and
    /// the key of the sessions is there to read. Windows lets every account of the machine add files under ProgramData and on other drives. From now on:
    /// the system, the administrators, and the person who installs.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void Protect(string dir)
    {
        dir = Path.GetFullPath(dir).TrimEnd('\\');
        if (dir.Length < 4 || dir.StartsWith(@"\\", StringComparison.Ordinal) || !Directory.Exists(dir)) return;
        var plugins = Path.Combine(dir, "plugins");
        // Books kept inside the data folder: others may well read them. Then only what matters is closed.
        if (DataFolder.LibraryFolders(dir).Any(f => (Path.GetFullPath(f) + "\\").StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)))
        {
            Directory.CreateDirectory(plugins);
            Close(plugins, "(OI)(CI)");
            foreach (var f in new[] { "token-secret.txt", "athenaeum.db" }.Select(n => Path.Combine(dir, n)).Where(File.Exists)) Close(f, "");
            return;
        }
        Close(dir, "(OI)(CI)");
        // What was put there before follows the folder too, whoever put it.
        Exec("icacls.exe", $"\"{dir}\\*\" /reset /C /Q");
        if (Directory.Exists(plugins))
        {
            Exec("icacls.exe", $"\"{plugins}\" /setowner *S-1-5-32-544 /T /C /Q");
            Exec("icacls.exe", $"\"{plugins}\" /reset /T /C /Q");
        }

        static void Close(string path, string inherit)
        {
            using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
            // By number: their names change with the language of Windows. The system, the administrators.
            var who = new List<string> { "S-1-5-18", "S-1-5-32-544" };
            if (me.User is { } user && !who.Contains(user.Value)) who.Add(user.Value);
            var (code, output) = Exec("icacls.exe", $"\"{path}\" /inheritance:r /grant:r {string.Join(' ', who.Select(s => $"*{s}:{inherit}F"))} /C /Q");
            // Everyone, the signed-in accounts, the users of the machine, those at its keyboard.
            Exec("icacls.exe", $"\"{path}\" /remove:g *S-1-1-0 *S-1-5-11 *S-1-5-32-545 *S-1-5-4 /C /Q");
            if (code != 0) Err($"icacls {path} : {output.Trim()}");
        }
    }

    /// <summary>Program Files is closed already. A program installed elsewhere can be read and started by everybody, and changed by administrators.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ProtectProgram()
    {
        var dir = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\');
        var closed = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(Environment.GetFolderPath).Where(p => p.Length > 0);
        if (dir.Length < 4 || dir.StartsWith(@"\\", StringComparison.Ordinal) || closed.Any(p => (dir + "\\").StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase))) return;
        var (code, output) = Exec("icacls.exe", $"\"{dir}\" /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F *S-1-5-32-545:(OI)(CI)RX /C /Q");
        Exec("icacls.exe", $"\"{dir}\" /remove:g *S-1-1-0 *S-1-5-11 *S-1-5-4 /C /Q");
        if (code != 0) Err($"icacls {dir} : {output.Trim()}");
    }

    private static void InstallService()
    {
        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "AthenaeumServer.exe");
        var name = SystemAdmin.ServiceName;
        var bin = $"\"{exe}\"";
        var exists = Exec("sc.exe", $"query {name}").code == 0;
        var (code, output) = exists
            ? Exec("sc.exe", $"config {name} binPath= \"{bin.Replace("\"", "\\\"")}\" start= delayed-auto DisplayName= \"Athenaeum Server\"")
            : Exec("sc.exe", $"create {name} binPath= \"{bin.Replace("\"", "\\\"")}\" start= delayed-auto DisplayName= \"Athenaeum Server\"");
        if (code != 0) throw new InvalidOperationException($"sc.exe {(exists ? "config" : "create")} : {output.Trim()}");
        Exec("sc.exe", $"description {name} \"Athenaeum Server : BD, mangas, livres, livres audio et podcasts, avec son interface web.\"");
        // Restart after a crash (and after Restart in the admin page).
        Exec("sc.exe", $"failure {name} reset= 86400 actions= restart/5000/restart/10000/restart/60000");
        Exec("sc.exe", $"failureflag {name} 1");
        Out(exists ? T("  Windows service updated") : T("  Windows service created (automatic start)"));
    }

    private static void StartService()
    {
        var (code, output) = Exec("sc.exe", $"start {SystemAdmin.ServiceName}");
        // 1056: already running.
        if (code != 0 && !output.Contains("1056")) Err($"sc.exe start : {output.Trim()}");
    }

    private static void StopService()
    {
        if (Exec("sc.exe", $"query {SystemAdmin.ServiceName}").code != 0) return;
        Exec("net", $"stop {SystemAdmin.ServiceName}");
    }

    private static void Firewall(string mode, int port, IEnumerable<int> oldPorts)
    {
        foreach (var p in oldPorts.Distinct()) Exec("netsh", $"advfirewall firewall delete rule name=\"Athenaeum Server {p}\"");
        Exec("netsh", "advfirewall firewall delete rule name=\"Athenaeum Server\"");
        if (mode is "off" or "no" or "none") { Out(T("  firewall: no rule")); return; }
        var remote = mode == "any" ? "any" : "localsubnet";
        var (code, output) = Exec("netsh", $"advfirewall firewall add rule name=\"Athenaeum Server\" dir=in action=allow protocol=TCP localport={port} remoteip={remote} profile=any");
        Out(code == 0 ? T("  firewall: TCP port {0} open ({1})", port, T(remote == "any" ? "everyone" : "local network")) : T("  firewall: ") + output.Trim());
    }

    // ------------------------------------------------------------------ uninstall

    private static int Uninstall(Dictionary<string, List<string>> o)
    {
        var cfg = ServerConfig.Effective();
        var data = cfg["Athenaeum:DataDir"] is { Length: > 0 } d ? d : ServerConfig.DefaultDataDir();
        if (OperatingSystem.IsWindows())
        {
            StopService();
            Exec("sc.exe", $"delete {SystemAdmin.ServiceName}");
            Firewall("off", 0, [ServerConfig.PortOf(cfg["urls"])]);
            WindowsInstall.ForgetInstall();
            Out(T("Service and firewall rule removed."));
        }
        if (o.ContainsKey("purge"))
        {
            var info = DataFolder.Inspect(data);
            if (info.HasDatabase || info.HasSecret)
            {
                TryDelete(data);
                if (cfg["Athenaeum:MetadataDir"] is { Length: > 0 } meta) { TryDelete(Path.Combine(meta, "thumbs")); TryDelete(Path.Combine(meta, "uploads")); }
                if (cfg["Athenaeum:CacheDir"] is { Length: > 0 } cache) TryDelete(Path.Combine(cache, "pages"));
                Out(T("Data deleted: ") + data);
            }
            TryDelete(ServerConfig.Dir, onlyIfOurs: true);
        }
        return 0;
    }

    private static void TryDelete(string dir, bool onlyIfOurs = false)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            var full = Path.GetFullPath(dir).TrimEnd('\\', '/');
            if (Path.GetPathRoot(full)?.TrimEnd('\\', '/') == full) return; // never a whole drive
            if (onlyIfOurs && Directory.EnumerateFiles(dir).Any(f => !Path.GetFileName(f).StartsWith("athenaeum", StringComparison.OrdinalIgnoreCase)
                && !Path.GetFileName(f).StartsWith("relocate", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(f).StartsWith("setup", StringComparison.OrdinalIgnoreCase)
                && !Path.GetFileName(f).StartsWith("startup", StringComparison.OrdinalIgnoreCase))) return;
            Directory.Delete(dir, true);
        }
        catch (Exception ex) { Err($"{dir} : {ex.Message}"); }
    }

    // ------------------------------------------------------------------ config / open

    private static int Config(string[] args)
    {
        var rest = args.Where(a => a != "--config").ToArray();
        if (rest.Length == 0 || rest[0] == "path") return Print(ServerConfig.FilePath);
        if (rest[0] == "inspect" && rest.Length > 1)
        {
            var i = DataFolder.Inspect(rest[1]);
            return Print(i.HasDatabase ? $"athenaeum-data {i.Summary}" : i.Exists ? "folder" : "missing");
        }
        if (rest[0] == "get" && rest.Length > 1)
        {
            var cfg = ServerConfig.Effective();
            var key = rest[1];
            var value = key.ToLowerInvariant() switch
            {
                "port" => ServerConfig.PortOf(HasUrls(cfg) ? cfg["urls"] : null).ToString(),
                "urls" => HasUrls(cfg) ? cfg["urls"] : ServerConfig.DefaultUrls,
                "datadir" or "athenaeum:datadir" => cfg["Athenaeum:DataDir"] is { Length: > 0 } d ? d : ServerConfig.DefaultDataDir(),
                "url" => $"http://localhost:{ServerConfig.PortOf(cfg["urls"])}{cfg["Athenaeum:BaseUrl"]}",
                _ => cfg[key.Contains(':') ? key : "Athenaeum:" + key],
            };
            return Print(value ?? "");
        }
        throw new ArgumentException("config path | get KEY | inspect FOLDER");
    }

    private static bool HasUrls(IConfiguration c) => !string.IsNullOrWhiteSpace(c["urls"]);

    private static int Open()
    {
        var cfg = ServerConfig.Effective();
        var url = $"http://localhost:{ServerConfig.PortOf(cfg["urls"])}{NormalizeBase(cfg["Athenaeum:BaseUrl"] ?? "")}/";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch
        {
            if (OperatingSystem.IsLinux()) Process.Start("xdg-open", url);
            else if (OperatingSystem.IsMacOS()) Process.Start("open", url);
        }
        return Print(url);
    }

    // ------------------------------------------------------------------ health

    private static bool WaitHealthy(int port, TimeSpan timeout)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            try
            {
                var said = http.GetStringAsync($"http://127.0.0.1:{port}/api/health").Result;
                // The database of an older version is being updated: that takes the time it takes.
                if (said.Contains("\"status\":\"updating\"")) until = DateTime.UtcNow + timeout;
                else if (said.Contains("Athenaeum")) return true;
            }
            catch { }
            if (File.Exists(ServerConfig.StateFile("startup-error.txt")) && File.GetLastWriteTimeUtc(ServerConfig.StateFile("startup-error.txt")) > DateTime.UtcNow.AddMinutes(-2)) return false;
            Thread.Sleep(1000);
        }
        return false;
    }

    private static void ReportStartupError(string data)
    {
        Err(T("The server is not answering."));
        var err = ServerConfig.StateFile("startup-error.txt");
        if (File.Exists(err)) foreach (var l in File.ReadLines(err).Take(30)) Err("  " + l);
        else
        {
            var logs = Path.Combine(data, "logs");
            var last = Directory.Exists(logs) ? new DirectoryInfo(logs).GetFiles("*.log").OrderBy(f => f.LastWriteTimeUtc).LastOrDefault() : null;
            if (last != null) foreach (var l in File.ReadLines(last.FullName).TakeLast(20)) Err("  " + l);
        }
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>
    /// "--key value", "--key=value" or a flag. A value may span several words up to the next "--option":
    /// the .msi passes folders without quotes, so that a trailing backslash cannot swallow the closing quote.
    /// </summary>
    private static Dictionary<string, List<string>> Parse(string[] args)
    {
        var o = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (!a.StartsWith("--", StringComparison.Ordinal)) continue;
            var key = a[2..];
            string? value = null;
            var eq = key.IndexOf('=');
            if (eq >= 0) { value = key[(eq + 1)..]; key = key[..eq]; }
            else
            {
                var words = new List<string>();
                while (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) words.Add(args[++i]);
                if (words.Count > 0) value = string.Join(' ', words);
            }
            if (!o.TryGetValue(key, out var list)) o[key] = list = [];
            if (value != null) list.Add(value.Trim().Trim('"').Trim());
        }
        return o;
    }

    private static IEnumerable<string> Get(Dictionary<string, List<string>> o, string key) => o.TryGetValue(key, out var l) ? l : [];
    private static string? One(Dictionary<string, List<string>> o, string key) => o.TryGetValue(key, out var l) ? l.LastOrDefault() ?? "" : null;

    private static (int code, string output) Exec(string file, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi)!;
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(90_000)) { try { p.Kill(true); } catch { } }
            var text = stdout.Result + stderr.Result;
            _log?.WriteLine($"> {file} {args} -> {p.ExitCode}");
            return (p.ExitCode, text);
        }
        catch (Exception ex) { return (-1, ex.Message); }
    }

    private static bool SameDir(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private static void TryMove(string from, string to) { try { File.Move(from, to, true); } catch { } }
    private static string Quote(string s) => s.Contains(' ') ? $"\"{s}\"" : s;
    private static string T(string english, params object[] values) => SetupTexts.T(english, values);

    private static int Print(string s) { Console.WriteLine(s); _log?.WriteLine(s); return 0; }
    private static void Out(string s) { Console.WriteLine(s); _log?.WriteLine(s); }
    private static void Err(string s) { Console.Error.WriteLine(s); _log?.WriteLine("ERROR " + s); }
}

/// <summary>What an existing folder holds: lets the admin page and the installers reuse an old data folder.</summary>
public static class DataFolder
{
    public record Info(string Path, bool Exists, bool HasDatabase, bool HasSecret, int Libraries, int Users, int Plugins, long DatabaseBytes, DateTime? LastWrite)
    {
        public string Summary => $"{Libraries} bibliothèque(s), {Users} utilisateur(s), {Plugins} plugin(s)";
    }

    public static Info Inspect(string dir)
    {
        try
        {
            dir = System.IO.Path.GetFullPath(dir.Trim());
            if (!SafePath.IsFolder(dir) || !Directory.Exists(dir)) return new(dir, false, false, false, 0, 0, 0, 0, null);
            var db = System.IO.Path.Combine(dir, "athenaeum.db");
            var hasDb = File.Exists(db) && new FileInfo(db).Length > 0;
            int libs = 0, users = 0;
            if (hasDb)
            {
                try
                {
                    using var c = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = db, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
                    c.Open();
                    libs = Count(c, "Libraries");
                    users = Count(c, "Users");
                }
                catch { /* locked or older layout: still an Athenaeum folder */ }
            }
            var pluginsDir = System.IO.Path.Combine(dir, "plugins");
            var plugins = Directory.Exists(pluginsDir) ? Directory.GetDirectories(pluginsDir).Length : 0;
            return new(dir, true, hasDb, File.Exists(System.IO.Path.Combine(dir, "token-secret.txt")), libs, users, plugins,
                hasDb ? new FileInfo(db).Length : 0, hasDb ? File.GetLastWriteTime(db) : null);
        }
        catch { return new(dir, false, false, false, 0, 0, 0, 0, null); }
    }

    /// <summary>The folders of the libraries of that data folder.</summary>
    public static List<string> LibraryFolders(string dir)
    {
        var db = System.IO.Path.Combine(dir, "athenaeum.db");
        var list = new List<string>();
        if (!File.Exists(db)) return list;
        try
        {
            using var c = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = db, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            c.Open();
            using var q = c.CreateCommand();
            q.CommandText = "SELECT Paths FROM Libraries";
            using var r = q.ExecuteReader();
            while (r.Read()) list.AddRange(r.GetString(0).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
        catch (Microsoft.Data.Sqlite.SqliteException) { /* locked or older layout */ }
        return list;
    }

    private static int Count(Microsoft.Data.Sqlite.SqliteConnection c, string table)
    {
        try
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM \"{table}\"";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
        catch { return 0; }
    }
}
