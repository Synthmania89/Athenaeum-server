using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Athenaeum.Discord;

/// <summary>The code that a person types on discord.com to link their account.</summary>
public record DeviceCode(string Code, string UserCode, string Url, string FullUrl, DateTime ExpiresAt, int Interval);

public record Tokens(string Access, string Refresh, DateTime ExpiresAt);

/// <summary>What Discord answered to a card. <see cref="Session"/>: the token to send with the next one.</summary>
public record Sent(bool Ok, string? Session, int Status, TimeSpan? Wait = null, string? Problem = null);

/// <summary>
/// Discord over HTTP: a person links their account with a code (OAuth2 device flow), and the server shows a card on their profile
/// without any program on their computer ("headless sessions", the way of the Discord Social SDK). Only the public id of an application
/// is needed: no secret, no bot, and never the token of a person's own Discord client.
/// </summary>
public class DiscordApi(IHttpClientFactory http)
{
    /// <summary>Another address only for the tests.</summary>
    private static readonly string Base = (Environment.GetEnvironmentVariable("ATHENAEUM_DISCORD_API") ?? "https://discord.com/api/v10").TrimEnd('/');
    private const string Scope = "sdk.social_layer_presence";

    private async Task<(HttpStatusCode Status, JsonNode? Body, HttpResponseHeaders Headers)> Ask(HttpMethod method, string path, HttpContent? body, string? bearer, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(TimeSpan.FromSeconds(20));
        using var client = http.CreateClient("discord-presence");
        using var req = new HttpRequestMessage(method, Base + path) { Content = body };
        req.Headers.TryAddWithoutValidation("User-Agent", "DiscordBot (https://github.com/Synthmania89/athenaeum-server, 1.0)");
        if (bearer != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        using var res = await client.SendAsync(req, stop.Token);
        var text = await res.Content.ReadAsStringAsync(stop.Token);
        JsonNode? json = null;
        try { json = text.Length > 0 ? JsonNode.Parse(text) : null; } catch (JsonException) { /* a page of an outage */ }
        return (res.StatusCode, json, res.Headers);
    }

    private static FormUrlEncodedContent Form(params (string, string)[] fields) => new(fields.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2)));
    /// <summary>With its length, and not in pieces.</summary>
    private static StringContent Json(JsonObject o) => new(o.ToJsonString(), Encoding.UTF8, "application/json");
    private static string? Text(JsonNode? n, string key) => n is JsonObject o && o[key] is JsonValue v ? v.ToString() : null;
    private static double? Number(JsonNode? n, string key) => n is JsonObject o && o[key] is JsonValue v && double.TryParse(v.ToString(), System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;

    /// <summary>Null with a reason: "app" (the application id is unknown to Discord, or not set up for this), "down".</summary>
    public async Task<(DeviceCode? Code, string? Problem)> StartAsync(string app, CancellationToken ct)
    {
        try
        {
            var (status, body, _) = await Ask(HttpMethod.Post, "/oauth2/device/authorize", Form(("client_id", app), ("scope", Scope)), null, ct);
            if ((int)status is >= 400 and < 500 and not 429) return (null, "app");
            if (Text(body, "device_code") is not { } code || Text(body, "user_code") is not { } user) return (null, "down");
            var url = Text(body, "verification_uri") ?? "https://discord.com/activate";
            return (new DeviceCode(code, user, url, Text(body, "verification_uri_complete") ?? $"{url}?user_code={Uri.EscapeDataString(user)}",
                DateTime.UtcNow.AddSeconds(Number(body, "expires_in") ?? 300), (int)Math.Clamp(Number(body, "interval") ?? 5, 1, 60)), null);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { return (null, "down"); }
    }

    /// <summary>"wait", "slow" (ask less often), "denied", "expired", "app", or "ok" with the tokens.</summary>
    public async Task<(Tokens? Tokens, string State)> PollAsync(string app, string code, CancellationToken ct)
    {
        try
        {
            var (status, body, _) = await Ask(HttpMethod.Post, "/oauth2/token", Form(("grant_type", "urn:ietf:params:oauth:grant-type:device_code"), ("device_code", code), ("client_id", app)), null, ct);
            if (Read(body) is { } tokens) return (tokens, "ok");
            return (null, Text(body, "error") switch
            {
                "authorization_pending" => "wait", "slow_down" => "slow", "access_denied" => "denied", "expired_token" or "invalid_grant" => "expired",
                null => (int)status == 429 ? "slow" : "wait", _ => "app",
            });
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { return (null, "wait"); }
    }

    private static Tokens? Read(JsonNode? body) => Text(body, "access_token") is { } a && Text(body, "refresh_token") is { } r
        ? new Tokens(a, r, DateTime.UtcNow.AddSeconds(Number(body, "expires_in") ?? 604800)) : null;

    /// <summary>New tokens; "gone" when the person took the permission back.</summary>
    public async Task<(Tokens? Tokens, string State)> RefreshAsync(string app, string refresh, CancellationToken ct)
    {
        try
        {
            var (status, body, _) = await Ask(HttpMethod.Post, "/oauth2/token", Form(("grant_type", "refresh_token"), ("refresh_token", refresh), ("client_id", app)), null, ct);
            if (Read(body) is { } tokens) return (tokens, "ok");
            return (null, (int)status is 400 or 401 ? "gone" : "down");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { return (null, "down"); }
    }

    public async Task RevokeAsync(string app, string token, CancellationToken ct)
    {
        try { await Ask(HttpMethod.Post, "/oauth2/token/revoke", Form(("token", token), ("token_type_hint", "refresh_token"), ("client_id", app)), null, ct); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { /* it expires by itself */ }
    }

    /// <summary>The name and the picture of the account, to show which one is linked. Null when Discord does not say.</summary>
    public async Task<(string Name, string? Avatar)?> MeAsync(string access, CancellationToken ct)
    {
        try
        {
            var (_, body, _) = await Ask(HttpMethod.Get, "/users/@me", null, access, ct);
            if ((Text(body, "global_name") ?? Text(body, "username")) is not { } name) return null;
            var (id, hash) = (Text(body, "id"), Text(body, "avatar"));
            return (name, id != null && hash != null ? $"https://cdn.discordapp.com/avatars/{id}/{hash}.png?size=96" : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { return null; }
    }

    public async Task<Sent> ShowAsync(string access, JsonObject card, string? session, CancellationToken ct)
    {
        var body = new JsonObject { ["activities"] = new JsonArray(card.DeepClone()) };
        if (session != null) body["token"] = session;
        try
        {
            var (status, answer, headers) = await Ask(HttpMethod.Post, "/users/@me/headless-sessions", Json(body), access, ct);
            var code = (int)status;
            // 202: Discord is still getting to know the application, in milliseconds. 429: in seconds.
            TimeSpan? wait = code == 202 ? TimeSpan.FromMilliseconds(Math.Clamp(Number(answer, "retry_after") ?? 5000, 1000, 60_000))
                : code == 429 ? TimeSpan.FromSeconds(Math.Clamp(Number(answer, "retry_after") ?? headers.RetryAfter?.Delta?.TotalSeconds ?? 30, 1, 3600)) : null;
            return new Sent(code is 200 or 201, Text(answer, "token") ?? (code is 200 or 201 ? session : null), code, wait, code >= 400 ? answer?.ToJsonString() is { } t ? t[..Math.Min(400, t.Length)] : status.ToString() : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { return new Sent(false, session, 0, TimeSpan.FromSeconds(30), ex.Message); }
    }

    public async Task HideAsync(string access, string session, CancellationToken ct)
    {
        try { await Ask(HttpMethod.Post, "/users/@me/headless-sessions/delete", Json(new JsonObject { ["token"] = session }), access, ct); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { /* it goes away by itself after a while */ }
    }
}
