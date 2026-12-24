using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Plugins;

/// <summary>Kinds of library a provider can serve.</summary>
public enum MediaKind { Comic = 0, Manga = 1, Book = 2, Audiobook = 3, Podcast = 4 }

public enum SettingType { Text, Password, Number, Bool, Select, TextArea }

/// <summary>One field of a plugin's settings form. The admin page renders these natively, no HTML page needed.</summary>
public record PluginSetting(string Key, string Label, SettingType Type = SettingType.Text, string? Default = null,
    string? Help = null, IReadOnlyList<string>? Options = null);

/// <summary>JS or CSS file the frontend loads on every page (themes, UI tweaks).</summary>
public record ClientAsset(string Type, string Url);

/// <summary>
/// A plugin. Drop its DLL (and dependencies) in <c>data/plugins/&lt;Name&gt;/</c> and restart.
/// Built-in metadata providers implement the same contract.
/// </summary>
public interface IPlugin
{
    /// <summary>
    /// Yours for life: the server knows the plugin by it, so a zip with the same id is an update. Make one with
    /// <c>uuidgen</c> or <c>[guid]::NewGuid()</c>, never copy one. The same value goes in <c>plugin.json</c>.
    /// </summary>
    Guid Id { get; }
    string Name { get; }
    string Description { get; }
    /// <summary>Compared with the versions in the repositories to offer updates.</summary>
    Version Version { get; }
    IReadOnlyList<PluginSetting> Settings => [];
    IReadOnlyList<ClientAsset> ClientAssets => [];
    /// <summary>Register services, metadata providers (<see cref="IMetadataProvider"/>) and background tasks.</summary>
    void ConfigureServices(IServiceCollection services) { }
    /// <summary>Add HTTP endpoints. Use a prefix of your own: <c>/api/plugins/&lt;name&gt;/...</c>.</summary>
    void MapEndpoints(IEndpointRouteBuilder routes) { }
}

/// <summary>
/// A folder of its own for each plugin, inside the server's data folder: per-user data, caches.
/// Plugin endpoints get the signed-in user from the claims: NameIdentifier (id), Name, Role ("admin" or "user").
/// </summary>
public interface IPluginStorage
{
    string Folder(Guid pluginId);
}

/// <summary>Read access to a plugin's saved settings (API keys, options).</summary>
public interface IPluginSettings
{
    string? Get(Guid pluginId, string key);
    IReadOnlyDictionary<string, string> All(Guid pluginId);
}

/// <summary>What to look for. <see cref="Ids"/> holds ids already known ("isbn", "audible", "anilist", ...).</summary>
public record MetadataQuery(MediaKind Kind, string Title, string? Author = null, int? Year = null, string? Isbn = null,
    string? Language = null, double? Number = null, IReadOnlyDictionary<string, string>? Ids = null)
{
    /// <summary>Length of the recording in seconds, for an audiobook: tells one narration from another (server 2.2).</summary>
    public double? Duration { get; init; }
}

public record MetadataCandidate(string Provider, string ExternalId, string Title, int? Year = null, string? Author = null,
    string? CoverUrl = null, string? Description = null, string? Url = null, double Score = 0);

/// <summary>
/// What a picture is for. Cover: the cover of a printed book. Backdrop: a wide picture (about 16:9). Since server 2.2: Banner, a strip much
/// wider than high; Poster, a tall promotional picture that is not the cover; AudiobookCover, the square cover of a recording; Portrait, a person.
/// </summary>
public enum ImageKind { Cover = 0, Backdrop = 1, Logo = 2, Banner = 3, Poster = 4, AudiobookCover = 5, Portrait = 6 }

public record RemoteImage(string Url, ImageKind Kind = ImageKind.Cover, int? Width = null, int? Height = null, string? Language = null)
{
    /// <summary>Short caption in the picker ("Volume 3").</summary>
    public string? Label { get; init; }
    /// <summary>Who made the picture, when the source says so (server 2.2).</summary>
    public string? Author { get; init; }
    /// <summary>Its licence as the source writes it: "CC BY-SA 4.0", "Public domain". Null: not stated (server 2.2).</summary>
    public string? License { get; init; }
    public string? LicenseUrl { get; init; }
    /// <summary>Page of the picture at its source, for the credits (server 2.2).</summary>
    public string? Page { get; init; }
}

