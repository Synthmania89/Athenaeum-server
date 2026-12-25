using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using AthenaeumServer.Scanning;

namespace AthenaeumServer.Metadata;

/// <summary>Shared plumbing for providers: one HTTP client with a real User-Agent, polite throttling, retries on 429.</summary>
public abstract partial class ProviderBase(IHttpClientFactory http, IPluginSettings settings, ILogger log, TimeSpan minInterval) : IMetadataProviderSetup
{
    /// <summary>Some services (Bangumi, MangaBaka) require "Name/version (+url)".</summary>
    public const string UserAgent = "AthenaeumServer/2.3 (+https://github.com/Synthmania89/athenaeum-server)";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _last = DateTime.MinValue;
    private DateTime _blockedUntil = DateTime.MinValue;
    protected IPluginSettings Settings => settings;
    /// <summary>It answered "too many requests" and is left alone for a while.</summary>
    public bool Paused => DateTime.UtcNow < _blockedUntil;
    /// <summary>The way this service says "not so fast".</summary>
    protected virtual bool TooFast(HttpStatusCode status) => status == HttpStatusCode.TooManyRequests;
    /// <summary>What the answer says besides its text: how much may still be asked.</summary>
    protected virtual void Heard(HttpResponseMessage answer) { }
    /// <summary>How long it is left alone before one more go, when it does not say.</summary>
    protected virtual TimeSpan Breath => TimeSpan.FromSeconds(5);
    protected string? Setting(string key) => settings.Get(BuiltInMetadataPlugin.PluginId, key);
    protected string Language => MetadataContext.Language.Value ?? Setting("language") ?? "fr";
    /// <summary>The Audible shop to ask: the one of the settings, or that of the language somebody chose for this search.</summary>
    protected string AudibleShop
    {
        get
        {
            var set = Setting("audible.region") is { Length: > 0 } s ? s : "ca";
            return MetadataContext.Chosen.Value switch
            {
                "fr" => "fr", "de" => "de", "es" => "es", "it" => "it", "ja" => "co.jp", "pt" => "com.br",
                "en" => set is "ca" or "co.uk" or "com.au" or "in" ? set : "com", _ => set,
            };
        }
    }

    /// <summary>How long an answer is kept here. Open databases: two weeks. Zero: the source does not allow it.</summary>
    protected virtual TimeSpan Keep => TimeSpan.FromHours(20);
    private string Source => (this as IMetadataProvider)?.Key ?? GetType().Name;

