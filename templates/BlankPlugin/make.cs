#:property PublishAot=false
// Names your plugin, packs it, and checks what is published. It comes with the .NET 10 SDK: nothing else to install.
//
//   dotnet run --file make.cs name "Moon Phase" "Your name"             once, at the start
//   dotnet run --file make.cs pack                                      the zip, to try it on your server
//   dotnet run --file make.cs pack https://github.com/you/moon-phase    the zip and manifest.json, to publish them
//   dotnet run --file make.cs check https://github.com/you/moon-phase   reads what is published as a server does (any plugin, not only yours)

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

var pretty = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
const string Nobody = "00000000-0000-0000-0000-000000000000";
Console.OutputEncoding = Encoding.UTF8;
try
{
    switch (args.FirstOrDefault())
    {
        case "name" when args.Length is 2 or 3: Rename(args[1].Trim(), args.ElementAtOrDefault(2)?.Trim()); return 0;
        case "pack" when args.Length is 1 or 2: Pack(args.ElementAtOrDefault(1)); return 0;
        case "check" when args.Length == 2: return await Check(args[1]) ? 0 : 1;
        default:
            Console.WriteLine("""
                dotnet run --file make.cs name "Moon Phase" "Your name"
                dotnet run --file make.cs pack [https://github.com/you/moon-phase]
                dotnet run --file make.cs check https://github.com/you/moon-phase
                """);
            return 2;
    }
}
catch (Stop ex) { Console.Error.WriteLine(ex.Message); return 1; }

// ------------------------------------------------------------------------------------------------ name

