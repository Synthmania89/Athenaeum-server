using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Athenaeum.Plugins;

namespace Athenaeum.Companion;

/// <summary>Where the thinking is done, and what it may cost. One for the whole house, chosen by an administrator. Off until then.</summary>
/// <param name="Kind">"ollama" (a computer of the house), "openai" (every service that speaks like it, a computer of the house too) or "anthropic". Empty: off.</param>
public record Mind(string Kind = "", string Url = "", string Model = "")
{
    public string? Key { get; init; }
    /// <summary>How many tokens it takes in at once.</summary>
    public int Room { get; init; } = 16_000;
    /// <summary>The price of a million tokens read, and written.</summary>
    public double In { get; init; }
    public double Out { get; init; }
    public string Money { get; init; } = "$";
    /// <summary>Not a cent more than this in a month. 0: no limit.</summary>
    public double Limit { get; init; } = 5;
    /// <summary>Questions and stories for one person in a day. 0: no limit.</summary>
    public int PerDay { get; init; } = 40;
    /// <summary>Who has it: everybody, or only administrators.</summary>
    public bool Everyone { get; init; } = true;
    [JsonIgnore] public bool On => Kind.Length > 0 && Url.Length > 0 && Model.Length > 0;
    [JsonIgnore] public string Host => Uri.TryCreate(Url, UriKind.Absolute, out var u) ? u.Host : "";
    /// <summary>The words stay in the house.</summary>
    [JsonIgnore] public bool Home => System.Net.IPAddress.TryParse(Host.Trim('[', ']'), out var ip) ? System.Net.IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal || ip.GetAddressBytes() is [10, ..] or [192, 168, ..] or [172, >= 16 and <= 31, ..] : Host == "localhost" || Host.Length > 0 && !Host.Contains('.') || Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || Host.EndsWith(".lan", StringComparison.OrdinalIgnoreCase) || Host.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public bool Priced => In > 0 || Out > 0;
}
/// <summary>What a request took. <see cref="Sure"/>: the service said so; else it is counted from the letters.</summary>
public class Took { public long In; public long Out; public bool Sure; }
public class MindException(string m) : Exception(m);

/// <summary>Speaks with the services, in the words that each of them knows, and gives the answer as it is written.</summary>
public class Speaker(IOutsideHost outside)
{
    // The address is given by an administrator: it may be a computer of the house.
    private HttpClient Http => outside.Open;
    public static int Tokens(string s) => (int)Math.Ceiling(s.Length / 3.6);

    private static HttpRequestMessage Ask(Mind m, HttpMethod method, string path, JsonNode? body = null)
    {
        var ask = new HttpRequestMessage(method, m.Url.TrimEnd('/') + path);
        if (m.Kind == "anthropic") { ask.Headers.TryAddWithoutValidation("x-api-key", m.Key ?? ""); ask.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01"); } else if (!string.IsNullOrEmpty(m.Key)) ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", m.Key);
        if (body != null) ask.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"); return ask;
    }
    private static string Path(Mind m) => m.Kind switch { "ollama" => "/api/chat", "anthropic" => "/v1/messages", _ => "/chat/completions" };