/// <summary>The place of a book in a series of books: "Dune", 2 (server 2.2).</summary>
public record SeriesPlace(string Name, double? Number = null, string? ExternalId = null);

/// <summary>An edition of a work, or a recording of it: <see cref="Format"/> is "print", "ebook" or "audiobook" (server 2.2).</summary>
public record EditionInfo(string Format)
{
    public string? ExternalId { get; init; }
    public string? Title { get; init; }
    public string? Isbn { get; init; }
    public string? Asin { get; init; }
    public string? Publisher { get; init; }
    public string? Language { get; init; }
    public int? Year { get; init; }
    public int? Pages { get; init; }
    /// <summary>Seconds, for a recording.</summary>
    public double? Duration { get; init; }
    public bool Abridged { get; init; }
    public IReadOnlyList<string> Narrators { get; init; } = [];
    public string? Url { get; init; }
}

public record MetadataResult
{
    public required string Provider { get; init; }
    public required string ExternalId { get; init; }
    public string? Url { get; init; }
    public string? Title { get; init; }
    public string? OriginalTitle { get; init; }
    public string? Summary { get; init; }
    public IReadOnlyList<string> Authors { get; init; } = [];
    public IReadOnlyList<string> Artists { get; init; } = [];
    public IReadOnlyList<string> Narrators { get; init; } = [];
    public IReadOnlyList<string> Genres { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
    public string? Publisher { get; init; }
    public string? Language { get; init; }
    public int? Year { get; init; }
    /// <summary>"ongoing", "ended", "hiatus", "cancelled".</summary>
    public string? Status { get; init; }
    public string? AgeRating { get; init; }
    public double? Rating { get; init; }
    public int? TotalVolumes { get; init; }
    public int? TotalChapters { get; init; }
    public IReadOnlyList<RemoteImage> Images { get; init; } = [];
    /// <summary>Country it was first published in, two letters ("JP", "KR", "CN"): tells a manga from a manhwa or a manhua (server 2.1).</summary>
    public string? Origin { get; init; }
    /// <summary>True: drawn in one long strip, read downwards (a webtoon). Null: the source does not say (server 2.1).</summary>
    public bool? LongStrip { get; init; }
    /// <summary>Other ids this provider knows (e.g. AniList returns the MyAnimeList id).</summary>
    public IReadOnlyDictionary<string, string> OtherIds { get; init; } = new Dictionary<string, string>();
    /// <summary>The series of books it belongs to, the main one first (server 2.2).</summary>
    public IReadOnlyList<SeriesPlace> InSeries { get; init; } = [];
}

/// <summary>
/// Fetches descriptions, genres, people and images from an online source. Register with
/// <c>services.AddSingleton&lt;IMetadataProvider, MyProvider&gt;()</c>.
/// </summary>
public interface IMetadataProvider
{
    /// <summary>Stable lowercase key, stored in series provider ids ("anilist", "comicvine").</summary>
    string Key { get; }
    string Name { get; }
    IReadOnlySet<MediaKind> Supports { get; }
    /// <summary>False when a required setting (an API key) is missing; the provider is then skipped.</summary>
    bool IsConfigured => true;
    Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct);
    Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct);
    /// <summary>Public page for an id, shown as a link on the series page.</summary>
    string? UrlFor(string externalId) => null;
    /// <summary>Label of the id field in the admin "Identify" and "External ids" forms ("AniList id", "ASIN").</summary>
    string IdLabel => $"{Name} id";
    /// <summary>True when this provider describes single books or episodes (Audible, Google Books) rather than whole series.</summary>
    bool PerItem => false;
}

/// <summary>Optional: every image a provider has for an entry (all volume covers, all banners) for the "Images" picker.</summary>
public interface IMetadataImageProvider
{
    Task<IReadOnlyList<RemoteImage>> GetImagesAsync(string externalId, CancellationToken ct);
}

