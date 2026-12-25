using Athenaeum.Plugins;

namespace AthenaeumServer.Metadata;

/// <summary>
/// The providers shipped with the server, packaged as a plugin so they show up in the admin
/// "Plugins" page with their own settings (API keys, language, region), exactly like an external one.
/// </summary>
public class BuiltInMetadataPlugin : IPlugin
{
    public static readonly Guid PluginId = Guid.Parse("4f8f6a52-7c1d-4a49-9a0e-5b8f2c6e1a01");

    public Guid Id => PluginId;
    public string Name => "Métadonnées intégrées";
    public string Description => "46 sources de résumés, genres, auteurs, couvertures et bannières, pour les livres, BD, mangas, livres audio et podcasts.";
    public Version Version => new(1, 5, 0);

    public IReadOnlyList<PluginSetting> Settings =>
    [
        new("language", "Langue préférée des descriptions", SettingType.Select, "fr", "Utilisée quand la source propose plusieurs langues (MangaDex, Google Books).", ["fr", "en", "es", "it", "pt", "de", "ru", "ja", "ar"]),
        new("anilist.title", "Titre AniList", SettingType.Select, "english", "Titre affiché quand AniList en fournit plusieurs.", ["english", "romaji", "native"]),
        new("comicvine.apiKey", "Clé API ComicVine", SettingType.Password, null, "Obligatoire pour ComicVine. Gratuite sur comicvine.gamespot.com/api (200 requêtes/heure)."),
        new("googlebooks.apiKey", "Clé API Google Books", SettingType.Password, null, "Nécessaire : Google ne répond plus sans clé. Gratuite sur console.cloud.google.com (Books API)."),
        new("podcastindex.apiKey", "Podcast Index : clé API", SettingType.Password, null, "Gratuite sur api.podcastindex.org (clé + secret)."),
        new("podcastindex.apiSecret", "Podcast Index : secret API", SettingType.Password, null),
        new("audible.region", "Région Audible", SettingType.Select, "ca", "Catalogue Audible interrogé.", ["ca", "com", "co.uk", "com.au", "fr", "de", "it", "es", "in", "co.jp"]),
        new("mal.clientId", "MyAnimeList : Client ID", SettingType.Password, null, "Facultatif. Sans Client ID, l'API non officielle Jikan est utilisée."),
        new("bangumi.token", "Bangumi : jeton d'accès", SettingType.Password, null, "Facultatif ; nécessaire pour le contenu adulte."),
        new("metron.username", "Metron : nom d'utilisateur", SettingType.Text, null),
        new("metron.password", "Metron : mot de passe", SettingType.Password, null),
        new("hardcover.token", "Hardcover : jeton API", SettingType.Password, null, "Réglages du compte Hardcover › API ; avec ou sans « Bearer »."),
        new("isbndb.apiKey", "ISBNdb : clé API", SettingType.Password, null),
        new("taddy.userId", "Taddy : User ID", SettingType.Text, null),
        new("taddy.apiKey", "Taddy : clé API", SettingType.Password, null),
        new("listennotes.apiKey", "Listen Notes : clé API", SettingType.Password, null),
        new("podchaser.key", "Podchaser : clé API", SettingType.Password, null),
        new("podchaser.secret", "Podchaser : secret API", SettingType.Password, null),
        new("audiobookdb.apiKey", "AudiobookDB : clé API", SettingType.Password, null, "La vôtre, gratuite : compte AudiobookDB › réglages › API Key."),
        new("audiobookdb.pictures", "Prendre aussi ses couvertures et ses résumés", SettingType.Bool, "false", "La licence d'AudiobookDB ne les couvre pas : les droits restent aux éditeurs."),
        new("thebookdb.apiKey", "TheBookDB : clé API", SettingType.Password, null, "Gratuite avec un compte TheBookDB."),
        new("libex.url", "Libex : adresse du serveur", SettingType.Text, null, "Vide : libexdb.com, le serveur de ses auteurs."),
        new("gutendex.url", "Gutendex : adresse du serveur", SettingType.Text, null, "Vide : gutendex.com."),
        new("tmdb.apiKey", "TMDB : clé API", SettingType.Password, null, "Gratuite : compte TMDB › Paramètres › API. La clé courte ou le jeton long."),
        new("fanarttv.apiKey", "fanart.tv : clé API", SettingType.Password, null, "Gratuite, avec un compte fanart.tv."),
        new("youtube.apiKey", "YouTube : clé API", SettingType.Password, null, "Facultative et gratuite : Google Cloud › YouTube Data API v3. Avec elle, toute la chaîne d'un podcast est connue ; sans elle, les quinze dernières vidéos."),
        new("openverse.clientId", "Openverse : identifiant", SettingType.Text, null, "Facultatif : pour faire plus de recherches par jour."),
        new("openverse.clientSecret", "Openverse : secret", SettingType.Password, null),
    ];

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IMetadataProvider, AniListProvider>();
        services.AddSingleton<IMetadataProvider, MangaDexProvider>();
        services.AddSingleton<IMetadataProvider, ComicVineProvider>();
        services.AddSingleton<IMetadataProvider, GoogleBooksProvider>();
        services.AddSingleton<IMetadataProvider, OpenLibraryProvider>();
        services.AddSingleton<IMetadataProvider, AudibleProvider>();
        services.AddSingleton<IMetadataProvider, ITunesProvider>();
        services.AddSingleton<IMetadataProvider, JikanProvider>();
        services.AddSingleton<IMetadataProvider, MangaUpdatesProvider>();
        services.AddSingleton<IMetadataProvider, AudnexusProvider>();
        services.AddSingleton<IMetadataProvider, PodcastIndexProvider>();
        services.AddSingleton<IMetadataProvider, KitsuProvider>();
        services.AddSingleton<IMetadataProvider, MangaBakaProvider>();
        services.AddSingleton<IMetadataProvider, BangumiProvider>();
        services.AddSingleton<IMetadataProvider, MetronProvider>();
        services.AddSingleton<IMetadataProvider, GcdProvider>();
        services.AddSingleton<IMetadataProvider, HardcoverProvider>();
        services.AddSingleton<IMetadataProvider, IsbnDbProvider>();
        services.AddSingleton<IMetadataProvider, FantLabProvider>();
        services.AddSingleton<IMetadataProvider, TaddyProvider>();
        services.AddSingleton<IMetadataProvider, ListenNotesProvider>();
        services.AddSingleton<IMetadataProvider, FyydProvider>();
        services.AddSingleton<IMetadataProvider, InventaireProvider>();
        services.AddSingleton<IMetadataProvider, AudioSiloProvider>();
        services.AddSingleton<IMetadataProvider, MusicBrainzProvider>();
        services.AddSingleton<IMetadataProvider, LibriVoxProvider>();
        services.AddSingleton<IMetadataProvider, PodchaserProvider>();
        services.AddSingleton<IMetadataProvider, BookBrainzProvider>();
        services.AddSingleton<IMetadataProvider, AudiobookDbProvider>();
        services.AddSingleton<IMetadataProvider, TheBookDbProvider>();
        services.AddSingleton<IMetadataProvider, LibexProvider>();
        services.AddSingleton<IMetadataProvider, GutenbergProvider>();
        services.AddSingleton<IMetadataProvider, InternetArchiveProvider>();
        services.AddSingleton<CommonsProvider>();
        services.AddSingleton<IMetadataProvider>(sp => sp.GetRequiredService<CommonsProvider>());
        services.AddSingleton<CommunityArtProvider>();
        services.AddSingleton<IMetadataProvider>(sp => sp.GetRequiredService<CommunityArtProvider>());
        services.AddSingleton<WikidataProvider>();
        services.AddSingleton<IMetadataProvider>(sp => sp.GetRequiredService<WikidataProvider>());
        services.AddSingleton<TmdbProvider>();
        services.AddSingleton<IMetadataProvider>(sp => sp.GetRequiredService<TmdbProvider>());
        services.AddSingleton<TvMazeProvider>();
        services.AddSingleton<IMetadataProvider>(sp => sp.GetRequiredService<TvMazeProvider>());
        services.AddSingleton<FanartTvProvider>();
        services.AddSingleton<IMetadataProvider>(sp => sp.GetRequiredService<FanartTvProvider>());
        services.AddSingleton<IMetadataProvider, OpenverseProvider>();
        services.AddSingleton<IMetadataProvider, PenguinProvider>();
        services.AddSingleton<IMetadataProvider, RanobeDbProvider>();
        services.AddSingleton<IMetadataProvider, DeezerProvider>();
        services.AddSingleton<RssPodcastProvider>();
        services.AddSingleton<ShowSiteProvider>();
        services.AddSingleton<IMetadataProvider>(sp => sp.GetRequiredService<ShowSiteProvider>());
        services.AddSingleton<IMetadataProvider, YouTubeProvider>();
        services.AddSingleton<IMetadataProvider>(sp => sp.GetRequiredService<RssPodcastProvider>());
    }
}
