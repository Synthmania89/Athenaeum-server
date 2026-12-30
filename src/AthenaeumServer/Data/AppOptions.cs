using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Data;

/// <summary>Startup configuration from appsettings.json, section "Athenaeum".</summary>
public class AppOptions
{
    /// <summary>Database, thumbnails, page cache and logs live here. Put it on a fast local disk.
    /// Empty = %ProgramData%\Athenaeum on Windows, ./data next to the program elsewhere.</summary>
    public string DataDir { get; set; } = "";
    /// <summary>
    /// Signs sign-in tokens. Empty = generated on first start and kept in DataDir/token-secret.txt.
    /// Set it only to let an external portal sign users in (same value on both sides).
    /// </summary>
    public string TokenSecret { get; set; } = "";
    /// <summary>Allows /api/auth/dev-login. Never enable on an exposed server.</summary>
    public bool AllowDevLogin { get; set; }
    /// <summary>
    /// Reverse proxies that are neither on this machine nor on a private network: addresses or networks ("203.0.113.7", "203.0.113.0/24"), "*" for all.
    /// What others say about where a request comes from is not believed.
    /// </summary>
    public List<string> TrustedProxies { get; set; } = [];
    /// <summary>Full path to ffprobe; empty to look it up on PATH.</summary>
    public string? FfprobePath { get; set; }
    /// <summary>
    /// Base URL: the web interface and API also answer under this prefix
    /// ("/books" → https://example.com/books/). They always answer at the root too (http://localhost:8100/).
    /// </summary>
    public string BaseUrl { get; set; } = "";
    /// <summary>Libraries created on the very first start, when the database has none.</summary>
    public List<SeedLibrary> SeedLibraries { get; set; } = [];

    /// <summary>Metadata folder: covers, banners, avatars. Empty = DataDir.</summary>
    public string MetadataDir { get; set; } = "";
    /// <summary>Cache folder: extracted RAR/7z pages and rendered PDF pages. Empty = DataDir\cache.</summary>
    public string CacheDir { get; set; } = "";

    public string MetadataRoot => string.IsNullOrWhiteSpace(MetadataDir) ? DataDir : MetadataDir;
    public string CacheRoot => string.IsNullOrWhiteSpace(CacheDir) ? System.IO.Path.Combine(DataDir, "cache") : CacheDir;
    public string ThumbDir => System.IO.Path.Combine(MetadataRoot, "thumbs");
    public string PageCacheDir => System.IO.Path.Combine(CacheRoot, "pages");
    public string UploadDir => System.IO.Path.Combine(MetadataRoot, "uploads");
    /// <summary>Music for the pages, sent by an administrator.</summary>
    public string ThemeDir => System.IO.Path.Combine(MetadataRoot, "themes");
    public string LogDir => System.IO.Path.Combine(DataDir, "logs");
    public string PluginsDir => System.IO.Path.Combine(DataDir, "plugins");
    public string DbPath => System.IO.Path.Combine(DataDir, "athenaeum.db");
}

public class SeedLibrary
{
    public string Name { get; set; } = "";
    public LibraryKind Kind { get; set; }
    public List<string> Paths { get; set; } = [];
    public bool Adult { get; set; }
    public bool? FetchMetadata { get; set; }
    public GroupingMode Grouping { get; set; } = GroupingMode.Folder;
}

