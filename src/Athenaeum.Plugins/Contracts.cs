using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Plugins;

/// <summary>Kinds of library a provider can serve.</summary>
public enum MediaKind { Comic = 0, Manga = 1, Book = 2, Audiobook = 3, Podcast = 4 }

public enum SettingType { Text, Password, Number, Bool, Select, TextArea }

/// <summary>One field of a plugin's settings form. The admin page renders these natively, no HTML page needed.</summary>
public record PluginSetting(string Key, string Label, SettingType Type = SettingType.Text, string? Default = null,
    string? Help = null, IReadOnlyList<string>? Options = null);

/// <summary>
/// JS or CSS file the frontend loads on every page (themes, UI tweaks): <c>"js"</c> or <c>"css"</c>. The texts of a script in other languages
/// (server 4.1) are embedded as <c>words.ru.json</c>, one file for each language; the script reads them with <c>A.words("My.Plugin")</c>, and
/// each browser receives its own language only.
/// </summary>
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
    /// <summary>Of a recording: where its chapters begin and end, in seconds (server 4.2).</summary>
    public IReadOnlyList<HostChapter> Chapters { get; init; } = [];
}
public record HostChapter(string Title, double Start, double End);

/// <summary>An account, for a list of names (server 4.1).</summary>
public record HostPerson(int Id, string Name, bool Admin = false);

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
    /// <summary>May this account "download", "ask" for a book, "add", "shelve", "edit" or "delete"? Administrators may do everything. Since 4.1.</summary>
    bool May(int userId, string right) => true;
    /// <summary>The accounts that may sign in, by name: to share something with one of them. Since 4.1.</summary>
    Task<IReadOnlyList<HostPerson>> PeopleAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<HostPerson>>([]);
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

/// <summary>
/// A theme of the interface, next to those of the server (server 2.8). A page colour, a text colour and an accent are enough: panels, lines, grey
/// texts, buttons and the shades that keep it all readable are worked out from them. Colours are written "#rrggbb". A theme whose text is darker
/// than its page is a light one.
/// </summary>
/// <param name="Id">Small letters, digits and dashes. Kept with the account of those who choose it, so do not change it later.</param>
/// <param name="Name">What it is called where <see cref="Names"/> has nothing for the language in use.</param>
public record InterfaceTheme(string Id, string Name, string Background, string Text, string Accent)
{
    /// <summary>Its name by language: "en", "fr", "es", "it", "pt", "de", "ru", "ja", "ar".</summary>
    public IReadOnlyDictionary<string, string>? Names { get; init; }
    /// <summary>The shelf of the picker it stands on: "pastel", "light", "dark", "vivid", "mixed", or a name of your own.</summary>
    public string? Group { get; init; }
    /// <summary>The same word on a light theme and on a dark one: they share a card, with a sun and a moon to go from one to the other.</summary>
    public string? Family { get; init; }
    /// <summary>The bar, the menus and the panels.</summary>
    public string? Surface { get; init; }
    public string? Dim { get; init; }
    public string? AccentLight { get; init; }
    public string? AccentDark { get; init; }
    /// <summary>With a second colour, and a third, the buttons, the progress bars and the marks go from one to the next.</summary>
    public string? Accent2 { get; init; }
    public string? Accent3 { get; init; }
    /// <summary>The background of the page as CSS gradients, the first on top. Without: from <c>Background</c> to <c>Surface</c>.</summary>
    public string? Gradient { get; init; }
    /// <summary>The theme of the server whose logo suits it ("ocean", "crimson"). Without: the nearest in colour.</summary>
    public string? Logo { get; init; }
}

/// <summary>Optional: a plugin that brings themes. Register it with <c>services.AddSingleton&lt;IThemeSource, MyThemes&gt;()</c> (server 2.8).</summary>
public interface IThemeSource
{
    /// <summary>Asked for at each visit, so that a setting can turn some of them on or off.</summary>
    IReadOnlyList<InterfaceTheme> Themes { get; }
}