    /// <summary>The names of the models that are there.</summary>
    public async Task<List<string>> ModelsAsync(Mind m, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var ask = Ask(m, HttpMethod.Get, m.Kind switch { "ollama" => "/api/tags", "anthropic" => "/v1/models?limit=100", _ => "/models" }); using var r = await Http.SendAsync(ask, limit.Token); if (!r.IsSuccessStatusCode) throw new MindException(await WhyAsync(r, limit.Token));
            var a = JsonNode.Parse(await r.Content.ReadAsStringAsync(limit.Token)); return [.. ((a?["models"] ?? a?["data"]) as JsonArray ?? []).Select(x => (string?)(x?["name"] ?? x?["id"])?.ToString()).OfType<string>().Order(StringComparer.OrdinalIgnoreCase).Take(500)];
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException && !ct.IsCancellationRequested) { throw new MindException("Rien ne répond à cette adresse."); }
    }

    private static async Task<string> WhyAsync(HttpResponseMessage r, CancellationToken ct)
    {
        var said = ""; try { var t = await r.Content.ReadAsStringAsync(ct); var e = JsonNode.Parse(t)?["error"]; said = (e is JsonObject ? e["message"] : e)?.ToString() ?? ""; } catch (Exception ex) when (ex is JsonException or HttpRequestException or InvalidOperationException) { }
        said = said.Length > 240 ? said[..240] : said;
        return (int)r.StatusCode switch { 401 or 403 => "Le service refuse la clé.", 404 when said.Length == 0 => "Rien ne répond à cette adresse.", 429 => "Le service demande d'attendre un peu.", _ => said.Length > 0 ? said : $"Le service répond {(int)r.StatusCode}." };
    }

    public async IAsyncEnumerable<string> SayAsync(Mind m, string system, IReadOnlyList<(string Role, string Text)> talk, int most, bool json, Took took, [EnumeratorCancellation] CancellationToken ct)
    {
        JsonObject body = new() { ["model"] = m.Model, ["stream"] = true }; var list = new JsonArray(); if (m.Kind != "anthropic") list.Add(new JsonObject { ["role"] = "system", ["content"] = system }); foreach (var (role, text) in talk) list.Add(new JsonObject { ["role"] = role, ["content"] = text }); body["messages"] = list;
        var newer = m.Host == "api.openai.com";
        if (m.Kind == "ollama") { body["options"] = new JsonObject { ["num_ctx"] = m.Room, ["num_predict"] = most, ["temperature"] = .3 }; if (json) body["format"] = "json"; }
        else if (m.Kind == "anthropic") { body["system"] = system; body["max_tokens"] = most; }
        else { body[newer ? "max_completion_tokens" : "max_tokens"] = most; body["stream_options"] = new JsonObject { ["include_usage"] = true }; }
        took.In = Tokens(system) + talk.Sum(x => Tokens(x.Text)); took.Out = 0; HttpResponseMessage r = null!;
        // A service that is hard at work may take minutes to say its first word, above all when it has to wake up a model.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromMinutes(10));
        for (var turn = 0; ; turn++)
        {
            using var ask = Ask(m, HttpMethod.Post, Path(m), body);
            try { r = await Http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, limit.Token); } catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { took.In = 0; throw new MindException("Rien ne répond à cette adresse."); }
            if (r.IsSuccessStatusCode) break; var why = await WhyAsync(r, ct); var status = (int)r.StatusCode; r.Dispose();
            // The name of the same thing changed with the years.
            if (turn == 0 && status == 400 && m.Kind == "openai" && (why.Contains("max_tokens") || why.Contains("max_completion_tokens") || why.Contains("stream_options"))) { if (why.Contains("stream_options")) body.Remove("stream_options"); else { body.Remove("max_tokens"); body.Remove("max_completion_tokens"); body[newer ? "max_tokens" : "max_completion_tokens"] = most; } continue; }
            if (status is 429 or 503 or 529 && turn < 3) { await Task.Delay(TimeSpan.FromSeconds(4 * (turn + 1)), ct); continue; }
            took.In = 0; throw new MindException(why);
        }
        using (r)
        {
            using var reader = new StreamReader(await r.Content.ReadAsStreamAsync(limit.Token), Encoding.UTF8); var letters = 0; var think = new Thoughts();
            while (true)
            {
                string? line; try { line = await reader.ReadLineAsync(limit.Token); } catch (Exception ex) when (ex is IOException or HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { throw new MindException("La réponse s'est arrêtée en route."); }
                if (line == null) break; if (m.Kind != "ollama") { if (!line.StartsWith("data:", StringComparison.Ordinal)) continue; line = line[5..].Trim(); if (line == "[DONE]") break; } if (line.Length == 0) continue;
                JsonNode? x; try { x = JsonNode.Parse(line); } catch (JsonException) { continue; } if (x == null) continue;
                if (x["error"] is { } bad) throw new MindException((bad is JsonObject ? bad["message"] : bad)?.ToString() is { Length: > 0 } w ? w[..Math.Min(240, w.Length)] : "La réponse s'est arrêtée en route.");
                string? said;
                if (m.Kind == "ollama") { said = x["message"]?["content"]?.ToString(); if (x["done"]?.ToString() == "true") { Count(took, x["prompt_eval_count"], x["eval_count"]); } }
                else if (m.Kind == "anthropic") { said = x["delta"]?["type"]?.ToString() == "text_delta" ? x["delta"]!["text"]?.ToString() : null; Count(took, x["message"]?["usage"]?["input_tokens"], x["usage"]?["output_tokens"]); }
                else { said = (x["choices"] as JsonArray)?.FirstOrDefault()?["delta"]?["content"]?.ToString(); Count(took, (x["usage"] as JsonObject)?["prompt_tokens"], (x["usage"] as JsonObject)?["completion_tokens"]); }
                if (string.IsNullOrEmpty(said)) continue; letters += said.Length; if (!took.Sure) took.Out = (long)(letters / 3.6); if (think.Pass(said) is { Length: > 0 } clean) yield return clean;
            }
            if (think.End() is { Length: > 0 } rest) yield return rest;
        }
    }
    private static void Count(Took t, JsonNode? i, JsonNode? o) { if (long.TryParse(i?.ToString(), out var a) && a > 0) t.In = a; if (long.TryParse(o?.ToString(), out var b)) { t.Out = b; t.Sure = true; } }

    /// <summary>Some models think aloud, between "think" marks. That is not for the reader.</summary>
    private sealed class Thoughts
    {
        private readonly StringBuilder _b = new(); private bool _in, _begun;
        public string Pass(string s)
        {
            _b.Append(s); var t = _b.ToString();
            if (_in) { var end = t.IndexOf("</think>", StringComparison.Ordinal); if (end < 0) return ""; t = t[(end + 8)..].TrimStart(); _in = false; _begun = true; _b.Clear(); return t; }
            if (!_begun) { var start = t.TrimStart(); if (start.StartsWith("<think>", StringComparison.Ordinal)) { _in = true; _b.Clear(); return Pass(start[7..]); } if ("<think>".StartsWith(start, StringComparison.Ordinal)) return ""; _begun = true; }
            _b.Clear(); return t;
        }
        public string End() => _in ? "" : _b.ToString();
    }
}
