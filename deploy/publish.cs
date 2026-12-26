#:property PublishAot=false
// Prepares what is published: a new number for the server, a plugin alone, the list of checksums. On Windows, Linux or a Mac, with the .NET 10 SDK:
//
//   dotnet run --file deploy/publish.cs version 2.8.4                 writes the new number everywhere, and opens its part of CHANGELOG.md
//   dotnet run --file deploy/publish.cs plugin Athenaeum.Requests     a plugin of this project that has a new version (several at once: name them all)
//   dotnet run --file deploy/publish.cs sums                          SHA256SUMS.txt of everything in the latest release, the Android app included
//   dotnet run --file deploy/publish.cs sums <folder>                 SHA256SUMS.txt of the files of a folder
//
// The files to put in the release are then in dist/upload. Nothing is sent: you commit, and you drop the files on the page of the release, yourself.

using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

var pretty = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
Console.OutputEncoding = Encoding.UTF8;
using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
web.DefaultRequestHeaders.UserAgent.ParseAdd("Athenaeum-publish");
try
{
    var root = Directory.GetCurrentDirectory();
    while (!File.Exists(Path.Combine(root, "AthenaeumServer.slnx"))) root = Path.GetDirectoryName(root) ?? throw new Stop("Run this inside the folder of the project.");
    Directory.SetCurrentDirectory(root);
    switch (args.FirstOrDefault())
    {
        case "version" when args.Length == 2: NewVersion(args[1].TrimStart('v')); return 0;
        case "plugin" when args.Length > 1: await Plugins(args[1..]); return 0;
        case "sums" when args.Length == 1: await SumsOfRelease(); return 0;
        case "sums" when args.Length == 2: SumsOfFolder(args[1]); return 0;
        default:
            Console.WriteLine("""
                dotnet run --file deploy/publish.cs version 2.8.4
                dotnet run --file deploy/publish.cs plugin Athenaeum.Requests
                dotnet run --file deploy/publish.cs sums [folder]
                """);
            return 2;
    }
}
catch (Stop ex) { Console.Error.WriteLine(ex.Message); return 1; }
catch (HttpRequestException ex) { Console.Error.WriteLine($"GitHub does not answer: {ex.Message}"); return 1; }

void NewVersion(string to)
{
    const string project = "src/AthenaeumServer/AthenaeumServer.csproj";
    var from = XDocument.Load(project).Descendants("Version").First().Value.Trim();
    if (!Regex.IsMatch(to, @"^\d+\.\d+\.\d+$") || Version.Parse(to) <= Version.Parse(from)) throw new Stop($"The server is at {from}: the next number is higher, such as {Version.Parse(from).Major}.{Version.Parse(from).Minor}.{Version.Parse(from).Build + 1}.");
    void Change(string file, string before, string after, int times)
    {
        var text = File.ReadAllText(file);
        var parts = text.Split(before);
        if (parts.Length == 1) { Console.WriteLine($"Careful: {from} was not found in {file}. Change it by hand."); return; }
        // In package-lock.json, other packages may have the same number: only the first ones are ours.
        var last = times == 0 ? parts.Length - 1 : Math.Min(times, parts.Length - 1);
        File.WriteAllText(file, string.Concat(parts.Select((p, i) => i == 0 ? p : (i <= last ? after : before) + p)));
        Console.WriteLine($"{file}: {last}");
    }
    Change(project, $"<Version>{from}<", $"<Version>{to}<", 1);
    Change("web/package.json", $"\"version\": \"{from}\"", $"\"version\": \"{to}\"", 1);
    Change("web/package-lock.json", $"\"version\": \"{from}\"", $"\"version\": \"{to}\"", 2);
    Change("docs/install.md", from, to, 0);
    var log = File.ReadAllText("CHANGELOG.md");
    var line = log.Contains("\r\n") ? "\r\n" : "\n";
    if (!log.Contains($"## {to}{line}"))
    {
        var at = log.IndexOf("## ", StringComparison.Ordinal);
        File.WriteAllText("CHANGELOG.md", log.Insert(at, string.Join(line, $"## {to}", "", "One sentence that says what this version is about.", "", "**New**", "- ", "", "**Fixed**", "- ", "", "")));
        Console.WriteLine($"CHANGELOG.md: write what is new under {to}. That text becomes the notes of the release.");
    }
}