/// <summary>
/// A drawing for the logo, and the name "Athenaeum" in letters that go with it (server 3.0.3).
/// <c>Mark</c> is what stands inside an SVG of 100 by 100, with <c>{1}</c> to <c>{5}</c> where a colour goes; or, since 3.0.4, the address of a square picture that the
/// plugin serves without an account (<c>api/plugins/my-plugin/logos/moon.webp</c>), which keeps its own colours. <c>Word</c> is one path, its line at 0 and its letters about
/// 70 high, and <c>WordWidth</c> its width: it goes through the five colours from left to right.
/// </summary>
public record LogoDrawing(string Id, string Name, string Mark, string Word, double WordWidth)
{
    /// <summary>The mix that suits it best, for the first time that somebody chooses it (server 3.0.4).</summary>
    public string? Mix { get; init; }
    /// <summary>The name in other languages: "fr", "en", "es"… Without: <c>Name</c>.</summary>
    public IReadOnlyDictionary<string, string>? Names { get; init; }
}

/// <summary>Five colours that go together, written "#rrggbb"; on a light theme they are drawn darker. None at all: those around the colour of the theme.</summary>
public record LogoMix(string Id, string Name, IReadOnlyList<string> Colours)
{
    public IReadOnlyDictionary<string, string>? Names { get; init; }
}

/// <summary>
/// Optional: a plugin that brings logos, next to those of the server (server 3.0.3). People choose a drawing and a mix, and the account keeps "drawing.mix":
/// do not change the ids. Register it with <c>services.AddSingleton&lt;ILogoSource, MyLogos&gt;()</c>.
/// </summary>
public interface ILogoSource
{
    /// <summary>What they are called together, above them in the profile.</summary>
    string Name { get; }
    IReadOnlyDictionary<string, string>? Names => null;
    IReadOnlyList<LogoDrawing> Drawings { get; }
    IReadOnlyList<LogoMix> Mixes { get; }
}

/// <summary>A book, a volume or an episode as a plugin puts it on a shelf of its own (server 2.8).</summary>
public record ShelfItem(int Id, int SeriesId, int LibraryId, MediaKind Kind, string SeriesName, string Title)
{
    public string? Authors { get; init; }
    public int? Year { get; init; }
    /// <summary>The series of books it belongs to and its place there, whatever its folder.</summary>
    public string? Saga { get; init; }
    public double? SagaNumber { get; init; }
    public string? Cover { get; init; }
    public string? SeriesCover { get; init; }
    public int Pages { get; init; }
    /// <summary>Seconds, for audio.</summary>
    public double Duration { get; init; }
    /// <summary>18+. The account it was asked for may see it.</summary>
    public bool Adult { get; init; }
    /// <summary>The only book of its series.</summary>
    public bool Alone { get; init; }
    /// <summary>Its number in its series, and whether it is a special beside the others (server 4.2).</summary>
    public double? Number { get; init; }
    public bool Special { get; init; }
    /// <summary>"fr", "en"… when it is known (server 4.2).</summary>
    public string? Language { get; init; }
    public DateTime? PublishedAt { get; init; }
    public DateTime AddedAt { get; init; }
    /// <summary>How far the person is in it, from 0 to 1, and when they last opened it.</summary>
    public double Percent { get; init; }
    public bool Finished { get; init; }
    public DateTime? OpenedAt { get; init; }
    /// <summary>Hand it over to the page as it is: <c>A.ui.row</c>, <c>A.ui.grid</c> and <c>A.ui.episodes</c> draw it.</summary>
    public required object Card { get; init; }
}

/// <summary>A series, a saga or a show, with the books in it (server 2.8).</summary>
public record ShelfSeries(int Id, int LibraryId, MediaKind Kind, string Name)
{
    public string? Authors { get; init; }
    public string? Summary { get; init; }
    public string? Genres { get; init; }
    public int? Year { get; init; }
    public double? Rating { get; init; }
    public bool Adult { get; init; }
    public string? Cover { get; init; }
    /// <summary>A wide picture found by a source or chosen by somebody, a strip, and a tall one. Not those that the server draws from the cover.</summary>
    public string? Backdrop { get; init; }
    public string? Banner { get; init; }
    public string? Poster { get; init; }
    /// <summary>The same series in its other languages, to read or to listen to, that this person may open: one page leads to all of them (server 4.2).</summary>
    public IReadOnlyList<int> Kin { get; init; } = [];
    public string? Language { get; init; }
    /// <summary>All its books or episodes; <see cref="Items"/> may have fewer.</summary>
    public int Count { get; init; }
    public DateTime AddedAt { get; init; }
    /// <summary>In their order; for a show, the newest episodes first.</summary>
    public IReadOnlyList<ShelfItem> Items { get; init; } = [];
    public required object Card { get; init; }
}

