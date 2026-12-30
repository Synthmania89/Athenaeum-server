using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Kobo;

/// <summary>
/// What a Kobo asks for when it is told that this is its shop: what is new in its library, the files and the covers, where one is in each book, its shelves, and
/// the passages. What this server does not have goes to the real shop, when the person wants to keep it.
/// </summary>
public class Wire(Store store, IDeviceHost host, IPluginSettings settings, IHttpClientFactory http, ILogger<Wire> log)
{
    public const string Shop = "https://storeapi.kobo.com", ShopNotes = "https://readingservices.kobo.com";
    private const int Page = 60;
    // The device reads the names as they are written here.
    private static readonly JsonSerializerOptions Plain = new();
    private static IResult Say(object o) => Results.Json(o, Plain);
    private bool Open(Device d) => d.Shop && settings.Get(KoboPlugin.PluginId, "shop") != "false";
    private static readonly string[] Colors = ["yellow", "green", "blue", "pink"], Hex = ["#F6F3B3", "#C6E09E", "#B2E1E8", "#E8AFCF"];
    private static string T(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    private static DateTime When(JsonNode? n) => DateTime.TryParse(Str(n), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) && d.Year > 2000 && d < DateTime.UtcNow.AddMinutes(2) ? d : DateTime.UtcNow;
    private static string? Str(JsonNode? n) => n is JsonValue v ? v.TryGetValue<string>(out var s) ? s : v.ToString() : null;
    private static double? Num(JsonNode? n) => double.TryParse(Str(n), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : null;

    /// <summary>The number of a book as the device wants it. Always the same one, and it says nothing.</summary>
    public static string Name(int item) { var b = MD5.HashData(Encoding.UTF8.GetBytes($"athenaeum.book.{item}")); b[6] = (byte)(b[6] & 0x0f | 0x30); b[8] = (byte)(b[8] & 0x3f | 0x80); return new Guid(b, true).ToString(); }
    private readonly ConcurrentDictionary<string, int> _names = new();
    private int? Item(Device d, string name)
    {
        name = name.Length > 36 ? name[..36] : name; if (_names.TryGetValue(name, out var id)) return id;
        foreach (var i in d.Has.Keys.Concat(d.Going.Keys).Concat(d.Books)) _names[Name(i)] = i;
        return _names.TryGetValue(name, out id) ? id : null;
    }

    // ------------------------------------------------------------------ the addresses

    public static void Map(IEndpointRouteBuilder routes)
    {
        var k = routes.MapGroup("/" + KoboPlugin.Prefix + "/d/{secret}").AllowAnonymous();
        k.AddEndpointFilter(async (x, next) =>
        {
            var ctx = x.HttpContext; var s = ctx.RequestServices; var store = s.GetRequiredService<Store>();
            if (store.By((string)ctx.Request.RouteValues["secret"]!) is not { } d || !s.GetRequiredService<ILibraryHost>().May(d.User, "download")) return Results.Json(new { }, statusCode: 401);
            var serial = ctx.Request.Headers["x-kobo-deviceid"].FirstOrDefault(); var model = ctx.Request.Headers["x-kobo-devicemodel"].FirstOrDefault();
            if (d.SeenAt == null || DateTime.UtcNow - d.SeenAt > TimeSpan.FromMinutes(1) || serial is { Length: >= 16 } && d.Serial != Store.Digest(serial)) d = store.Change(d.Id, o => o with { SeenAt = DateTime.UtcNow, Serial = serial is { Length: >= 16 and <= 200 } ? Store.Digest(serial) : o.Serial, Model = model is { Length: > 0 and <= 60 } ? model : o.Model }) ?? d;
            ctx.Items["kobo"] = d; ctx.Response.Headers.CacheControl = "private, no-store"; return await next(x);
        });
        // Said to be functions with an answer: ASP.NET would take them for handlers that write by themselves.
        static Delegate Go(Func<HttpContext, Task<IResult>> f) => f;
        static Device D(HttpContext c) => (Device)c.Items["kobo"]!; static Wire W(HttpContext c) => c.RequestServices.GetRequiredService<Wire>();
        k.MapGet("/v1/initialization", Go(c => W(c).StartAsync(c, D(c))));
        k.MapPost("/v1/auth/{**way}", Go(c => W(c).SignInAsync(c, D(c))));
        k.MapGet("/v1/library/sync", Go(c => W(c).SyncAsync(c, D(c))));
        k.MapGet("/v1/library/{name}/metadata", (string name, HttpContext c) => W(c).BookAsync(c, D(c), name));
        k.MapGet("/v1/library/{name}/state", (string name, HttpContext c) => W(c).StateAsync(c, D(c), name));
        k.MapPut("/v1/library/{name}/state", (string name, HttpContext c) => W(c).ReadAsync(c, D(c), name));
        k.MapDelete("/v1/library/{name}", (string name, HttpContext c) => W(c).OutAsync(c, D(c), name));
        k.MapGet("/v1/books/{name}/file/{kind}", (string name, string kind, HttpContext c) => W(c).FileAsync(c, D(c), name, kind));
        foreach (var way in new[] { "{width:int}/{height:int}/{quality}/{grey}/image.jpg", "{width:int}/{height:int}/{grey}/image.jpg" })
            k.MapGet("/v1/books/{name}/thumbnail/" + way, (string name, int width, int height, string grey, HttpContext c) => W(c).CoverAsync(c, D(c), name, width, height, grey));
        // Shelves made on the device stay on the device: the ones from here are changed here.
        k.MapPost("/v1/library/tags", () => Results.Json(Guid.NewGuid().ToString(), statusCode: 201)); k.MapPut("/v1/library/tags/{tag}", () => Say(new { })); k.MapDelete("/v1/library/tags/{tag}", () => Say(new { }));
        k.MapPost("/v1/library/tags/{tag}/items", () => Results.Json("", statusCode: 201)); k.MapPost("/v1/library/tags/{tag}/items/delete", () => Say(new { }));
        foreach (var m in new[] { "GET", "POST" }) k.MapMethods("/v1/analytics/gettests", [m], () => Say(new { Result = "Success", TestKey = "", Tests = new { } }));
        // How one uses one's reader is nobody's business, the shop's no more than ours.
        k.MapPost("/v1/analytics/event", () => Say(new { Result = "Success" }));
        k.MapGet("/v1/products/{name}/nextread", () => Say(new { })); k.MapGet("/v1/user/loyalty/benefits", () => Say(new { Benefits = new { } }));
        k.Map("/{**rest}", (string? rest, HttpContext c) => W(c).ElseAsync(c, D(c), rest ?? "", Shop));

        // The passages are asked for at the root of the server, and the device only says its own number.
        foreach (var at in new[] { "/api/v3/content", "/" + KoboPlugin.Prefix + "/d/{secret}/api/v3/content" })
        {
            var notes = routes.MapGroup(at).AllowAnonymous();
            notes.AddEndpointFilter(async (x, next) =>
            {
                var ctx = x.HttpContext; var s = ctx.RequestServices; var store = s.GetRequiredService<Store>();
                var d = ctx.Request.RouteValues.TryGetValue("secret", out var secret) ? store.By((string)secret!) : store.BySerial(ctx.Request.Headers["x-kobo-deviceid"].FirstOrDefault());
                if (d == null || !s.GetRequiredService<ILibraryHost>().May(d.User, "download")) return Results.Json(new { }, statusCode: 401);
                ctx.Items["kobo"] = d; ctx.Response.Headers.CacheControl = "private, no-store"; return await next(x);
            });
            notes.MapGet("/{name}/annotations", (string name, HttpContext c) => W(c).NotesAsync(c, D(c), name));
            notes.MapPatch("/{name}/annotations", (string name, HttpContext c) => W(c).MarkedAsync(c, D(c), name));
            notes.MapPost("/checkforchanges", Go(c => W(c).NewsAsync(c, D(c))));
        }
    }

    private static string Root(HttpContext c) => $"{c.Request.Scheme}://{c.Request.Host}{c.Request.PathBase}";
    private static string Home(HttpContext c) => $"{Root(c)}/{KoboPlugin.Prefix}/d/{c.Request.RouteValues["secret"]}";
    private static async Task<JsonNode?> Body(HttpContext c)
    {
        if (c.Request.ContentLength > 8_000_000) return null; using var m = new MemoryStream(); var piece = new byte[16384]; int n;
        while ((n = await c.Request.Body.ReadAsync(piece, c.RequestAborted)) > 0) { m.Write(piece, 0, n); if (m.Length > 8_000_000) return null; }
        try { return m.Length == 0 ? null : JsonNode.Parse(m.ToArray()); } catch (JsonException) { return null; }
    }

    // ------------------------------------------------------------------ the first question: where everything is

    private static (DateTime At, string Text)? _places;
    private async Task<IResult> StartAsync(HttpContext c, Device d)
    {
        JsonObject all = [];
        if (Open(d))
        {
            // The addresses of the shop, as the shop gives them: they change from time to time.
            if (_places is { } p && DateTime.UtcNow - p.At < TimeSpan.FromHours(12)) all = JsonNode.Parse(p.Text)!.AsObject();
            else if (await AskAsync(c, Shop + "/v1/initialization", null, 8) is { Code: 200 } a) try { all = JsonNode.Parse(a.Body)?["Resources"]?.DeepClone().AsObject() ?? []; _places = (DateTime.UtcNow, all.ToJsonString()); } catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
        }
        var home = Home(c);
        foreach (var (key, value) in new Dictionary<string, string>
        {
            ["image_host"] = Root(c), ["image_url_template"] = home + "/v1/books/{ImageId}/thumbnail/{Width}/{Height}/false/image.jpg", ["image_url_quality_template"] = home + "/v1/books/{ImageId}/thumbnail/{Width}/{Height}/{Quality}/{IsGreyscale}/image.jpg",
            ["library_sync"] = home + "/v1/library/sync", ["library_items"] = home + "/v1/user/library", ["library_metadata"] = home + "/v1/library/{Ids}/metadata", ["reading_state"] = home + "/v1/library/{Ids}/state", ["delete_entitlement"] = home + "/v1/library/{Ids}",
            ["tags"] = home + "/v1/library/tags", ["delete_tag"] = home + "/v1/library/tags/{TagId}", ["tag_items"] = home + "/v1/library/tags/{TagId}/Items", ["delete_tag_items"] = home + "/v1/library/tags/{TagId}/items/delete",
            ["get_tests_request"] = home + "/v1/analytics/gettests", ["post_analytics_event"] = home + "/v1/analytics/event",
        }) all[key] = value;
        if (d.Passages) all["reading_services_host"] = Root(c);
        c.Response.Headers["x-kobo-apitoken"] = "e30="; return Results.Json(new JsonObject { ["Resources"] = all });
    }

    private async Task<IResult> SignInAsync(HttpContext c, Device d)
    {
        // With the shop, the device is signed in there and nowhere else.
        if (Open(d)) return await ElseAsync(c, d, "v1/auth/" + c.Request.RouteValues["way"], Shop);
        var asked = await Body(c); static string Any() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        return Say(new { AccessToken = Any(), RefreshToken = Any(), TokenType = "Bearer", TrackingId = Guid.NewGuid().ToString(), UserKey = Str(asked?["UserKey"]) ?? "" });
    }

    // ------------------------------------------------------------------ what is new

    private sealed record Place(int V, int N, string? S);
    private static Place Said(string? token) { try { return token is { Length: > 0 and < 60_000 } ? JsonSerializer.Deserialize<Place>(Convert.FromBase64String(token)) ?? new(1, -1, null) : new(1, -1, null); } catch (Exception ex) when (ex is FormatException or JsonException) { return new(1, -1, null); } }

    public async Task<(List<int> Want, Dictionary<string, List<int>> Shelves)> WantedAsync(Device d, CancellationToken ct)
    {
        var want = new List<int>(); var shelves = new Dictionary<string, List<int>>();
        foreach (var s in d.Shelves) { var ids = (await host.FindAsync(s.Query, d.User, 2000, ct)).Where(i => !d.Out.Contains(i)).ToList(); shelves[s.Id] = ids; want.AddRange(ids); }
        want.AddRange(d.Books); return ([.. want.Distinct().Take(5000)], shelves);
    }
    private static string Stamp(DeviceBook b) => Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(string.Join('\n', b.Version, b.Title, b.Authors, b.Series, b.Number, b.Cover, b.Publisher))))[..16];