    protected async Task<JsonDocument?> GetJsonAsync(string url, CancellationToken ct, HttpContent? post = null, IDictionary<string, string>? headers = null)
    {
        var kept = Keep > TimeSpan.Zero ? ResponseCache.Current : null;
        // Without the names of the accounts: an answer does not depend on them, except for the sources that keep nothing.
        var request = kept == null ? "" : post == null ? url : url + "\n" + await post.ReadAsStringAsync(ct);
        if (kept != null && !MetadataContext.Fresh.Value && kept.Get(Source, request) is { Found: true } known) return known.Body == null ? null : JsonDocument.Parse(known.Body);
        if (DateTime.UtcNow < _blockedUntil) { _trouble = ("limited", 429, null); MetadataContext.Miss(); return null; }
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await _gate.WaitAsync(ct);
            try
            {
                var wait = _last + minInterval - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
                _last = DateTime.UtcNow;
            }
            finally { _gate.Release(); }

            using var client = http.CreateClient();
            client.Timeout = Patience;
            using var req = new HttpRequestMessage(post == null ? HttpMethod.Get : HttpMethod.Post, url) { Content = post };
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            if (headers == null || !headers.ContainsKey("Accept")) req.Headers.Accept.ParseAdd("application/json");
            if (headers != null) foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
            try
            {
                ResponseCache.Current?.Asked(Source);
                using var res = await client.SendAsync(req, ct);
                Heard(res);
                if (TooFast(res.StatusCode))
                {
                    var retry = res.Headers.RetryAfter?.Delta ?? Breath;
                    if (retry > TimeSpan.FromSeconds(30) || attempt >= 1)
                    {
                        // Circuit breaker: stop calling a provider that keeps refusing; the others carry on.
                        _blockedUntil = DateTime.UtcNow + (retry > TimeSpan.FromMinutes(5) ? retry : TimeSpan.FromMinutes(5));
                        _trouble = ("limited", 429, null); MetadataContext.Miss();
                        log.LogWarning("{Provider} is rate limiting this server; paused until {Until:HH:mm}", GetType().Name, _blockedUntil.ToLocalTime());
                        return null;
                    }
                    log.LogInformation("{Provider} rate limited, waiting {Seconds}s", GetType().Name, retry.TotalSeconds);
                    await Task.Delay(retry, ct);
                    post = post == null ? null : await Clone(post);
                    continue;
                }
                // MusicBrainz and others say so when they are asked too quickly.
                if (res.StatusCode == HttpStatusCode.ServiceUnavailable && attempt == 0)
                {
                    await Task.Delay(res.Headers.RetryAfter?.Delta is { } later && later < TimeSpan.FromSeconds(10) ? later : TimeSpan.FromSeconds(2), ct);
                    post = post == null ? null : await Clone(post);
                    continue;
                }
                if (!res.IsSuccessStatusCode)
                {
                    log.LogDebug("{Provider} {Status} for {Url}", GetType().Name, res.StatusCode, url.OneLine());
                    // "I do not have it" is an answer too, for a day.
                    if (res.StatusCode == HttpStatusCode.NotFound) kept?.Put(Source, request, null, TimeSpan.FromHours(20));
                    else { _trouble = ("http", (int)res.StatusCode, null); ResponseCache.Current?.Failed(Source, $"HTTP {(int)res.StatusCode}"); if ((int)res.StatusCode >= 500) MetadataContext.Miss(); }
                    return null;
                }
                var body = await res.Content.ReadAsByteArrayAsync(ct);
                _late = 0;
                var doc = JsonDocument.Parse(body);
                kept?.Put(Source, request, body, Keep);
                return doc;
            }
            catch (JsonException) { ResponseCache.Current?.Failed(Source, "JSON"); MetadataContext.Miss(); return null; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                log.LogDebug(ex, "{Provider} request failed: {Url}", GetType().Name, url.OneLine());
                // A line that is cut now and then: one more go. A source that takes twenty seconds would take them again.
                if (ex is HttpRequestException && attempt == 0) { await Task.Delay(1200, ct); post = post == null ? null : await Clone(post); continue; }
                _trouble = ("unreachable", null, ex is TaskCanceledException ? "timeout" : ex.Message); MetadataContext.Miss();
                // Too slow twice in a row: the books that wait behind it would wait as long, each time.
                if (ex is TaskCanceledException && ++_late >= 2) { _late = 0; _blockedUntil = DateTime.UtcNow.AddMinutes(10); log.LogInformation("{Provider} does not answer in time; left alone for 10 minutes", GetType().Name); }
                ResponseCache.Current?.Failed(Source, ex is TaskCanceledException ? "timeout" : ex.Message);
                return null;
            }
        }
        return null;
    }

    /// <summary>Raw text (RSS, XML). Same throttle and User-Agent as JSON calls.</summary>
    protected async Task<string?> GetTextAsync(string url, CancellationToken ct)
    {
        // A feed is read whole and rarely: a line that is cut, or a server that is busy, gets one more go.
        for (var attempt = 0; ; attempt++)
        {
            await _gate.WaitAsync(ct);
            try
            {
                var wait = _last + minInterval - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
                _last = DateTime.UtcNow;
            }
            finally { _gate.Release(); }
            try
            {
                using var client = http.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(40);
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                using var res = await client.SendAsync(req, ct);
                if (res.IsSuccessStatusCode) return await res.Content.ReadAsStringAsync(ct);
                log.LogDebug("{Provider} {Status} for {Url}", GetType().Name, res.StatusCode, url.OneLine());
                if (!TooFast(res.StatusCode) && (int)res.StatusCode < 500) return null;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                log.LogDebug(ex, "{Provider} request failed: {Url}", GetType().Name, url.OneLine());
            }
            if (attempt > 0) { log.LogInformation("{Provider}: {Url} cannot be read for now", GetType().Name, url); MetadataContext.Miss(); return null; }
            await Task.Delay(TimeSpan.FromSeconds(3), ct);
        }
    }

    // ------------------------------------------------------------------ setup card and check

    public virtual string Description => "";
    public virtual string? SignupUrl => null;
    public virtual KeyNeed KeyNeed => KeyNeed.None;
    public Guid SettingsPluginId => BuiltInMetadataPlugin.PluginId;
    public virtual IReadOnlyList<string> SettingKeys => [];

    /// <summary>The request the "Test" button sends. Null: run a sample search instead.</summary>
    protected virtual HttpRequestMessage? CheckRequest() => null;

    /// <summary>What went wrong last, so that the "Test" button does not say "found nothing" of a source that refused to answer.</summary>
    private (string Code, int? Status, string? Detail)? _trouble;
    private int _late;
    /// <summary>How long to wait for an answer.</summary>
    protected virtual TimeSpan Patience => TimeSpan.FromSeconds(20);
    /// <summary>What the "Test" button looks for, when the usual title is not one that this source would have.</summary>
    protected virtual (string Title, string Author)? Sample => null;

    private static readonly Dictionary<MediaKind, string> Samples = new()
    {
        [MediaKind.Comic] = "Batman", [MediaKind.Manga] = "One Piece", [MediaKind.Book] = "Dune",
        [MediaKind.Audiobook] = "Dune", [MediaKind.Podcast] = "Serial",
    };

    public virtual async Task<ProviderCheck> CheckAsync(CancellationToken ct)
    {
        var self = this as IMetadataProvider;
        // A real question, not what was answered yesterday.
        MetadataContext.Fresh.Value = true;
        if (self is { IsConfigured: false }) return new ProviderCheck(false, "missing");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        using var req = CheckRequest();
        if (req == null)
        {
            if (self == null) return new ProviderCheck(false, "http");
            (_blockedUntil, _trouble) = (DateTime.MinValue, null);
            var kind = self.Supports.Order().First();
            var found = await self.SearchAsync(Sample is { } sample ? new MetadataQuery(kind, sample.Title, Author: sample.Author) : new MetadataQuery(kind, Samples[kind]), ct);
            if (found.Count == 0 && _trouble is { } bad) return new ProviderCheck(false, bad.Code, bad.Status, watch.ElapsedMilliseconds, bad.Detail);
            return found.Count > 0 ? new ProviderCheck(true, "ok", 200, watch.ElapsedMilliseconds, found[0].Title) : new ProviderCheck(false, "empty", null, watch.ElapsedMilliseconds);
        }
        try
        {
            using var client = http.CreateClient();
            client.Timeout = Patience;
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            if (req.Headers.Accept.Count == 0) req.Headers.Accept.ParseAdd("application/json");
            using var res = await client.SendAsync(req, ct);
            var status = (int)res.StatusCode;
            var body = await res.Content.ReadAsStringAsync(ct);
            var ms = watch.ElapsedMilliseconds;
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return new ProviderCheck(false, "rejected", status, ms, Snippet(body));
            if (TooFast(res.StatusCode)) return new ProviderCheck(false, "limited", status, ms);
            if (!res.IsSuccessStatusCode) return new ProviderCheck(false, "http", status, ms, Snippet(body));
            // Some APIs answer 200 with an error inside (ComicVine, GraphQL).
            var problem = CheckBody(body);
            if (problem != null) return new ProviderCheck(false, "rejected", status, ms, problem);
            _blockedUntil = DateTime.MinValue;
            return new ProviderCheck(true, "ok", status, ms);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new ProviderCheck(false, "unreachable", null, watch.ElapsedMilliseconds, ex.Message);
        }
    }

    /// <summary>Error message hidden in a 200 answer, or null when the body is fine.</summary>
    protected virtual string? CheckBody(string body)
    {
        if (!body.TrimStart().StartsWith('{')) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
                return Str(errors[0], "message") ?? "error";
        }
        catch (JsonException) { }
        return null;
    }

    private static string? Snippet(string body)
    {
        var s = Plain(body);
        return s == null ? null : s.Length > 160 ? s[..160] + "…" : s;
    }

    protected static HttpRequestMessage Get(string url, IDictionary<string, string>? headers = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (headers != null) foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
        return req;
    }

    protected static HttpRequestMessage PostJson(string url, string json, IDictionary<string, string>? headers = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        if (headers != null) foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
        return req;
    }

    private static async Task<HttpContent> Clone(HttpContent c)
    {
        var bytes = await c.ReadAsByteArrayAsync();
        var copy = new ByteArrayContent(bytes);
        foreach (var h in c.Headers) copy.Headers.TryAddWithoutValidation(h.Key, h.Value);
        return copy;
    }

    [GeneratedRegex("<br\\s*/?>|</p>", RegexOptions.IgnoreCase)] private static partial Regex Breaks();
    [GeneratedRegex("<[^>]+>")] private static partial Regex Tags();
    [GeneratedRegex("\\n{3,}")] private static partial Regex ManyLines();
    [GeneratedRegex("[ \\t\\u00A0]{2,}")] private static partial Regex ManySpaces();

    /// <summary>HTML description to plain text with paragraph breaks.</summary>
    public static string? Plain(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var s = Breaks().Replace(html, "\n");
        s = WebUtility.HtmlDecode(Tags().Replace(s, ""));
        s = ManySpaces().Replace(s.Replace('\u00A0', ' '), " ");
        s = ManyLines().Replace(s.Replace("\r", "").Replace(" \n", "\n").Replace("\n ", "\n"), "\n\n").Trim();
        return s.Length == 0 ? null : s;
    }

    /// <summary>0..1 similarity of two titles (token overlap with a bonus for exact and prefix matches).</summary>
    public static double TitleScore(string a, string b)
    {
        var na = NameParser.Normalize(a); var nb = NameParser.Normalize(b);
        if (na.Length == 0 || nb.Length == 0) return 0;
        if (na == nb) return 1;
        var ta = na.Split(' ').ToHashSet(); var tb = nb.Split(' ').ToHashSet();
        var jaccard = ta.Intersect(tb).Count() / (double)ta.Union(tb).Count();
        var prefix = nb.StartsWith(na) || na.StartsWith(nb) ? 0.15 : 0;
        return Math.Min(0.99, jaccard * 0.85 + prefix);
    }

    /// <summary>A film or a series that may well be the one: its name is that of the book, or has it inside ("Frank Herbert's Dune").</summary>
    protected static bool Alike(string words, string? name) => name != null && (TitleScore(words, name) >= .6 || (NameParser.Normalize(words) is { Length: >= 4 } w && $" {NameParser.Normalize(name)} ".Contains($" {w} ")));

    protected static double Score(MetadataQuery q, string title, int? year, IEnumerable<string>? altTitles = null)
    {
        var best = new[] { title }.Concat(altTitles ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => TitleScore(q.Title, t)).DefaultIfEmpty(0).Max();
        if (q.Year != null && year != null) best += Math.Abs(q.Year.Value - year.Value) <= 1 ? 0.05 : -0.05;
        return Math.Round(Math.Clamp(best, 0, 1), 3);
    }

    protected static string? Str(JsonElement e, params string[] path)
    {
        foreach (var p in path)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null;
        }
        return e.ValueKind switch { JsonValueKind.String => e.GetString(), JsonValueKind.Number => e.GetRawText(), _ => null };
    }

    protected static int? Int(JsonElement e, params string[] path) => int.TryParse(Str(e, path), out var i) ? i : null;

    protected static IEnumerable<JsonElement> Arr(JsonElement e, params string[] path)
    {
        foreach (var p in path)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return [];
        }
        return e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().ToList() : [];
    }

    protected static int? YearOf(string? date) => date is { Length: >= 4 } && int.TryParse(date[..4], out var y) ? y : null;
}