/// <summary>What to look for in the libraries: every field that is filled must agree, with one of its values (server 2.8).</summary>
public record ShelfQuery
{
    /// <summary>Words or phrases of the title, of the series or of the saga: "alien" finds "Aliens" too, accents do not count.</summary>
    public IReadOnlyList<string> Words { get; init; } = [];
    /// <summary>Authors, artists, narrators, hosts or guests.</summary>
    public IReadOnlyList<string> People { get; init; } = [];
    public IReadOnlyList<string> Genres { get; init; } = [];
    public IReadOnlyList<MediaKind> Kinds { get; init; } = [];
    public IReadOnlyList<int> Libraries { get; init; } = [];
    public int? From { get; init; }
    public int? To { get; init; }
    public bool Empty => Words.Count == 0 && People.Count == 0 && Genres.Count == 0 && From == null && To == null;
}
/// <summary>Whole series when all of their books agree, and otherwise the books that do.</summary>
public record ShelfMatches(IReadOnlyList<int> Series, IReadOnlyList<int> Items);

/// <summary>
/// The libraries as one person sees them, for a plugin that arranges books in its own way: what the account may not open, a library or 18+ content, is
/// simply not in the answers (server 2.8).
/// </summary>
public interface IShelfHost
{
    /// <summary>May this account see 18+ content?</summary>
    bool SeesAdult(int userId);
    /// <summary>Those of them that this account may open, in the order asked for. At most <paramref name="episodes"/> episodes of each show.</summary>
    Task<IReadOnlyList<ShelfSeries>> SeriesAsync(IReadOnlyCollection<int> ids, int userId, int episodes, CancellationToken ct);
    Task<IReadOnlyList<ShelfItem>> ItemsAsync(IReadOnlyCollection<int> ids, int userId, CancellationToken ct);
    Task<ShelfMatches> FindAsync(ShelfQuery query, int userId, CancellationToken ct);
    /// <summary>
    /// The series that answer to a filter of the pages, written as in their address ("genre=Fantasy|Horror&amp;state=unread&amp;minPages=300"), in the order of the
    /// addition. "state" is that of the person who looks. Since 4.1.
    /// </summary>
    Task<IReadOnlyList<int>> FilterAsync(string query, int userId, int most, CancellationToken ct) => Task.FromResult<IReadOnlyList<int>>([]);
    /// <summary>
    /// The series each of these books is in today, without those that are gone. Books move to the page of their saga and back, so a plugin that
    /// keeps the number of a series keeps some of its books too, and finds it again by them. Not about what somebody may see.
    /// </summary>
    Task<IReadOnlyDictionary<int, int>> PlacesAsync(IReadOnlyCollection<int> items, CancellationToken ct);
}

/// <summary>
/// A folder of a library that holds several series: a collection, or the folder of an author, an artist or a studio (server 3.0.1). <see cref="Id"/> stays the
/// same from one scan to the next, and when the folder is given another role or another name in Athenaeum.
/// </summary>
/// <param name="Role">"collection", "author", "artist" or "studio".</param>
public record HostGroup(int Id, int LibraryId, MediaKind Kind, string Role, string Name)
{
    /// <summary>The path of the folder inside its library, with "/". On the disk it is never renamed.</summary>
    public string Folder { get; init; } = "";
    /// <summary>The group it is in, if any.</summary>
    public int? ParentId { get; init; }
    public string? Summary { get; init; }
    /// <summary>Pictures that an administrator chose for it: names for <c>img/{key}/{width}</c>.</summary>
    public string? Cover { get; init; }
    public string? Backdrop { get; init; }
    /// <summary>18+: that of its library.</summary>
    public bool Adult { get; init; }
    /// <summary>All of the series in it, those of the groups inside it too. Not about what somebody may see.</summary>
    public IReadOnlyList<int> Series { get; init; } = [];
}

