using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using AthenaeumServer.Data;
using AthenaeumServer.Plugins;

namespace AthenaeumServer.Hosting;

/// <param name="Command">What to type instead of downloading a file (Docker).</param>
public record ServerUpdate(string Current, string? Latest, bool Newer, string? Url, string? Notes, DateTime? PublishedAt, string? FileName, string? FileUrl, long FileSize, string? Command, DateTime CheckedAt, string? Error);

/// <summary>
/// Is there a newer Athenaeum Server? Asks the releases of the project on GitHub, twice a day at most and only while the
/// administrator looks at the dashboard. Nothing is sent, and nothing is installed by itself.
/// </summary>
public class UpdateCheck(IHttpClientFactory http, SettingsService settings, ILogger<UpdateCheck> log)
{
    private const string Latest = "https://api.github.com/repos/Synthmania89/athenaeum-server/releases/latest";
    private readonly SemaphoreSlim _one = new(1, 1);
    private ServerUpdate? _last;

    public async Task<ServerUpdate?> Look(bool now, CancellationToken ct)
    {
        if (!now && !settings.GetBool("updates.check")) return null;
        await _one.WaitAsync(ct);
        try
        {
            if (!now && _last != null && DateTime.UtcNow - _last.CheckedAt < (_last.Error == null ? TimeSpan.FromHours(12) : TimeSpan.FromHours(1))) return _last;
            var mine = PluginManager.ServerVersion;
            try
            {
                using var client = http.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(12);
                client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"AthenaeumServer/{mine}");
                client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                var r = JsonNode.Parse(await client.GetStringAsync(Environment.GetEnvironmentVariable("ATHENAEUM_RELEASES") is { Length: > 0 } other ? other : Latest, ct))!.AsObject();
                var version = ((string?)r["tag_name"] ?? "").TrimStart('v');
                var newer = version.Length > 0 && PluginManager.Compare(version, mine) > 0;
                var file = newer && Pick() is { } wanted ? r["assets"]?.AsArray().OfType<JsonObject>().FirstOrDefault(a => ((string?)a["name"] ?? "").EndsWith(wanted, StringComparison.OrdinalIgnoreCase)) : null;
                return _last = new(mine, version, newer, (string?)r["html_url"], (string?)r["body"], DateTime.TryParse((string?)r["published_at"], out var at) ? at.ToUniversalTime() : null,
                    (string?)file?["name"], (string?)file?["browser_download_url"], (long?)file?["size"] ?? 0, newer && RestartHelper.Mode == "container" ? "docker compose pull && docker compose up -d" : null, DateTime.UtcNow, null);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
            {
                log.LogInformation("No answer about newer versions: {Message}", ex.Message);
                return _last = new(mine, null, false, null, null, null, null, null, 0, null, DateTime.UtcNow, Explain(ex));
            }
        }
        finally { _one.Release(); }
    }

    /// <summary>End of the name of the file that updates this very install.</summary>
    private static string? Pick()
    {
        if (RestartHelper.Mode == "container" || RuntimeInformation.OSArchitecture != Architecture.X64) return null;
        if (OperatingSystem.IsWindows()) return WindowsInstall.Installer() == "msi" ? $"win-x64-{(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en")}.msi" : "win-x64-setup.exe";
        return File.Exists("/var/lib/dpkg/info/athenaeum-server.list") ? "_amd64.deb" : "linux-x64.run";
    }

    /// <summary>Why an address on the Internet did not answer, in words that help (the plugin repositories too).</summary>
    public static string Explain(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => "Rien à cette adresse (404). Le dépôt est peut-être privé, déplacé, ou sans version publiée.",
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests } => "Le site refuse pour l'instant. Réessayez dans une heure.",
        HttpRequestException { StatusCode: { } code } => $"Le site répond par une erreur ({(int)code}).",
        HttpRequestException => "Ce serveur n'arrive pas à joindre le site. Vérifiez sa connexion à Internet.",
        TaskCanceledException => "Le site met trop de temps à répondre.",
        JsonException or InvalidDataException => "Ce qui se trouve à cette adresse n'est pas une liste de plugins.",
        _ => ex.Message,
    };
}