/// <summary>
/// Runtime settings editable from the admin page. Stored in the Settings table, cached in memory,
/// and applied immediately: nothing here needs a restart.
/// </summary>
public class SettingsService(IDbContextFactory<AppDb> dbf)
{
    public static readonly Dictionary<string, string> Defaults = new()
    {
        // The highest number given to an account of this server.
        ["accounts.last"] = "0",
        ["thumb.widths"] = "200,400,800",
        ["thumb.quality"] = "80",
        // Podcast feeds are read again after this many hours.
        ["podcasts.hours"] = "2",
        // OPDS readers, KOReader and Mihon may connect, with the name and password of an account.
        ["apps.others"] = "true",
        ["scan.intervalHours"] = "6",
        // Names that are always written so, or never taken (Care.NameRules); the fields an administrator made; and who is asked first for each thing.
        ["names.rules"] = "[]", ["fields.custom"] = "[]", ["metadata.fields"] = "{}",
        // The tools that write in the folders of the books: off, and nothing on the disk is ever renamed or written.
        ["tools.files"] = "false",
        // Where files that are brought wait for somebody to put them away (Care.Quay): empty, in the data folder. And how books are called when they are put away.
        ["quay.folder"] = "", ["quay.maxMb"] = "4000", ["names.pattern.book"] = "", ["names.pattern.audiobook"] = "", ["names.pattern.comic"] = "", ["names.pattern.manga"] = "", ["names.pattern.podcast"] = "",
        // The address people type, for the links that are sent; the mail server; one account for the whole house (OpenID Connect).
        ["site.url"] = "",
        // Work in the background that was stopped for a while (Background.Desk).
        ["tasks.paused"] = "",
        ["mail.host"] = "", ["mail.port"] = "587", ["mail.tls"] = "auto", ["mail.user"] = "", ["mail.password"] = "", ["mail.from"] = "", ["mail.maxMb"] = "25",
        ["oidc.on"] = "false", ["oidc.issuer"] = "", ["oidc.client"] = "", ["oidc.secret"] = "", ["oidc.name"] = "", ["oidc.create"] = "true", ["oidc.byName"] = "false", ["oidc.adminGroup"] = "",
        ["scan.watchFolders"] = "true",
        ["scan.threads"] = "2",
        ["cache.pagesMaxGb"] = "5",
        ["reader.pageQuality"] = "85",
        ["home.rowSize"] = "24",
        ["home.spotlight"] = "random",
        ["home.spotlightCount"] = "8",
        ["home.spotlightLibraries"] = "",
        ["home.spotlightRequireBanner"] = "true",
        ["home.sections"] = "continue,upNext,recentlyAdded,recentlyUpdated",
        ["ui.customCss"] = "",
        ["plugins.repositories"] = """[{"name":"Athenaeum","url":"https://github.com/Synthmania89/athenaeum-server/releases/latest/download/manifest.json"}]""",
        // How books are called: the series of books, the volume, the title, in the order they are read.
        [Titles.Setting] = Titles.Default,
        ["site.name"] = "Athenaeum",
        // Optional external portal (single sign-on): shown as a button on the login page when set.
        ["auth.portalUrl"] = "",
        ["auth.portalName"] = "",
        // Page of the portal that checks passwords for this server's login page; empty = next to auth.portalUrl.
        ["auth.portalVerifyUrl"] = "",
        // Login page: every member's picture and name to pick from.
        ["login.showProfiles"] = "true",
        // What is behind the sign-in page: "glass", "stars", "shelves", "aurora", "rain" or "none".
        ["login.scene"] = "glass",
        // Quick sign-in with a code, from a device that is already signed in.
        ["login.quick"] = "true",
        // The dashboard asks GitHub whether a newer server is out.
        ["updates.check"] = "true",
        ["ui.font"] = "Outfit",
        ["ui.theme"] = "dark-cinema",
        // The owl and the letters: rainbow, or in the theme colours a (uncial) or b (royal).
        ["ui.logo"] = "rainbow",
        ["metadata.custom"] = "[]",
        ["metadata.order.comic"] = "comicvine,metron,gcd,itunes,googlebooks,inventaire,wikidata",
        ["metadata.order.manga"] = "mangadex,anilist,mangaupdates,mal,kitsu,wikidata",
        // Sources of pictures by kind of library. Empty: the server chooses.
        ["images.order.comic"] = "", ["images.order.manga"] = "", ["images.order.book"] = "", ["images.order.audiobook"] = "", ["images.order.podcast"] = "",
        ["metadata.order.book"] = "openlibrary,googlebooks,hardcover,inventaire,wikidata,bookbrainz,itunes,gutenberg,archive",
        ["metadata.order.audiobook"] = "audiosilo,audiobookdb,openlibrary,googlebooks,hardcover,itunes,librivox,musicbrainz,bookbrainz,inventaire,wikidata,archive",
        // "personal", or "business": then only the sources whose conditions let a business use them are asked.
        ["metadata.usage"] = "personal",
        // "all", or "free": only pictures under a free licence are taken (public domain, CC0, CC BY, CC BY-SA).
        ["metadata.pictures"] = "all",
        // Portraits and biographies of authors and narrators.
        ["people.search"] = "true",
        // A rating for the books, comics and shows that have none.
        ["ratings.search"] = "true",
        // Set by the server: the podcasts have been looked for with the key of Podchaser.
        ["ratings.podchaser"] = "false",
        ["metadata.order.podcast"] = "itunes,podcastindex,podchaser,fyyd,rss",
        ["metadata.autoAfterScan"] = "true",
        ["metadata.autoMatchScore"] = "85",
        ["metadata.aggregate"] = "true",
        ["metadata.replaceCovers"] = "true",
        ["metadata.updateTitle"] = "false",
        ["metadata.retryDays"] = "30",
        // Banners: look at the films and series made from the books, and draw a window of glass when there is none.
        ["banners.search"] = "true",
        ["banners.glass"] = "true",
        // What the server draws: "glass", a stained-glass window, or "cinema", the cover out of focus in a dark room.
        ["banners.style"] = "glass",
        // On a phone, the cover of the book instead of a drawing, when no source has a tall picture.
        ["posters.cover"] = "false",
        // Per cent: 0 is sharp glass, 100 only its colours.
        ["banners.glassBlur"] = "50",
        // Sources that came with a new version are added once to the orders already saved: the ones known so far.
        ["metadata.sourcesKnown"] = "",
    };