/// <summary>Optional: every edition and recording a source knows of a work (server 2.2).</summary>
public interface IEditionProvider
{
    Task<IReadOnlyList<EditionInfo>> GetEditionsAsync(string externalId, CancellationToken ct);
}

/// <summary>
/// Who to look for: a name, what they did ("author", "narrator"; since server 2.3 also "artist", and "host" and "guest" of a podcast), and books they
/// are known for, to tell two people of the same name apart (server 2.2).
/// </summary>
public record PersonQuery(string Name, string Role, IReadOnlyList<string> Titles, string? Language = null, IReadOnlyDictionary<string, string>? Ids = null)
{
    /// <summary>What the notes of an episode say of them: "Matt McCusker is a comedian, writer and actor" (server 2.3).</summary>
    public string? About { get; init; }
}

/// <summary>One volume of a series of books. OtherTitles: its names in other languages. Summary: its text, when it comes along with the series (server 2.3).</summary>
public record SeriesVolume(string Title, double? Number = null, int? Year = null, string? ExternalId = null)
{
    public IReadOnlyList<string> OtherTitles { get; init; } = [];
    public string? Summary { get; init; }
}

/// <summary>A series of books as a whole, a saga or a trilogy: its own title, text, authors and pictures, and its volumes in their order (server 2.3).</summary>
public record BookSeriesResult(MetadataResult Entry, IReadOnlyList<SeriesVolume> Volumes);

/// <summary>Optional: a source that has a page for a series of books, and not only for each book (server 2.3).</summary>
public interface IBookSeriesProvider
{
    Task<IReadOnlyList<MetadataCandidate>> SearchSeriesAsync(MetadataQuery query, CancellationToken ct);
    /// <summary>Null when this number is that of a book, or of anything that is not a series.</summary>
    Task<BookSeriesResult?> GetSeriesAsync(string externalId, CancellationToken ct);
    /// <summary>Its page, when it is not at the same place as that of a book.</summary>
    string? SeriesUrlFor(string externalId) => null;
}

/// <summary>One episode of a podcast to look for (server 2.3).</summary>
public record EpisodeQuery(string Show, string Title)
{
    /// <summary>Address of the feed of the show, when it is known, and the ids of the show at the sources.</summary>
    public string? Feed { get; init; }
    public IReadOnlyDictionary<string, string> ShowIds { get; init; } = new Dictionary<string, string>();
    public DateTime? PublishedAt { get; init; }
    /// <summary>Seconds.</summary>
    public double Duration { get; init; }
}

/// <summary>One episode of a podcast, as a source describes it (server 2.3).</summary>
public record EpisodeResult(string Provider, string ExternalId, string Title)
{
    public string? Show { get; init; }
    public string? Feed { get; init; }
    public string? Guid { get; init; }
    public string? Summary { get; init; }
    public DateTime? PublishedAt { get; init; }
    public double? Duration { get; init; }
    /// <summary>Its own picture. Not that of the show.</summary>
    public string? Image { get; init; }
    public string? Url { get; init; }
    public IReadOnlyList<string> Hosts { get; init; } = [];
    public IReadOnlyList<string> Guests { get; init; } = [];
}

/// <summary>Optional: a source that knows single episodes of podcasts (server 2.3).</summary>
public interface IEpisodeProvider
{
    Task<IReadOnlyList<EpisodeResult>> FindEpisodesAsync(EpisodeQuery query, CancellationToken ct);
}

/// <summary>An author, an artist, a narrator, a host or a guest (server 2.2).</summary>
public record PersonInfo(string Provider, string ExternalId, string Name)
{
    public string? Summary { get; init; }
    /// <summary>Where the text comes from and its licence: "Wikipedia (CC BY-SA 4.0)".</summary>
    public string? SummaryCredit { get; init; }
    public string? SummaryUrl { get; init; }
    public int? Born { get; init; }
    public int? Died { get; init; }
    public string? Url { get; init; }
    public RemoteImage? Portrait { get; init; }
    public IReadOnlyDictionary<string, string> OtherIds { get; init; } = new Dictionary<string, string>();
}