void Rename(string name, string? owner)
{
    if (!File.Exists("BlankPlugin.csproj")) throw new Stop("This plugin already has its name.");
    if (name.Length == 0 || $"{name}{owner}".IndexOfAny(['"', '\\', '\n']) >= 0) throw new Stop("A name without \" and \\ please.");
    // "Étoile du matin" is EtoileDuMatin in the code, and etoile-du-matin in the addresses.
    var plain = string.Concat(name.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
    var words = Regex.Matches(plain, "[A-Za-z0-9]+").Select(m => m.Value).ToList();
    if (words.Count == 0 || !char.IsAsciiLetter(words[0][0])) throw new Stop("The name must start with a letter from A to Z: it is also the name of the code. You can write it otherwise afterwards, in plugin.json and Plugin.cs.");
    var code = string.Concat(words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
    // A folder of the code cannot have the name of something in it.
    if (code is "Plugin" or "Source" or "Themes" or "Worker" or "System" or "Microsoft" or "Athenaeum") throw new Stop($"\"{name}\" is taken by the code itself: add a word.");
    var address = string.Join('-', words).ToLowerInvariant();
    var id = Guid.NewGuid().ToString();
    foreach (var file in Mine().ToList())
    {
        var text = File.ReadAllText(file);
        var after = text.Replace(Nobody, id).Replace("Blank Plugin", name).Replace("BlankPlugin", code).Replace("blank-plugin", address);
        if (!string.IsNullOrEmpty(owner) && Path.GetFileName(file) == "plugin.json") after = after.Replace("\"Your name\"", JsonSerializer.Serialize(owner, pretty));
        if (after != text) File.WriteAllText(file, after);
        var to = Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileName(file).Replace("BlankPlugin", code).Replace("blank-plugin", address));
        if (to != file) File.Move(file, to);
    }
    Console.WriteLine($"{name}: {code}.csproj, id {id}, addresses under /api/plugins/{address}/.");
    Console.WriteLine("Next: dotnet run --file make.cs pack");
}

// The files that can hold the name: not the tool, not what was built.
IEnumerable<string> Mine() => Directory.EnumerateFiles(".", "*", SearchOption.AllDirectories)
    .Where(f => !Path.GetRelativePath(".", f).Split('/', '\\')[..^1].Any(d => d is "bin" or "obj" or "dist" or "lib" || d.StartsWith('.')))
    .Where(f => Path.GetExtension(f) is ".cs" or ".csproj" or ".json" or ".js" or ".css" or ".md" && Path.GetFileName(f) != "make.cs");

// ------------------------------------------------------------------------------------------------ pack

void Pack(string? address)
{
    var project = Directory.GetFiles(".", "*.csproj") is [var one] ? one : throw new Stop("Run this in the folder of your plugin, the one with its .csproj.");
    var name = Path.GetFileNameWithoutExtension(project);
    var version = XDocument.Load(project).Descendants("Version").FirstOrDefault()?.Value.Trim() ?? "";
    if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+$")) throw new Stop($"<Version> in {name}.csproj must look like 1.0.0.");
    JsonObject info;
    try { info = JsonNode.Parse(File.ReadAllText("plugin.json"))!.AsObject(); }
    catch (Exception ex) when (ex is JsonException or InvalidOperationException) { throw new Stop($"plugin.json is not valid: {ex.Message}"); }

    var id = Text(info, "guid");
    if (id == Nobody) throw new Stop("Give your plugin its name first: dotnet run --file make.cs name \"Moon Phase\" \"Your name\"");
    if (!Guid.TryParse(id, out _)) throw new Stop("\"guid\" in plugin.json is not an id.");
    if (!Mine().Any(f => f.EndsWith(".cs") && File.ReadAllText(f).Contains(id, StringComparison.OrdinalIgnoreCase))) throw new Stop("The \"guid\" of plugin.json is not the one of Plugin.cs. They must be the same.");
    if (Text(info, "name") == "") throw new Stop("\"name\" is missing in plugin.json.");
    if (!Version.TryParse(Text(info, "targetAbi"), out var needs) || needs.Major >= 10) throw new Stop("\"targetAbi\" in plugin.json is the oldest Athenaeum Server that it runs on, such as 2.8.0.");

    // Where it is published. It is kept in plugin.json, so it is given once.
    if (address != null)
    {
        address = address.Trim().TrimEnd('/');
        if (!Uri.TryCreate(address, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) throw new Stop("The address starts with https://");
        info["repository"] = Project(address) is { } p ? $"https://github.com/{p}/releases/latest/download/manifest.json"
            : address.EndsWith("/manifest.json") ? address : $"{address}/manifest.json";
        File.WriteAllText("plugin.json", info.ToJsonString(pretty) + "\n");
    }
    var home = Text(info, "repository");

    var built = Path.Combine("obj", "pack");
    if (Directory.Exists(built)) Directory.Delete(built, true);
    using (var run = Process.Start(new ProcessStartInfo("dotnet", ["publish", project, "-c", "Release", "-o", built, "-nologo", "-v", "quiet"]))!)
    {
        run.WaitForExit();
        if (run.ExitCode != 0) throw new Stop("It does not build yet: the lines above say where.");
    }

    // The zip: the DLL and what it needs, the picture, and plugin.json with the version.
    Directory.CreateDirectory("dist");
    var file = $"{name}-{version}.zip";
    var zip = Path.Combine("dist", file);
    var before = File.Exists(zip) ? Sha(File.ReadAllBytes(zip)) : null;
    var logo = new[] { "logo.webp", "logo.png", "logo.jpg" }.FirstOrDefault(File.Exists);
    var inside = info.DeepClone().AsObject();
    inside["version"] = version;
    if (home == "") inside.Remove("repository");
    using (var stream = File.Create(zip))
    using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
    {
        void Add(string at, byte[] bytes)
        {
            var e = archive.CreateEntry(at.Replace('\\', '/'), CompressionLevel.Optimal);
            e.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);   // the same files always give the same zip
            using var s = e.Open();
            s.Write(bytes);
        }
        foreach (var f in Directory.EnumerateFiles(built, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            if (Path.GetFileName(f) != "Athenaeum.Plugins.dll" && !f.EndsWith(".pdb") && !f.EndsWith(".runtimeconfig.json")) Add(Path.GetRelativePath(built, f), File.ReadAllBytes(f));
        if (logo != null) Add(logo, File.ReadAllBytes(logo));
        Add("plugin.json", Encoding.UTF8.GetBytes(inside.ToJsonString(pretty)));
    }
    var sha = Sha(File.ReadAllBytes(zip));
    Console.WriteLine($"dist/{file}\n  SHA-256 {sha}");
    Console.WriteLine("Try it: Administration > Plugins > Install a .zip, then restart the server.");
    if (home == "") { Console.WriteLine("To publish it, give the address of its GitHub project: dotnet run --file make.cs pack https://github.com/you/your-plugin"); return; }

    // The list that servers read. Older versions stay in it, for older servers.
    var github = Project(home);
    var folder = github != null ? $"https://github.com/{github}/releases/download/v{version}" : home[..home.LastIndexOf('/')];
    var list = Path.Combine("dist", "manifest.json");
    var old = new List<JsonNode>();
    if (File.Exists(list))
        try { old = (JsonNode.Parse(File.ReadAllText(list)) as JsonArray)?.OfType<JsonObject>().FirstOrDefault(p => Text(p, "guid") == id)?["versions"]?.AsArray().OfType<JsonNode>().ToList() ?? []; }
        catch (JsonException) { }
    if (before != null && before != sha) Console.WriteLine($"Careful: {version} was already packed, and it is different now. If that one is published, raise <Version> in {name}.csproj and pack again.");
    var entry = new JsonObject { ["guid"] = id };
    foreach (var k in new[] { "name", "overview", "description", "owner", "category" }) if (Text(info, k) != "") entry[k] = Text(info, k);
    if (info["texts"] is JsonObject texts) entry["texts"] = texts.DeepClone();
    if (logo != null)
    {
        var picture = name + Path.GetExtension(logo);
        File.Copy(logo, Path.Combine("dist", picture), true);
        entry["imageUrl"] = $"{folder}/{picture}";
    }
    var versions = new JsonArray(new JsonObject
    {
        ["version"] = version, ["changelog"] = Text(info, "changelog"), ["targetAbi"] = Text(info, "targetAbi"), ["sourceUrl"] = $"{folder}/{file}", ["sha256"] = sha,
        ["timestamp"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
    });
    foreach (var v in old.Where(v => Text(v, "version") != version).OrderByDescending(v => Version.TryParse(Text(v, "version"), out var x) ? x : new Version())) versions.Add(v.DeepClone());
    entry["versions"] = versions;
    File.WriteAllText(list, new JsonArray(entry).ToJsonString(pretty) + "\n");

    Console.WriteLine($"dist/manifest.json, for {home}");
    Console.WriteLine(github != null
        ? $"Publish: a release with the tag v{version} on https://github.com/{github}, with everything of dist/ that is about {version}: the zip, manifest.json{(logo != null ? " and the picture" : "")}."
        : $"Publish: put the zip, manifest.json{(logo != null ? " and the picture" : "")} of dist/ at {folder}/");
    Console.WriteLine($"Then: dotnet run --file make.cs check {(github != null ? $"https://github.com/{github}" : home)}");
}

// ------------------------------------------------------------------------------------------------ check

async Task<bool> Check(string address)
{
    using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
    web.DefaultRequestHeaders.UserAgent.ParseAdd("Athenaeum-plugin-check");
    // The same places as a server, in the same order.
    var tries = Project(address) is { } p && !address.EndsWith(".json")
        ? new[] { $"https://github.com/{p}/releases/latest/download/manifest.json", $"https://raw.githubusercontent.com/{p}/main/manifest.json", $"https://raw.githubusercontent.com/{p}/master/manifest.json" } : [address];
    JsonArray? list = null;
    foreach (var t in tries)
    {
        try { list = JsonNode.Parse(File.Exists(t) ? File.ReadAllText(t) : await web.GetStringAsync(t)) as JsonArray ?? throw new JsonException("it is not a list: it must start with ["); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or InvalidOperationException) { Console.WriteLine($"{t}\n  {ex.Message}"); continue; }
        Console.WriteLine(t);
        break;
    }
    if (list == null) { Console.WriteLine("No list of plugins there. The release must be published, not a draft, with a file named manifest.json."); return false; }

    var good = list.Count > 0;
    if (!good) Console.WriteLine("The list is empty.");
    foreach (var plugin in list.OfType<JsonObject>())
    {
        var wrong = new List<string>();
        var id = Text(plugin, "guid");
        if (!Guid.TryParse(id, out _)) wrong.Add("\"guid\" is missing, or is not an id");
        var newest = (plugin["versions"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault();
        var version = newest == null ? "" : Text(newest, "version");
        if (newest == null || version == "") wrong.Add("it has no version");
        else
        {
            if (plugin["versions"]!.AsArray().OfType<JsonObject>().Any(v => Version.TryParse(Text(v, "version"), out var a) && Version.TryParse(version, out var b) && a > b)) wrong.Add("the newest version must be the first of \"versions\"");
            if (Version.TryParse(Text(newest, "targetAbi"), out var abi) && abi.Major >= 10) wrong.Add("\"targetAbi\" is not a version of Athenaeum Server");
            var source = Text(newest, "sourceUrl");
            try
            {
                var bytes = File.Exists(source) ? File.ReadAllBytes(source) : await web.GetByteArrayAsync(source);
                var sha = Sha(bytes);
                var said = Text(newest, "sha256");
                if (said == "" && Text(newest, "checksum") == "") wrong.Add($"no \"sha256\": nothing proves that the zip is the right one. It is {sha}");
                if (said != "" && !said.Equals(sha, StringComparison.OrdinalIgnoreCase)) wrong.Add($"the zip is not the one of the list, a server will refuse it. \"sha256\" says {said}, the zip is {sha}. Publish the zip and the manifest.json of the same pack");
                if (Text(newest, "checksum") is { Length: > 0 } md5 && !md5.Equals(Convert.ToHexString(MD5.HashData(bytes)), StringComparison.OrdinalIgnoreCase)) wrong.Add("\"checksum\", the MD5, is not the one of the zip: a server will refuse it");
                using var zip = new ZipArchive(new MemoryStream(bytes));
                if (!zip.Entries.Any(e => e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))) wrong.Add("there is no DLL in the zip");
                if (zip.Entries.Where(e => e.Name == "plugin.json").MinBy(e => e.FullName.Length) is { } entry)
                {
                    using var r = new StreamReader(entry.Open());
                    var inside = JsonNode.Parse(await r.ReadToEndAsync());
                    if (!Text(inside, "guid").Equals(id, StringComparison.OrdinalIgnoreCase)) wrong.Add($"the plugin in the zip has another id: {Text(inside, "guid")}");
                    if (Text(inside, "version") != version) wrong.Add($"the list says {version}, the zip holds {Text(inside, "version")}");
                }
                else wrong.Add("there is no plugin.json in the zip");
            }
            catch (InvalidDataException) { wrong.Add($"{source} is not a zip"); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException) { wrong.Add($"the zip is not there: {source} ({ex.Message})"); }
        }
        Console.WriteLine($"{(wrong.Count == 0 ? "OK   " : "WRONG")} {Text(plugin, "name")} {version}");
        foreach (var w in wrong) Console.WriteLine($"      - {w}.");
        good &= wrong.Count == 0;
    }
    return good;
}

// ------------------------------------------------------------------------------------------------ tools

static string Text(JsonNode? o, string key) => o?[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : "";
static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
/// "you/moon-phase", from any address of a GitHub project.
static string? Project(string address) => Regex.Match(address, @"^https?://(?:www\.)?github\.com/([\w.-]+)/([\w.-]+?)(?:\.git)?(?:/.*)?$") is { Success: true } m ? $"{m.Groups[1].Value}/{m.Groups[2].Value}" : null;

class Stop(string message) : Exception(message);