    private Dictionary<string, string>? _cache;
    private readonly Lock _lock = new();

    public Dictionary<string, string> All()
    {
        lock (_lock)
        {
            if (_cache != null) return new(_cache);
            using var db = dbf.CreateDbContext();
            var merged = new Dictionary<string, string>(Defaults);
            foreach (var s in db.Settings.AsNoTracking()) merged[s.Key] = s.Value;
            _cache = merged;
            return new(_cache);
        }
    }

    /// <summary>What is never sent to a browser, not even an administrator's: it only says that something is there.</summary>
    public static readonly HashSet<string> Secrets = ["mail.password", "oidc.secret"];
    public const string Hidden = "••••••••";
    public Dictionary<string, string> Shown() { var all = All(); foreach (var k in Secrets) if (all.TryGetValue(k, out var v) && v.Length > 0) all[k] = Hidden; return all; }

    public string Get(string key) => All().TryGetValue(key, out var v) ? v : Defaults.GetValueOrDefault(key, "");
    public int GetInt(string key) => int.TryParse(Get(key), out var v) ? v : int.Parse(Defaults[key]);
    public bool GetBool(string key) => bool.TryParse(Get(key), out var v) && v;

    public int[] ThumbWidths => Get("thumb.widths").Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(s => int.TryParse(s.Trim(), out var w) ? w : 0).Where(w => w is >= 64 and <= 2000).Distinct().Order().ToArray() is { Length: > 0 } a ? a : [200, 400, 800];

    public void Save(IDictionary<string, string> values)
    {
        using var db = dbf.CreateDbContext();
        foreach (var (k, v) in values)
        {
            if (!Defaults.ContainsKey(k) || v == Hidden && Secrets.Contains(k)) continue;
            var row = db.Settings.Find(k);
            if (row == null) db.Settings.Add(new Setting { Key = k, Value = v });
            else row.Value = v;
        }
        db.SaveChanges();
        lock (_lock) _cache = null;
    }
}