/// <summary>Optional: a source that knows people. Null when it is not sure who it is: no portrait is better than the wrong one (server 2.2).</summary>
public interface IPersonProvider
{
    Task<PersonInfo?> FindPersonAsync(PersonQuery query, CancellationToken ct);
}

/// <summary>Somebody a source knows under a name. The administrator chooses, so a source gives all those it has (server 2.3).</summary>
public record PersonCandidate(string Provider, string ExternalId, string Name)
{
    /// <summary>A few words: "British author and illustrator".</summary>
    public string? Description { get; init; }
    public int? Born { get; init; }
    public int? Died { get; init; }
    /// <summary>Address of a small picture, shown in the list only.</summary>
    public string? Portrait { get; init; }
    public string? Url { get; init; }
    /// <summary>How many books it has of them, and one they are known for.</summary>
    public int? Books { get; init; }
    public string? KnownFor { get; init; }
    public IReadOnlyDictionary<string, string> OtherIds { get; init; } = new Dictionary<string, string>();
}

/// <summary>Optional: a source in which people can be searched for by name (server 2.3).</summary>
public interface IPersonSearch
{
    Task<IReadOnlyList<PersonCandidate>> SearchPeopleAsync(string name, CancellationToken ct);
}

/// <summary>May a business use what the source gives? Ask: only with an agreement of the source. Unknown: it says nothing.</summary>
public enum BusinessUse { Unknown, Yes, Ask, No }

/// <summary>Under what conditions a source gives its data (server 2.2). Shown in the administration, and to everybody on the "Sources" page.</summary>
public record SourceTerms
{
    /// <summary>Licence of the facts and texts: "CC0", "CC BY-SA 4.0".</summary>
    public string? Data { get; init; }
    /// <summary>What it says about pictures.</summary>
    public string? Pictures { get; init; }
    /// <summary>The words the source asks to be credited with.</summary>
    public string? Credit { get; init; }
    /// <summary>Page of those conditions.</summary>
    public string? Url { get; init; }
    public string? Site { get; init; }
    public BusinessUse Business { get; init; }
    /// <summary>One line for the administrator.</summary>
    public string? Note { get; init; }
    /// <summary>Its pictures are free (public domain, CC0, CC BY, CC BY-SA), each with its own licence or all under one.</summary>
    public bool FreePictures { get; init; }
}

/// <summary>Optional: the conditions of a source (server 2.2).</summary>
public interface IMetadataProviderTerms
{
    SourceTerms Terms { get; }
}

/// <summary>Whether a provider needs an account or API key.</summary>
public enum KeyNeed { None, Optional, Required }

/// <summary>
/// Result of a provider check. <see cref="Code"/>: "ok", "missing" (no key saved), "rejected" (key refused),
/// "limited" (reachable but rate limited), "http" (other status), "unreachable", "empty" (answered, no data).
/// </summary>
public record ProviderCheck(bool Ok, string Code, int? Status = null, long? Ms = null, string? Detail = null);

/// <summary>
/// Optional: what the admin "Sources" page shows for a provider (what it covers, where to get a key,
/// which settings are its own) and a real request to check those settings.
/// </summary>
public interface IMetadataProviderSetup
{
    /// <summary>One line: what the source covers.</summary>
    string Description { get; }
    /// <summary>Page where an account or API key is created.</summary>
    string? SignupUrl => null;
    KeyNeed KeyNeed => KeyNeed.None;
    /// <summary>Plugin whose settings hold this provider's keys.</summary>
    Guid SettingsPluginId { get; }
    /// <summary>Keys of those settings shown on the provider's card (API key, secret, region).</summary>
    IReadOnlyList<string> SettingKeys => [];
    /// <summary>Sends one real request with the saved settings.</summary>
    Task<ProviderCheck> CheckAsync(CancellationToken ct);
}

/// <summary>A library, for plugins that work with the collection.</summary>
public record HostLibrary(int Id, string Name, MediaKind Kind, IReadOnlyList<string> Folders, bool Adult, DateTime? LastScanAt);