    private async Task<IResult> SyncAsync(HttpContext c, Device d)
    {
        var ct = c.RequestAborted; var said = Said(c.Request.Headers["x-kobo-synctoken"].FirstOrDefault());
        // A device that starts over has nothing; one that comes back with the last turn has all of it; one that lost it in the way is told again.
        d = store.Change(d.Id, o =>
        {
            if (said.N < 0) return o with { Has = [], Tags = [], Going = [], GoingTags = [], Turn = o.Turn + 1 };
            if (said.N != o.Turn) return o with { Going = [], GoingTags = [] };
            var has = new Dictionary<int, Had>(o.Has); foreach (var (id, h) in o.Going) if (h == null) has.Remove(id); else has[id] = h;
            var tags = new Dictionary<string, string>(o.Tags); foreach (var (id, t) in o.GoingTags) if (t == null) tags.Remove(id); else tags[id] = t;
            return o with { Has = has, Tags = tags, Going = [], GoingTags = [] };
        })!;
        var (want, shelves) = await WantedAsync(d, ct); var list = new JsonArray(); var going = new Dictionary<int, Had?>(); var tagged = new Dictionary<string, string?>(); var more = false; var home = Home(c); var now = DateTime.UtcNow;
        foreach (var id in d.Has.Keys.Except(want).ToList()) { if (list.Count >= Page) { more = true; break; } list.Add(new JsonObject { ["ChangedEntitlement"] = new JsonObject { ["BookEntitlement"] = Owned(Name(id), now, true), ["BookMetadata"] = new JsonObject { ["CrossRevisionId"] = Name(id), ["EntitlementId"] = Name(id), ["RevisionId"] = Name(id), ["WorkId"] = Name(id), ["Title"] = Name(id) } } }); going[id] = null; }
        var changed = (await host.ChangedAsync(d.User, now.AddDays(-400), ct)).ToHashSet();
        foreach (var some in want.Chunk(200))
        {
            if (more) break;
            foreach (var b in await host.BooksAsync(some, d.User, ct))
            {
                if (b.Format != "epub") continue; var had = d.Has.GetValueOrDefault(b.Id); var stamp = Stamp(b); var at = b.Place?.At ?? DateTime.MinValue; var fresh = b.Place is { Percent: > 0 } or { Finished: true } && (had == null || at > had.PlaceAt.AddMilliseconds(5)) && changed.Contains(b.Id);
                if (had?.Stamp == stamp && !fresh) continue; if (list.Count >= Page) { more = true; break; }
                _names[Name(b.Id)] = b.Id;
                if (had == null) list.Add(new JsonObject { ["NewEntitlement"] = new JsonObject { ["BookEntitlement"] = Owned(Name(b.Id), b.AddedAt, false), ["BookMetadata"] = About(b, home), ["ReadingState"] = await WhereAsync(b, ct) } });
                else
                {
                    if (had.Stamp != stamp) list.Add(new JsonObject { ["ChangedEntitlement"] = new JsonObject { ["BookEntitlement"] = Owned(Name(b.Id), b.AddedAt, false), ["BookMetadata"] = About(b, home) } });
                    if (fresh) list.Add(new JsonObject { ["ChangedReadingState"] = new JsonObject { ["ReadingState"] = await WhereAsync(b, ct) } });
                }
                going[b.Id] = new(stamp, at);
            }
        }
        if (!more)
        {
            // The shelves come last: the device has their books by then.
            foreach (var s in d.Shelves)
            {
                var ids = shelves[s.Id].Where(i => d.Has.ContainsKey(i) || going.GetValueOrDefault(i) != null).ToList(); var stamp = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(s.Name + "\n" + string.Join(',', ids.Order()))))[..16]; if (d.Tags.GetValueOrDefault(s.Id) == stamp) continue;
                list.Add(new JsonObject { [d.Tags.ContainsKey(s.Id) ? "ChangedTag" : "NewTag"] = new JsonObject { ["Tag"] = new JsonObject { ["Created"] = T(d.CreatedAt), ["Id"] = s.Id, ["LastModified"] = T(now), ["Name"] = s.Name, ["Type"] = "UserTag", ["Items"] = new JsonArray([.. ids.Select(i => (JsonNode)new JsonObject { ["RevisionId"] = Name(i), ["Type"] = "ProductRevisionTagItem" })]) } } }); tagged[s.Id] = stamp;
            }
            foreach (var id in d.Tags.Keys.Except(d.Shelves.Select(s => s.Id)).ToList()) { list.Add(new JsonObject { ["DeletedTag"] = new JsonObject { ["Tag"] = new JsonObject { ["Id"] = id, ["LastModified"] = T(now) } } }); tagged[id] = null; }
        }
        var ours = list.Count; var shop = said.S;
        if (!more && Open(d) && await AskAsync(c, Shop + "/v1/library/sync" + c.Request.QueryString, h => { h.Remove("x-kobo-synctoken"); if (shop != null) h.TryAddWithoutValidation("x-kobo-synctoken", shop); }, 25) is { Code: 200 } a)
            try
            {
                foreach (var x in (JsonNode.Parse(a.Body) as JsonArray)?.Select(x => x?.DeepClone()).ToList() ?? []) list.Add(x);
                var next = a.Headers.GetValueOrDefault("x-kobo-synctoken"); more = next is { Length: < 30_000 } && next != shop && a.Headers.GetValueOrDefault("x-kobo-sync") == "continue"; if (next is { Length: < 30_000 }) shop = next;
            }
            catch (JsonException) { }
        d = store.Change(d.Id, o => o with { Turn = o.Turn + 1, Going = going, GoingTags = tagged, Out = o.Out.Where(i => !going.ContainsKey(i)).ToList(), Log = ours == 0 ? o.Log : [new(now, "sent", going.Count), .. o.Log.Take(29)] })!;
        c.Response.Headers["x-kobo-sync"] = more ? "continue" : ""; c.Response.Headers["x-kobo-synctoken"] = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new Place(1, d.Turn, shop)));
        return Results.Json(list);
    }

    private static JsonObject Owned(string name, DateTime at, bool gone) => new()
    {
        ["Accessibility"] = "Full", ["ActivePeriod"] = new JsonObject { ["From"] = T(DateTime.UtcNow) }, ["Created"] = T(at), ["CrossRevisionId"] = name, ["Id"] = name, ["IsHiddenFromArchive"] = gone, ["IsLocked"] = false, ["IsRemoved"] = gone,
        ["LastModified"] = T(DateTime.UtcNow), ["OriginCategory"] = "Imported", ["RevisionId"] = name, ["Status"] = "Active",
    };

    private JsonObject About(DeviceBook b, string home)
    {
        var name = Name(b.Id); var people = (b.Authors ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(6).ToArray(); const string none = "00000000-0000-0000-0000-000000000001";
        var o = new JsonObject
        {
            ["Categories"] = new JsonArray(none), ["ContributorRoles"] = new JsonArray([.. people.Select(p => (JsonNode)new JsonObject { ["Name"] = p })]), ["Contributors"] = new JsonArray([.. people.Select(p => (JsonNode)p!)]), ["CoverImageId"] = b.Cover == null ? name : $"{name}-{Store.Digest(b.Cover)[..8]}",
            ["CrossRevisionId"] = name, ["CurrentDisplayPrice"] = new JsonObject { ["CurrencyCode"] = "USD", ["TotalAmount"] = 0 }, ["CurrentLoveDisplayPrice"] = new JsonObject { ["TotalAmount"] = 0 }, ["Description"] = b.Summary ?? "", ["EntitlementId"] = name, ["ExternalIds"] = new JsonArray(), ["Genre"] = none,
            ["DownloadUrls"] = new JsonArray(new JsonObject { ["Format"] = "KEPUB", ["Size"] = b.Size, ["Url"] = $"{home}/v1/books/{name}/file/kepub", ["Platform"] = "Generic" }),
            ["IsEligibleForKoboLove"] = false, ["IsInternetArchive"] = false, ["IsPreOrder"] = false, ["IsSocialEnabled"] = true, ["Language"] = b.Language is { Length: >= 2 } l ? l[..2].ToLowerInvariant() : "en", ["PhoneticPronunciations"] = new JsonObject(),
            ["PublicationDate"] = $"{Math.Clamp(b.Year ?? 2000, 1, 9999):0000}-01-01T00:00:00Z", ["Publisher"] = new JsonObject { ["Imprint"] = "", ["Name"] = b.Publisher ?? "" }, ["RevisionId"] = name, ["Title"] = b.Title, ["WorkId"] = name,
        };
        if (b.Isbn != null) o["ISBN"] = b.Isbn;
        if (b.Series != null) o["Series"] = new JsonObject { ["Id"] = new Guid(MD5.HashData(Encoding.UTF8.GetBytes("athenaeum.series." + b.Series.ToLowerInvariant()))).ToString(), ["Name"] = b.Series, ["Number"] = (b.Number ?? 1).ToString("0.##", CultureInfo.InvariantCulture), ["NumberFloat"] = b.Number ?? 1 };
        return o;
    }

    // ------------------------------------------------------------------ where one is

    private readonly ConcurrentDictionary<string, (DateTime At, List<Kepub.Part> Parts)> _open = new();
    /// <summary>The pages of a book, kept open for a moment: a device says ten things in a row about the same one.</summary>
    private List<Kepub.Part> Parts(DeviceBook b)
    {
        foreach (var (k, v) in _open) if (DateTime.UtcNow - v.At > TimeSpan.FromMinutes(5)) _open.TryRemove(k, out _);
        return _open.GetOrAdd(b.Version + b.Id, _ => { try { using var zip = ZipFile.OpenRead(b.File); return (DateTime.UtcNow, Kepub.Parts(zip)); } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException) { return (DateTime.UtcNow, []); } }).Parts;
    }

    private Task<JsonObject> WhereAsync(DeviceBook b, CancellationToken ct) => Task.Run(() =>
    {
        var p = b.Place; var at = T(p?.At ?? b.AddedAt); var name = Name(b.Id); var begun = p is { Percent: > 0 }; var done = p?.Finished == true;
        var mark = new JsonObject { ["LastModified"] = at };
        if (begun)
        {
            mark["ProgressPercent"] = Math.Round((done ? 1 : p!.Percent) * 100);
            var parts = Parts(b);
            if (Kepub.Locate(parts, p!.Pointer) is { } x) { var last = Kepub.Spans(parts[x.Part].Page)[^1]; mark["ContentSourceProgressPercent"] = Math.Round(100.0 * x.Span.Flat / Math.Max(1, last.Flat + last.To - last.From)); mark["Location"] = new JsonObject { ["Source"] = parts[x.Part].File, ["Type"] = "KoboSpan", ["Value"] = x.Span.Id }; }
        }
        return new JsonObject
        {
            ["EntitlementId"] = name, ["Created"] = T(b.AddedAt), ["LastModified"] = at, ["PriorityTimestamp"] = at, ["Statistics"] = new JsonObject { ["LastModified"] = at }, ["CurrentBookmark"] = mark,
            ["StatusInfo"] = new JsonObject { ["LastModified"] = at, ["Status"] = done ? "Finished" : begun ? "Reading" : "ReadyToRead", ["TimesStartedReading"] = begun ? 1 : 0 },
        };
    }, ct);

    private async Task<DeviceBook?> OneAsync(Device d, string name, CancellationToken ct) => Item(d, name) is { } id ? (await host.BooksAsync([id], d.User, ct)).FirstOrDefault() : null;

    private async Task<IResult> BookAsync(HttpContext c, Device d, string name) => await OneAsync(d, name, c.RequestAborted) is { } b ? Results.Json(new JsonArray(About(b, Home(c)))) : await ElseAsync(c, d, $"v1/library/{name}/metadata", Shop);
    private async Task<IResult> StateAsync(HttpContext c, Device d, string name) => await OneAsync(d, name, c.RequestAborted) is { } b ? Results.Json(new JsonArray(await WhereAsync(b, c.RequestAborted))) : await ElseAsync(c, d, $"v1/library/{name}/state", Shop);

    private async Task<IResult> ReadAsync(HttpContext c, Device d, string name)
    {
        var ct = c.RequestAborted; if (await OneAsync(d, name, ct) is not { } b) return await ElseAsync(c, d, $"v1/library/{name}/state", Shop);
        var ok = new JsonObject { ["Result"] = "Success" };
        if ((await Body(c))?["ReadingStates"] is JsonArray { Count: > 0 } states && states[0] is JsonObject s)
        {
            var mark = s["CurrentBookmark"]; var info = s["StatusInfo"]; var status = Str(info?["Status"]); var percent = Num(mark?["ProgressPercent"]); var at = new[] { mark?["LastModified"], info?["LastModified"], s["LastModified"] }.Where(x => x != null).Select(When).DefaultIfEmpty(DateTime.UtcNow).Max();
            string? pointer = null; var place = mark?["Location"]; double? share = null;
            if (Kepub.IdIn(Str(place?["Value"])) is { } id)
            {
                var parts = await Task.Run(() => Parts(b), ct); var part = Kepub.PartOf(parts, Str(place?["Source"]));
                if (part >= 0 && Kepub.Spans(parts[part].Page).FirstOrDefault(x => x.Id == id) is { } span) { pointer = Kepub.Pointer(part, span.Node, span.From); share = Kepub.Share(parts, part, span.Flat); }
            }
            var done = status == "Finished"; var here = done ? 1 : share ?? percent / 100;
            // "Not read" on the device takes nothing away here.
            if (here is > 0 && status != "ReadyToRead")
            {
                // The minutes the device counted since the last time it told them.
                var spent = Num(s["Statistics"]?["SpentReadingMinutes"]); double? seconds = null; var key = (d.Id, b.Id); if (spent is { } m) { if (_spent.TryGetValue(key, out var was) && m >= was) seconds = (m - was) * 60; _spent[key] = m; }
                if (await host.SavePlaceAsync(d.User, b.Id, new(here.Value, done, at) { Pointer = pointer }, "kobo", d.Name, seconds, ct))
                    store.Change(d.Id, o => { var has = new Dictionary<int, Had>(o.Has); if (has.TryGetValue(b.Id, out var h)) has[b.Id] = h with { PlaceAt = at }; return o with { Has = has, Log = [new(DateTime.UtcNow, "place", 1), .. o.Log.Where((l, i) => i > 0 || l.What != "place" || DateTime.UtcNow - l.At > TimeSpan.FromMinutes(30)).Take(29)] }; });
            }
        }
        return Results.Json(new JsonObject { ["RequestResult"] = "Success", ["UpdateResults"] = new JsonArray(new JsonObject { ["EntitlementId"] = name, ["CurrentBookmarkResult"] = ok.DeepClone(), ["StatisticsResult"] = ok.DeepClone(), ["StatusInfoResult"] = ok }) });
    }
    private readonly ConcurrentDictionary<(string, int), double> _spent = new();

    private async Task<IResult> OutAsync(HttpContext c, Device d, string name)
    {
        if (Item(d, name) is not { } id) return await ElseAsync(c, d, $"v1/library/{name}", Shop);
        store.Change(d.Id, o => { var has = new Dictionary<int, Had>(o.Has); has.Remove(id); return o with { Has = has, Books = [.. o.Books.Where(i => i != id)], Out = [.. o.Out.Append(id).Distinct().TakeLast(3000)] }; });
        return Results.NoContent();
    }

    // ------------------------------------------------------------------ files and covers

    private readonly SemaphoreSlim _press = new(2, 2);
    private async Task<IResult> FileAsync(HttpContext c, Device d, string name, string kind)
    {
        if (await OneAsync(d, name, c.RequestAborted) is not { Format: "epub" } b || !File.Exists(b.File)) return Results.NotFound();
        var made = Path.Combine(store.Folder, "books", $"{b.Id}-{Store.Digest(b.Version)[..12]}.kepub.epub");
        if (kind == "kepub" && !File.Exists(made) && !b.FileName.EndsWith(".kepub.epub", StringComparison.OrdinalIgnoreCase))
        {
            await _press.WaitAsync(c.RequestAborted);
            try { if (!File.Exists(made)) { Tidy(); await Task.Run(() => Kepub.Make(b.File, made)); } }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or System.Xml.XmlException) { log.LogWarning("A book could not be prepared for a Kobo, it goes as it is: {Error}", ex.Message); }
            finally { _press.Release(); }
        }
        var use = File.Exists(made) ? made : b.File; try { File.SetLastAccessTimeUtc(use == made ? made : throw new IOException(), DateTime.UtcNow); } catch (IOException) { }
        return Results.File(use, "application/epub+zip", $"{b.Id}.kepub.epub", enableRangeProcessing: true);
    }
    /// <summary>Books that were prepared and that no device has taken for two months.</summary>
    private void Tidy() { try { foreach (var f in new DirectoryInfo(Path.Combine(store.Folder, "books")).EnumerateFiles("*.epub")) if (DateTime.UtcNow - f.LastAccessTimeUtc > TimeSpan.FromDays(60)) f.Delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    private async Task<IResult> CoverAsync(HttpContext c, Device d, string name, int width, int height, string grey)
    {
        if (Item(d, name) is { } id) { if (await host.CoverAsync(id, d.User, width, height, grey.Equals("true", StringComparison.OrdinalIgnoreCase), c.RequestAborted) is not { } data) return Results.NotFound(); c.Response.Headers.CacheControl = "private, max-age=604800"; return Results.Bytes(data, "image/jpeg"); }
        // A book of the shop.
        return Open(d) && Guid.TryParse(name, out _) ? Results.Redirect($"https://cdn.kobo.com/book-images/{name}/{width}/{height}/false/image.jpg") : Results.NotFound();
    }

    // ------------------------------------------------------------------ passages

    private static string Color(string? hex)
    {
        if (hex is not { Length: 7 } || !int.TryParse(hex[1..], NumberStyles.HexNumber, null, out var v)) return "yellow";
        int D(string h) { var w = int.Parse(h[1..], NumberStyles.HexNumber); var (r, g, b) = ((v >> 16) - (w >> 16), (v >> 8 & 255) - (w >> 8 & 255), (v & 255) - (w & 255)); return r * r + g * g + b * b; }
        return Colors[Enumerable.Range(0, 4).MinBy(i => D(Hex[i]))];
    }

    private async Task<IResult> MarkedAsync(HttpContext c, Device d, string name)
    {
        var ct = c.RequestAborted; if (await OneAsync(d, name, ct) is not { } b) return await ElseAsync(c, d, $"api/v3/content/{name}/annotations", ShopNotes);
        var body = await Body(c); var made = new List<DeviceMark>(); var parts = await Task.Run(() => Parts(b), ct); var now = DateTime.UtcNow;
        foreach (var a in (body?["updatedAnnotations"] as JsonArray)?.OfType<JsonObject>().Take(3000) ?? [])
        {
            if (Str(a["id"]) is not { Length: > 0 } key) continue; var span = a["location"]?["span"]; var part = Kepub.PartOf(parts, Str(span?["chapterFilename"])); var spans = part < 0 ? [] : Kepub.Spans(parts[part].Page);
            Kepub.Span? One(string field) => Kepub.IdIn(Str(span?[field])) is { } id ? spans.FirstOrDefault(s => s.Id == id) : null; var from = One("startPath"); var to = One("endPath") ?? from; var type = Str(a["type"]);
            int A(string field, Kepub.Span s) => s.From + (int)Math.Clamp(Num(span?[field]) ?? 0, 0, s.To - s.From);
            made.Add(new(key, from != null ? Kepub.Share(parts, part, from.Flat) : Num(span?["chapterProgress"]) ?? 0, When(a["clientLastModifiedUtc"]))
            {
                Text = type == "dogear" ? null : Str(a["highlightedText"]), Note = Str(a["noteText"]), Chapter = Str(span?["chapterTitle"]), Color = Color(Str(a["highlightColor"])),
                Pointer = from == null ? null : Kepub.Pointer(part, from.Node, A("startChar", from)), PointerEnd = to == null || type == "dogear" ? null : Kepub.Pointer(part, to.Node, A("endChar", to)),
            });
        }
        foreach (var id in (body?["deletedAnnotationIds"] as JsonArray)?.Select(Str).OfType<string>().Take(3000) ?? []) made.Add(new(id, 0, now) { Gone = true });
        var n = await host.SaveMarksAsync(d.User, b.Id, made, "kobo", ct); if (n > 0) store.Change(d.Id, o => o with { Log = [new(now, "marks", n), .. o.Log.Take(29)] });
        return Results.NoContent();
    }

    private static string Tag(IReadOnlyList<DeviceMark> all) => $"W/\"{Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(string.Join('|', all.Select(m => $"{m.Key}{m.At.Ticks}")))))[..20]}\"";
    private async Task<IResult> NotesAsync(HttpContext c, Device d, string name)
    {
        var ct = c.RequestAborted; if (await OneAsync(d, name, ct) is not { } b) return await ElseAsync(c, d, $"api/v3/content/{name}/annotations", ShopNotes);
        var all = (await host.MarksAsync(d.User, b.Id, false, ct)).Where(m => m.Pointer != null).ToList(); var tag = Tag(all); c.Response.Headers.ETag = tag;
        if (c.Request.Headers.IfNoneMatch.FirstOrDefault() == tag) return Results.StatusCode(304);
        var parts = await Task.Run(() => Parts(b), ct); var list = new JsonArray();
        foreach (var m in all)
        {
            if (Kepub.Locate(parts, m.Pointer) is not { } from) continue; var to = Kepub.Locate(parts, m.PointerEnd) is { } e && e.Part == from.Part ? e : from; var spans = Kepub.Spans(parts[from.Part].Page); var last = spans[^1];
            static string P(string id) => "span#" + id.Replace(".", "\\."); if (m.Text == null) to = from;
            var o = new JsonObject
            {
                ["id"] = m.Key, ["type"] = m.Text == null ? "dogear" : m.Note != null ? "note" : "highlight", ["attachments"] = new JsonObject(), ["context"] = null, ["clientLastModifiedUtc"] = T(m.At), ["highlightedText"] = m.Text ?? "",
                ["location"] = new JsonObject { ["span"] = new JsonObject { ["chapterFilename"] = parts[from.Part].File, ["chapterProgress"] = Math.Round(from.Span.Flat / (double)Math.Max(1, last.Flat + last.To - last.From), 4), ["chapterTitle"] = m.Chapter ?? "", ["startPath"] = P(from.Span.Id), ["startChar"] = from.Letter, ["endPath"] = P(to.Span.Id), ["endChar"] = m.Text != null && to == from ? Math.Min(from.Span.To - from.Span.From, from.Letter + m.Text.Length) : to.Letter } },
            };
            if (m.Text != null) o["highlightColor"] = Hex[Math.Max(0, Array.IndexOf(Colors, m.Color))]; if (m.Note != null) o["noteText"] = m.Note; list.Add(o);
        }
        return Results.Json(new JsonObject { ["annotations"] = list, ["nextPageOffsetToken"] = null });
    }

    /// <summary>The device says what it knows of each book; it is told which ones have something new.</summary>
    private async Task<IResult> NewsAsync(HttpContext c, Device d)
    {
        var news = new JsonArray();
        foreach (var x in (await Body(c) as JsonArray)?.OfType<JsonObject>().Take(500) ?? [])
            if (Str(x["ContentId"] ?? x["contentId"]) is { } name && Item(d, name) is { } id) { var all = (await host.MarksAsync(d.User, id, false, c.RequestAborted)).Where(m => m.Pointer != null).ToList(); if (Str(x["etag"] ?? x["Etag"] ?? x["ETag"]) != Tag(all)) news.Add(name); }
        return Results.Json(news);
    }

    // ------------------------------------------------------------------ the rest belongs to the shop

    private sealed record Answer(int Code, string Body, string? Mime, Dictionary<string, string> Headers);
    private static readonly HashSet<string> Kept = new(StringComparer.OrdinalIgnoreCase) { "Host", "Connection", "Content-Length", "Transfer-Encoding", "Cookie", "Accept-Encoding", "X-Forwarded-For", "X-Forwarded-Proto", "X-Forwarded-Host", "X-Real-IP", "CF-Connecting-IP", "CF-Ray", "CF-IPCountry", "CF-Visitor", "CDN-Loop", "Origin", "Referer" };

    private async Task<Answer?> AskAsync(HttpContext c, string url, Action<System.Net.Http.Headers.HttpRequestHeaders>? change, int seconds, byte[]? body = null)
    {
        using var ask = new HttpRequestMessage(new HttpMethod(body == null ? "GET" : c.Request.Method), url);
        if (body is { Length: > 0 }) { ask.Content = new ByteArrayContent(body); if (c.Request.ContentType is { } t) ask.Content.Headers.TryAddWithoutValidation("Content-Type", t); }
        foreach (var (k, v) in c.Request.Headers) if (!Kept.Contains(k) && !k.StartsWith("Content-", StringComparison.OrdinalIgnoreCase)) ask.Headers.TryAddWithoutValidation(k, v.ToArray());
        change?.Invoke(ask.Headers);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(c.RequestAborted); limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            using var client = http.CreateClient("kobo"); using var r = await client.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, limit.Token); if (r.Content.Headers.ContentLength > 20_000_000) return null;
            return new((int)r.StatusCode, await r.Content.ReadAsStringAsync(limit.Token), r.Content.Headers.ContentType?.ToString(), r.Headers.ToDictionary(h => h.Key.ToLowerInvariant(), h => string.Join(",", h.Value)));
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !c.RequestAborted.IsCancellationRequested) { log.LogInformation("The Kobo shop did not answer: {Error}", ex.Message); return null; }
    }

    private async Task<IResult> ElseAsync(HttpContext c, Device d, string rest, string to)
    {
        if (!Open(d)) return Results.Json(new { }, statusCode: HttpMethods.IsGet(c.Request.Method) ? 200 : 204);
        // Only what a device asks for, and only on the servers of the shop.
        if (rest.Contains("..") || rest.Contains('\\') || !rest.StartsWith("v1/") && !rest.StartsWith("api/v3/")) return Results.NotFound();
        var url = $"{to}/{string.Join('/', rest.Split('/').Select(Uri.EscapeDataString))}{c.Request.QueryString}";
        // It follows a question elsewhere; it would turn anything else into one.
        if (HttpMethods.IsGet(c.Request.Method)) return Results.Redirect(url, false, true);
        using var m = new MemoryStream(); if (c.Request.ContentLength is > 4_000_000) return Results.StatusCode(413); await c.Request.Body.CopyToAsync(m, c.RequestAborted);
        return await AskAsync(c, url, null, 25, m.ToArray()) is { } a ? Results.Text(a.Body, a.Mime ?? "application/json", statusCode: a.Code) : Results.Json(new { }, statusCode: 502);
    }
}