async Task Plugins(string[] names)
{
    var repo = Repo();
    var tag = await LatestTag(repo);
    var home = $"https://github.com/{repo}/releases/download/{tag}";
    // What is published now: the plugins that do not change keep their lines, as their zips do not change either.
    var list = JsonNode.Parse(await web.GetStringAsync($"{home}/manifest.json"))!.AsArray();
    var sums = Read(await web.GetStringAsync($"{home}/SHA256SUMS.txt"));
    var up = Path.Combine("dist", "upload");
    if (Directory.Exists(up)) Directory.Delete(up, true);
    Directory.CreateDirectory(up);
    var gone = new List<string>();

    foreach (var name in names)
    {
        var folder = Path.Combine("plugins", name);
        var project = Path.Combine(folder, $"{name}.csproj");
        if (!File.Exists(project)) throw new Stop($"There is no plugins/{name}. The plugins: {string.Join(", ", Directory.GetDirectories("plugins").Where(d => File.Exists(Path.Combine(d, "plugin.json"))).Select(Path.GetFileName).Order())}.");
        var version = XDocument.Load(project).Descendants("Version").First().Value.Trim();
        var info = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "plugin.json")))!.AsObject();
        var id = Text(info, "guid");
        var before = list.OfType<JsonObject>().FirstOrDefault(p => Text(p, "guid").Equals(id, StringComparison.OrdinalIgnoreCase));
        var had = before == null ? "" : Text(before["versions"]?[0], "version");
        if (had != "" && Version.Parse(version) <= Version.Parse(had)) throw new Stop($"{name} {had} is published already. Raise <Version> in plugins/{name}/{name}.csproj, or the servers will not see that there is something new.");

        Console.WriteLine($"{name} {(had == "" ? "(new)" : had + " >")} {version}");
        using (var run = Process.Start(new ProcessStartInfo("dotnet", ["build", project, "-c", "Release", "-nologo", "-v", "quiet", $"-p:PathMap={Path.GetFullPath(".")}=/_"]))!)
        {
            run.WaitForExit();
            if (run.ExitCode != 0) throw new Stop("It does not build: the lines above say where.");
        }

        // The same files as deploy/build-plugins.sh: the DLL, what it needs, the picture, and plugin.json with the version.
        var file = $"{name}-{version}.zip";
        var zip = Path.Combine(up, file);
        var logo = Directory.GetFiles(folder, "logo.*").FirstOrDefault();
        var inside = info.DeepClone().AsObject();
        inside["version"] = version;
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            foreach (var end in new[] { "dll", "deps.json" }) archive.CreateEntryFromFile(Path.Combine(folder, "bin", "Release", "net10.0", $"{name}.{end}"), $"{name}.{end}");
            if (logo != null) archive.CreateEntryFromFile(logo, Path.GetFileName(logo));
            using var s = archive.CreateEntry("plugin.json").Open();
            s.Write(Encoding.UTF8.GetBytes(inside.ToJsonString(pretty)));
        }

        var bytes = File.ReadAllBytes(zip);
        var entry = new JsonObject();
        foreach (var (k, v) in info) if (k is not ("changelog" or "targetAbi")) entry[k] = v?.DeepClone();
        if (logo != null)
        {
            var picture = name + Path.GetExtension(logo);
            entry["imageUrl"] = $"{home}/{picture}";
            var sha = Sha(File.ReadAllBytes(logo));
            if (sums.GetValueOrDefault(picture) != sha)
            {
                if (sums.ContainsKey(picture)) gone.Add(picture);
                File.Copy(logo, Path.Combine(up, picture));
                sums[picture] = sha;
            }
        }
        entry["versions"] = new JsonArray(new JsonObject
        {
            ["version"] = version, ["changelog"] = Text(info, "changelog"), ["targetAbi"] = Text(info, "targetAbi"), ["sourceUrl"] = $"{home}/{file}",
            ["checksum"] = Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant(), ["sha256"] = Sha(bytes), ["timestamp"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
        });
        if (before != null) list[list.IndexOf(before)] = entry; else list.Add((JsonNode)entry);
        foreach (var old in sums.Keys.Where(k => Regex.IsMatch(k, $@"^{Regex.Escape(name)}-[\d.]+\.zip$")).ToList()) { sums.Remove(old); gone.Add(old); }
        sums[file] = Sha(bytes);
    }

    var manifest = Encoding.UTF8.GetBytes(list.ToJsonString(pretty) + "\n");
    File.WriteAllBytes(Path.Combine(up, "manifest.json"), manifest);
    sums["manifest.json"] = Sha(manifest);
    Write(Path.Combine(up, "SHA256SUMS.txt"), sums);
    gone.AddRange(["manifest.json", "SHA256SUMS.txt"]);

    Console.WriteLine($"""

        1. Open https://github.com/{repo}/releases/edit/{tag}
        2. Take away, with the cross next to each: {string.Join(", ", gone)}
        3. Drop everything that is in {Path.GetFullPath(up)}: {string.Join(", ", Directory.GetFiles(up).Select(Path.GetFileName).Order())}
        4. Press Update release, then check it:
           dotnet run --file templates/BlankPlugin/make.cs check https://github.com/{repo}
        """);
}