/// <summary>
/// The folders that hold series, for a plugin that shows them in its own way (server 3.0.1). The server has a page for each: without the plugin, nothing
/// of them is lost.
/// </summary>
public interface IGroupHost
{
    Task<IReadOnlyList<HostGroup>> GroupsAsync(CancellationToken ct);
    /// <summary>Another name or description, in Athenaeum only. Null: as it was. False: that group is gone.</summary>
    Task<bool> EditAsync(int id, string? name, string? summary, CancellationToken ct);
    /// <summary>After a scan, or when an administrator changed one. Do the work elsewhere: the server waits for this to return.</summary>
    event Action? Changed;
}

// ---------------------------------------------------------------- the journal (server 4.1)

/// <summary>One time that a person reads a book; the second time is another one. The title stays when the book has left the library.</summary>
/// <param name="State">"reading", "finished", "paused" or "dropped".</param>
public record HostReading(int Id, int ItemId, int SeriesId, int LibraryId, MediaKind Kind, string Title, string State)
{
    public string? Maker { get; init; }
    /// <summary>Null when nobody knows: read before the server kept count, or marked with a whole series.</summary>
    public DateTime? StartedAt { get; init; }
    public DateTime? EndedAt { get; init; }
    public double Percent { get; init; }
    public DateTime At { get; init; }
    /// <summary>Stars, 0.5 to 5.</summary>
    public double? Rating { get; init; }
    public bool ByHand { get; init; }
}

/// <summary>A moment spent in a book. <see cref="From"/> and <see cref="To"/>: where in it, from 0 to 1. <see cref="Seconds"/> is without the pauses.</summary>
public record HostSession(int Id, int ItemId, int ReadingId, DateTime StartedAt, DateTime EndedAt, int Seconds, double From, double To, int Pages, string Via);

/// <summary>A passage, a note or a bookmark of a person.</summary>
public record HostMark(int Id, int ItemId, string Book, DateTime At, double Percent)
{
    public string? Text { get; init; }
    public string? Note { get; init; }
    public string? Chapter { get; init; }
    public string Color { get; init; } = "yellow";
    public int? Page { get; init; }
    public double? Position { get; init; }
}

/// <summary>What the numbers are about: a book that is still in a library this person may open.</summary>
public record HostReadBook(int Id, int SeriesId, int LibraryId, MediaKind Kind, string Title, string SeriesName)
{
    public string? Authors { get; init; }
    public string? Narrators { get; init; }
    public string? Genres { get; init; }
    public string? Language { get; init; }
    public int? Year { get; init; }
    public int Pages { get; init; }
    /// <summary>Seconds, for audio.</summary>
    public double Duration { get; init; }
    public string? Cover { get; init; }
    public string? Blurhash { get; init; }
    /// <summary>How many books its series has here.</summary>
    public int InSeries { get; init; }
}

/// <summary>
/// The reading journal, for a plugin that tells people about their own reading (server 4.1). It belongs to each person alone: ask only for the account that
/// is signed in, and never show the answer to anybody else, administrators included. For who has stopped the journal, there is nothing new in it.
/// </summary>
public interface IJournalHost
{
    /// <summary>False: this person does not want what they read to be kept. A plugin keeps nothing either.</summary>
    Task<bool> OnAsync(int userId, CancellationToken ct);
    Task<IReadOnlyList<HostReading>> ReadingsAsync(int userId, CancellationToken ct);
    Task<IReadOnlyList<HostSession>> SessionsAsync(int userId, DateTime? since, CancellationToken ct);
    Task<IReadOnlyList<HostMark>> MarksAsync(int userId, DateTime? since, CancellationToken ct);
    Task<IReadOnlyList<HostReadBook>> BooksAsync(IReadOnlyCollection<int> ids, int userId, CancellationToken ct);
    /// <summary>The number of an account whose journal has just changed, was stopped or was erased. Do the work elsewhere: the reader waits for this to return.</summary>
    event Action<int>? Changed;
    /// <summary>The number of an account that erased its journal, or that is gone: a plugin erases what it kept about it.</summary>
    event Action<int>? Erased;
}