/// <summary>A book, volume, audiobook or episode of a library.</summary>
public record HostBook(int Id, int SeriesId, int LibraryId, MediaKind Kind, string Title, string SeriesName, double? Number, string? Authors,
    string? Narrators, string? Publisher, string? Language, string? Isbn, string? Asin, int? Year, string? Summary, string Path)
{
    /// <summary>18+ content (server 1.6.2). Do not show it to an account without checking its rights.</summary>
    public bool Adult { get; init; }
    /// <summary>Who drew it, and the guests of a podcast episode (server 2.3).</summary>
    public string? Artists { get; init; }
    public string? Guests { get; init; }
}

public record HostBookPage(IReadOnlyList<HostBook> Books, int Total);

/// <summary>Everything the server knows of one book (server 2.1).</summary>
public record HostBookDetails(HostBook Book)
{
    public IReadOnlyList<string> Genres { get; init; } = [];
    public string? AgeRating { get; init; }
    public double? Rating { get; init; }
    /// <summary>"Vol. 3", "1.5": the number as it is written on the book.</summary>
    public string? NumberLabel { get; init; }
    public int Pages { get; init; }
    /// <summary>Seconds, for audio.</summary>
    public double Duration { get; init; }
    public int BooksInSeries { get; init; }
    public DateTime? PublishedAt { get; init; }
    /// <summary>Ids at the metadata sources ("isbn", "audible", "anilist"...): of this book, then of its series.</summary>
    public IReadOnlyDictionary<string, string> Ids { get; init; } = new Dictionary<string, string>();
    public IReadOnlyDictionary<string, string> SeriesIds { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// The collection, given by the server (1.6 and later). Results are not filtered by account unless a user id is
/// asked for: a plugin that shows something to a user checks <see cref="AllowedLibraries"/>.
/// </summary>
public interface ILibraryHost
{
    IReadOnlyList<HostLibrary> Libraries();
    /// <summary>Libraries this account may open.</summary>
    IReadOnlySet<int> AllowedLibraries(int userId);
    /// <summary>Queues a quick scan (new and changed files only).</summary>
    void Scan(int libraryId);
    /// <summary>True while a scan of this library waits or runs.</summary>
    bool IsScanning(int libraryId);
    Task<HostBookPage> BooksAsync(int libraryId, int skip, int take, CancellationToken ct);
    /// <summary>
    /// The book with this title, or null. The author must agree when both sides have one. <paramref name="kind"/> null = any library;
    /// Comic also looks in manga libraries. With a user id, only in the libraries that account may open.
    /// </summary>
    Task<HostBook?> FindBookAsync(string title, string? author, MediaKind? kind, int? userId, CancellationToken ct);
    /// <summary>One book, or null. With a user id, only if that account may open it (server 2.1).</summary>
    Task<HostBookDetails?> BookAsync(int itemId, int? userId, CancellationToken ct) => Task.FromResult<HostBookDetails?>(null);
    /// <summary>The picture of its cover (WebP), at least this wide when the server has it so. Null: no cover (server 2.1).</summary>
    Task<byte[]?> CoverAsync(int itemId, int width, CancellationToken ct) => Task.FromResult<byte[]?>(null);
}

/// <summary>
/// Where a person is in a book, as it was just saved. <see cref="Source"/>: "web" (the interface and the apps), "koreader",
/// "mihon" (and the other apps that speak Komga). <see cref="Device"/>: the name that the device gives itself, if any.
/// </summary>
public record HostPlace(int UserId, int ItemId, double Percent, int Page, double Position, bool Finished, DateTime At, string Source, string? Device = null);

/// <summary>Books finished by a person: since the first of the month and of the year (UTC), and in all.</summary>
public record HostReadingStats(int FinishedThisMonth, int FinishedThisYear, int Finished);

/// <summary>What people read, as they read it (server 2.1). A plugin that shows it to others asks the person first.</summary>
public interface IReadingHost
{
    /// <summary>After each save. Do the work elsewhere: the reader waits for this to return.</summary>
    event Action<HostPlace>? PlaceSaved;
    Task<HostPlace?> PlaceAsync(int userId, int itemId, CancellationToken ct);
    Task<HostReadingStats> StatsAsync(int userId, CancellationToken ct);
}