async Task SumsOfRelease()
{
    // GitHub works out the SHA-256 of each file that it receives: nothing to download.
    var repo = Repo();
    var release = JsonNode.Parse(await web.GetStringAsync($"https://api.github.com/repos/{repo}/releases/latest"))!;
    var sums = new SortedDictionary<string, string>(StringComparer.Ordinal);
    foreach (var a in release["assets"]!.AsArray())
        if (Text(a, "name") is var name && name != "SHA256SUMS.txt") sums[name] = Text(a, "digest") is ['s', 'h', 'a', '2', '5', '6', ':', .. var sha] ? sha : throw new Stop($"GitHub has no SHA-256 for {name} yet. Try again in a minute.");
    var up = Path.Combine("dist", "upload");
    Directory.CreateDirectory(up);
    Write(Path.Combine(up, "SHA256SUMS.txt"), sums);
    Console.WriteLine($"{Path.GetFullPath(Path.Combine(up, "SHA256SUMS.txt"))}: {sums.Count} files of {Text(release, "tag_name")}.\nPut it in place of the old one: https://github.com/{repo}/releases/edit/{Text(release, "tag_name")}");
}

void SumsOfFolder(string folder)
{
    if (!Directory.Exists(folder)) throw new Stop($"There is no folder {folder}.");
    var sums = new SortedDictionary<string, string>(StringComparer.Ordinal);
    foreach (var f in Directory.GetFiles(folder)) if (Path.GetFileName(f) != "SHA256SUMS.txt") { using var s = File.OpenRead(f); sums[Path.GetFileName(f)] = Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant(); }
    Write(Path.Combine(folder, "SHA256SUMS.txt"), sums);
    Console.WriteLine($"{Path.GetFullPath(Path.Combine(folder, "SHA256SUMS.txt"))}: {sums.Count} files.");
}

async Task<string> LatestTag(string repo)
{
    using var r = await web.GetAsync($"https://github.com/{repo}/releases/latest");
    return Regex.Match(r.RequestMessage!.RequestUri!.AbsolutePath, "/tag/(.+)$") is { Success: true } m ? m.Groups[1].Value : throw new Stop("No release is published yet.");
}

// The project that this folder was cloned from.
static string Repo()
{
    try
    {
        using var git = Process.Start(new ProcessStartInfo("git", ["remote", "get-url", "origin"]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        if (Regex.Match(git.StandardOutput.ReadToEnd(), @"github\.com[:/]([\w.-]+/[\w.-]+?)(?:\.git)?\s*$") is { Success: true } m) return m.Groups[1].Value;
    }
    catch (System.ComponentModel.Win32Exception) { }   // no git: a downloaded copy
    return "Synthmania89/Athenaeum-server";
}

static string Text(JsonNode? o, string key) => o?[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : "";
static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
// "<sha-256>  <name>", a line for each file: what sha256sum -c reads.
static SortedDictionary<string, string> Read(string text) => new(text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Select(l => l.Split(' ', 2)).Where(p => p.Length == 2).ToDictionary(p => p[1].TrimStart(' ', '*'), p => p[0]), StringComparer.Ordinal);
static void Write(string file, IDictionary<string, string> sums) => File.WriteAllText(file, string.Concat(sums.Select(x => $"{x.Value}  {x.Key}\n")));

class Stop(string message) : Exception(message);
