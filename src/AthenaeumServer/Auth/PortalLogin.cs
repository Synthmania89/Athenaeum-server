using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AthenaeumServer.Data;

namespace AthenaeumServer.Auth;

/// <summary>What the portal says about a name and password.</summary>
public record PortalAnswer(bool Ok = false, int Id = 0, string Name = "", string Role = "user", bool Setup = false, int LockedMinutes = 0, bool Unreachable = false);

/// <summary>
/// Lets members of the portal use their portal password on this server's own login page. The request goes to the
/// portal's page that checks passwords, signed with the key both sides share; nothing is stored here.
/// </summary>
public class PortalLogin(IHttpClientFactory http, SettingsService settings, AppOptions options, ILogger<PortalLogin> log)
{
    private Uri? Address()
    {
        var url = settings.Get("auth.portalVerifyUrl").Trim();
        if (url.Length > 0) return Uri.TryCreate(url, UriKind.Absolute, out var own) ? own : null;
        // Not given: next to the portal's sign-in page, under the same name with "verify" for "login".
        return Uri.TryCreate(settings.Get("auth.portalUrl").Trim(), UriKind.Absolute, out var login) && login.Segments[^1] is var page && page.Contains("login", StringComparison.Ordinal)
            ? new Uri(login, page.Replace("login", "verify", StringComparison.Ordinal)) : null;
    }

    public async Task<PortalAnswer> CheckAsync(string username, string password, CancellationToken ct)
    {
        if (Address() is not { } url || username.Trim().Length == 0) return new();
        // The password must not cross the Internet in clear.
        if (url.Scheme != Uri.UriSchemeHttps && !url.IsLoopback) { log.LogWarning("The portal address must be https: {Url}", url); return new(); }
        var body = JsonSerializer.SerializeToUtf8Bytes(new { username = username.Trim(), password, ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("X-Athenaeum-Signature", Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.TokenSecret), body)));
        request.Headers.UserAgent.ParseAdd("AthenaeumServer/1.0");
        try
        {
            using var client = http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(12);
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("The portal refused the password check: {Status}", (int)response.StatusCode);
                return new(Unreachable: true);
            }
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            var r = json.RootElement;
            bool Flag(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
            if (Flag("ok") && r.TryGetProperty("id", out var id) && id.TryGetInt32(out var uid) && uid > 0)
                return new(true, uid, r.GetProperty("name").GetString() ?? username, r.GetProperty("role").GetString() == "admin" ? "admin" : "user");
            return new(Setup: Flag("setup"), LockedMinutes: r.TryGetProperty("locked", out var l) && l.TryGetInt32(out var m) ? m : 0);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is (HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException))
        {
            log.LogWarning("The portal did not answer the password check: {Message}", e.Message);
            return new(Unreachable: true);
        }
    }
}
