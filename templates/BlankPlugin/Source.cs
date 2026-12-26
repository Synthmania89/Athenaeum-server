using Athenaeum.Plugins;

namespace BlankPlugin;

/// <summary>
/// A source of titles, texts, people and covers, in Administration › Metadata. Turned off until you take away the // in front of it in
/// Plugin.cs, in ConfigureServices. Only IMetadataProvider is needed: delete the others from the line below, with their functions, when your
/// source has nothing for them.
/// </summary>
public class Source(IHttpClientFactory http, IPluginSettings settings) : IMetadataProvider, IMetadataProviderTerms, IMetadataProviderSetup,
    IMetadataImageProvider, IEditionProvider, IBookSeriesProvider, IPersonProvider, IPersonSearch, IEpisodeProvider
{
    // ---------------------------------------------------------------- IMetadataProvider: a book, a comic, a podcast

    /// <summary>Small letters. It is kept with the books, so do not change it later.</summary>
    public string Key => "blank-plugin";
    public string Name => "Blank Plugin";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book };   // Comic, Manga, Book, Audiobook, Podcast

    /// <summary>False when something is missing, such as a key: the source is then left aside. For example: settings.Get(Plugin.PluginId, "key") != null</summary>
    public bool IsConfigured => true;

    /// <summary>What your source has under query.Title, query.Author, query.Isbn: the best first.</summary>
    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct)
    {
        // using var client = http.CreateClient();
        // var text = await client.GetStringAsync($"https://example.com/search?q={Uri.EscapeDataString(query.Title)}", ct);
        // return [new MetadataCandidate(Key, "42", "The Time Machine", 1895, "H. G. Wells")];
        return [];
    }

    /// <summary>Everything about one of them. <paramref name="externalId"/> is the "42" of the line above.</summary>
    public async Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct)
    {
        // return new() { Provider = Key, ExternalId = externalId, Title = "The Time Machine", Authors = ["H. G. Wells"], Summary = "...", Images = [new RemoteImage("https://example.com/42.jpg")] };
        return null;
    }

    /// <summary>Its page, for people to open.</summary>
    public string? UrlFor(string externalId) => null;

    // ---------------------------------------------------------------- IMetadataProviderTerms: what your source allows

    /// <summary>Its licence and the credit it wants. Read its conditions first.</summary>
    public SourceTerms Terms => new();

    // ---------------------------------------------------------------- IMetadataProviderSetup: its card in the administration

    public string Description => "";
    public string? SignupUrl => null;
    public KeyNeed KeyNeed => KeyNeed.None;
    public Guid SettingsPluginId => Plugin.PluginId;
    /// <summary>The keys of your settings to show on the card, for example ["key"].</summary>
    public IReadOnlyList<string> SettingKeys => [];
    /// <summary>The "Test" button: ask your source for something small, and say how it went.</summary>
    public async Task<ProviderCheck> CheckAsync(CancellationToken ct) => new(true, "ok");

    // ---------------------------------------------------------------- the rest, if your source has it

    /// <summary>IMetadataImageProvider: all its pictures of a work, to choose from.</summary>
    public async Task<IReadOnlyList<RemoteImage>> GetImagesAsync(string externalId, CancellationToken ct) => [];

    /// <summary>IEditionProvider: the other editions and recordings of a work.</summary>
    public async Task<IReadOnlyList<EditionInfo>> GetEditionsAsync(string externalId, CancellationToken ct) => [];

    /// <summary>IBookSeriesProvider: a series of books as a whole, and its volumes in order.</summary>
    public async Task<IReadOnlyList<MetadataCandidate>> SearchSeriesAsync(MetadataQuery query, CancellationToken ct) => [];
    public async Task<BookSeriesResult?> GetSeriesAsync(string externalId, CancellationToken ct) => null;

    /// <summary>IPersonProvider: an author, an artist or a narrator. Null when you are not sure: no portrait is better than the wrong one.</summary>
    public async Task<PersonInfo?> FindPersonAsync(PersonQuery query, CancellationToken ct) => null;

    /// <summary>IPersonSearch: everybody it has under a name, for an administrator to choose from.</summary>
    public async Task<IReadOnlyList<PersonCandidate>> SearchPeopleAsync(string name, CancellationToken ct) => [];

    /// <summary>IEpisodeProvider: single episodes of podcasts.</summary>
    public async Task<IReadOnlyList<EpisodeResult>> FindEpisodesAsync(EpisodeQuery query, CancellationToken ct) => [];
}