// ---------------------------------------------------------------- devices that read (server 4.1)

/// <summary>
/// A book as a device needs it. <see cref="File"/> is a path on the disk of the server, for this plugin alone: it is read, never written in, and never
/// told to anybody. For a Kindle book or a text it is the EPUB that was made from it.
/// </summary>
/// <param name="Format">"epub", "pdf", "archive" (comics) or "audio".</param>
/// <param name="Version">Changes with the file.</param>
public record DeviceBook(int Id, int SeriesId, int LibraryId, MediaKind Kind, string Title, string Format, string Version)
{
    public string File { get; init; } = "";
    public string FileName { get; init; } = "";
    public long Size { get; init; }
    public string? Authors { get; init; }
    public string? Publisher { get; init; }
    public string? Language { get; init; }
    public string? Isbn { get; init; }
    public string? Summary { get; init; }
    public string? Genres { get; init; }
    /// <summary>Its saga, or the series it is a volume of; null for a book alone.</summary>
    public string? Series { get; init; }
    public double? Number { get; init; }
    public int? Year { get; init; }
    public string? Cover { get; init; }
    public int Pages { get; init; }
    /// <summary>Seconds, for audio.</summary>
    public double Duration { get; init; }
    public DateTime AddedAt { get; init; }
    /// <summary>What sources call it: "hardcover" → "12345". For services that know books by their number.</summary>
    public IReadOnlyDictionary<string, string> Ids { get; init; } = new Dictionary<string, string>();
    /// <summary>What this person says of it, with its latest reading.</summary>
    public DevicePlace? Place { get; init; }
}

/// <summary>Where a person is in a book. <see cref="Pointer"/>: a place in an EPUB as KOReader writes it, "/body/DocFragment[4]/body/p[12]/text().0".</summary>
public record DevicePlace(double Percent, bool Finished, DateTime At)
{
    public string? Pointer { get; init; }
    public int Page { get; init; }
    public double Position { get; init; }
    /// <summary>"want", "reading", "paused", "dropped", "finished", or null: never opened. Only read.</summary>
    public string? State { get; init; }
    public double? Rating { get; init; }
    public DateTime? StartedAt { get; init; }
    public DateTime? FinishedAt { get; init; }
    /// <summary>Every time that it was finished, as the person's history has it. Only read.</summary>
    public IReadOnlyList<DateTime> Ends { get; init; } = [];
}

/// <summary>A passage, a note or a bookmark as a device keeps it. <see cref="Key"/>: its name there; the same one again changes it.</summary>
public record DeviceMark(string Key, double Percent, DateTime At)
{
    public string? Text { get; init; }
    public string? Note { get; init; }
    public string? Chapter { get; init; }
    /// <summary>"yellow", "green", "blue", "pink" or "violet".</summary>
    public string? Color { get; init; }
    /// <summary>"fill", "line", "strike" or "wave".</summary>
    public string? Style { get; init; }
    public string? Pointer { get; init; }
    public string? PointerEnd { get; init; }
    public int? Page { get; init; }
    public double? Position { get; init; }
    /// <summary>Where it was made: "web", "koreader", "kobo", "file".</summary>
    public string Via { get; init; } = "web";
    public bool Gone { get; init; }
}

/// <summary>A time that somebody read a book, from the history of another program.</summary>
/// <param name="State">"reading", "finished", "paused", "dropped" or "want".</param>
public record DeviceReading(string State)
{
    public DateTime? StartedAt { get; init; }
    public DateTime? EndedAt { get; init; }
    public double? Rating { get; init; }
    public string? Note { get; init; }
}
/// <summary>A moment spent in a book, counted by a device.</summary>
public record DeviceSession(DateTime StartedAt, int Seconds, double From, double To, int Pages);

/// <summary>
/// For plugins that bring books to a device, and bring back what was read there (server 4.1). Everything is about one account and within what it may open:
/// ask only for the person whose device it is.
/// </summary>
public interface IDeviceHost
{
    /// <summary>The books of a filter of the pages, written as in their address ("state=want", "genre=Fantasy&amp;format=epub"), the last ones that came first.</summary>
    Task<IReadOnlyList<int>> FindAsync(string query, int userId, int most, CancellationToken ct);
    Task<IReadOnlyList<DeviceBook>> BooksAsync(IReadOnlyCollection<int> ids, int userId, CancellationToken ct);
    /// <summary>The book of this file, by the name it has on the disk (and its size, when several have that name). Null: none, or not for this account.</summary>
    Task<int?> FileAsync(string fileName, long? size, int userId, CancellationToken ct);
    /// <summary>The book of this ISBN, for this account.</summary>
    Task<int?> IsbnAsync(string isbn, int userId, CancellationToken ct);
    /// <summary>The books that this account read further, finished or chose since then.</summary>
    Task<IReadOnlyList<int>> ChangedAsync(int userId, DateTime since, CancellationToken ct);
    /// <summary>The place wins when it is newer than the one that is kept. False: it is not, or there is no such book for this account.</summary>
    /// <param name="via">"kobo", "koreader", "file": it is told in the journal.</param>
    /// <param name="seconds">The time that was read since the last place, when the device knows it.</param>
    Task<bool> SavePlaceAsync(int userId, int itemId, DevicePlace place, string via, string? device, double? seconds, CancellationToken ct);
    /// <summary>Those of the person, wherever they were made; with <paramref name="gone"/> those they took away too.</summary>
    Task<IReadOnlyList<DeviceMark>> MarksAsync(int userId, int itemId, bool gone, CancellationToken ct);
    /// <summary>Those that come from a device. The text of one that is known is not written over by an empty one.</summary>
    Task<int> SaveMarksAsync(int userId, int itemId, IReadOnlyCollection<DeviceMark> marks, string via, CancellationToken ct);
    /// <summary>Past readings: one that is there already (same book, same day of the end) is not written twice.</summary>
    Task<int> SaveReadingsAsync(int userId, int itemId, IReadOnlyCollection<DeviceReading> readings, CancellationToken ct);
    Task<int> SaveSessionsAsync(int userId, int itemId, IReadOnlyCollection<DeviceSession> sessions, string via, CancellationToken ct);
    /// <summary>The cover as a JPEG that fits in this size: some devices read nothing else. Null: no cover, or not for this account.</summary>
    Task<byte[]?> CoverAsync(int itemId, int userId, int width, int height, bool grey, CancellationToken ct);
}

/// <summary>The mail of the server, for a plugin that sends something (server 4.1). The address of the server that sends it is set by the administrator.</summary>
public interface IMailHost
{
    bool Ready { get; }
    /// <summary>Null when it left; else what went wrong, in words for the person.</summary>
    Task<string?> SendAsync(string to, string subject, string text, IReadOnlyList<MailFile>? files, CancellationToken ct);
}
/// <param name="Name">As the person will see it.</param>
public record MailFile(string Name, string Mime, string Path);

// ---------------------------------------------------------------- news (server 4.1)

/// <summary>A stretch of a book as text: a chapter, or some pages. A line of <see cref="Text"/> is a paragraph.</summary>
/// <param name="From">Where it begins in the book, 0 to 1.</param>
public record HostTextPart(string? Title, string Text, double From);

/// <summary>The words of a book, and where one person is in them (server 4.1).</summary>
/// <param name="ItemId">The book that has the words: for an audiobook, the text that it is linked to.</param>
/// <param name="Version">Changes with the file.</param>
public record HostText(int ItemId, string Title, string? Authors, string? Language, string Version, IReadOnlyList<HostTextPart> Parts)
{
    /// <summary>The part that the person is in, and how many letters of it they have read. Nothing after that may be told to them.</summary>
    public int Part { get; init; }
    public int Letter { get; init; }
    public double Percent { get; init; }
    public bool Finished { get; init; }
}

/// <summary>The words of the books, for plugins that read them (server 4.1).</summary>
public interface ITextHost
{
    /// <summary>Null when this account may not open the book, or when it has no words: a comic, a scan, an audiobook that is linked to no text.</summary>
    Task<HostText?> TextAsync(int itemId, int userId, CancellationToken ct);
}

/// <summary>
/// Something that a person, or the administrators, may want to be told outside of Athenaeum too. It says what happened, not in which words: whoever sends it on
/// writes it in the language of the person.
/// </summary>
/// <param name="Kind">
/// "new" (volumes or episodes of what somebody follows: <c>Name</c> is the series, <c>Count</c> how many), "arrived" (a book that was asked for), and for
/// administrators "asked" (somebody asks for a book: <c>Detail</c> is their name), "scan" (files that could not be read), "security" (<c>Detail</c>: the account),
/// "quay" (files that wait for a place). A plugin may have kinds of its own.
/// </param>
public record HostNotice(string Kind, string Name)
{
    /// <summary>For whom; null: the administrators.</summary>
    public int? UserId { get; init; }
    public int Count { get; init; } = 1;
    public string? Detail { get; init; }
    /// <summary>A path of the site: "/series/12".</summary>
    public string? Path { get; init; }
    public string? Cover { get; init; }
}

public interface INoticeHost
{
    /// <summary>Tells whoever sends news on. It comes back at once.</summary>
    void Say(HostNotice notice);
    /// <summary>Where the site is on the internet, as an administrator wrote it ("https://books.example.com"); empty when nobody did.</summary>
    string Address { get; }
    /// <summary>Do the work elsewhere: the one who tells waits for this to return.</summary>
    event Action<HostNotice>? Said;
    /// <summary>The series that have something new after a scan. Not about what somebody may see: ask <see cref="IShelfHost"/> for each person.</summary>
    event Action<IReadOnlyList<int>>? Arrived;
}

/// <summary>For a plugin that calls an address that somebody typed (server 4.1).</summary>
public interface IOutsideHost
{
    /// <summary>Refuses the devices of the home network, wherever the name leads: for an address that any account may give.</summary>
    HttpClient Guarded { get; }
    /// <summary>Goes everywhere: for what an administrator typed.</summary>
    HttpClient Open { get; }
}

// ---------------------------------------------------------------- what stands beside the books (server 4.2)

/// <summary>
/// A folder that a plugin keeps something of its own in, beside the books: "Maps" in the folder of a series, of one of its books, of an author or of a collection.
/// <see cref="Series"/>: the numbers of all the series that are under the folder it stands in.
/// </summary>
/// <param name="Path">Where it is on the disk.</param>
/// <param name="Name">The name of the folder it stands in.</param>
public record HostFolder(string Path, int LibraryId, string Name, IReadOnlyList<int> Series)
{
    /// <summary>Of a collection or of an author, and not of one series.</summary>
    public bool Shared { get; init; }
    /// <summary>The books that are in the folder it stands in, when that is the own folder of one or some of them, inside that of the series. Else empty: it is about all of the series.</summary>
    public IReadOnlyList<int> Items { get; init; } = [];
}

/// <summary>
/// The folders beside the books, for a plugin that keeps files with them so that they travel with the library (server 4.2). A plugin only reads and writes in
/// folders that have its own name: the books, and what the server writes beside them, are not its business. Who may see what is in there is what
/// <see cref="IShelfHost"/> says of the series.
/// </summary>
public interface IFolderHost
{
    /// <summary>All the folders of that name, in the libraries that can be reached now.</summary>
    Task<IReadOnlyList<HostFolder>> FindAsync(string name, CancellationToken ct);
    /// <summary>
    /// Writes a file in that folder of a series, and makes the folder. Null: this series has no folder of its own, its disk is not there, or its library does
    /// not keep anything in its folders (an option that administrators turn on or off). A file that was there is replaced only once the new one is whole.
    /// </summary>
    /// <param name="folder">Its name, or that of one inside it: "Arts/Characters".</param>
    Task<string?> KeepAsync(int seriesId, string folder, string file, ReadOnlyMemory<byte> content, CancellationToken ct);
    /// <summary>The same for the own folder of one book, when it has one; else in that of its series.</summary>
    Task<string?> KeepForAsync(int itemId, string folder, string file, ReadOnlyMemory<byte> content, CancellationToken ct);
    /// <summary>A picture made this wide at most (JPEG or WebP), to be shown small: some are as heavy as a book. Null: it is not a picture, or it is too large to be opened.</summary>
    byte[]? Smaller(byte[] picture, int width);
    /// <summary>A scan has just ended: files may have come or gone.</summary>
    event Action? Changed;
}
