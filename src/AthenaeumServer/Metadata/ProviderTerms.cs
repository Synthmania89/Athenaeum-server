using Athenaeum.Plugins;

namespace AthenaeumServer.Metadata;

/// <summary>
/// Under what conditions the built-in sources give their data, as their own pages said in December 2026. Only the ones that were read are
/// here: the others are shown as "not checked", and a server used by a business leaves them alone.
/// </summary>
public static class ProviderTerms
{
    // Short sentences that come back; the interface translates them.
    private const string None = "Aucune image", Publishers = "Les droits restent aux éditeurs", Each = "Chaque image a sa propre licence", Studios = "Les droits restent aux studios", Free = "Domaine public";
    private const string Silent = "Non précisée";

    private static readonly Dictionary<string, SourceTerms> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["audiosilo"] = new()
        {
            Data = "CC0 (CC BY-SA 4.0)", Pictures = Publishers, Business = BusinessUse.Yes, Site = "https://meta.audiosilo.app", Url = "https://github.com/KodeStar/audiosilo-meta/blob/main/LICENSING.md",
            Note = "Les faits sont en CC0 ; les textes de la communauté en CC BY-SA 4.0. Les couvertures sont des liens vers d'autres sites.",
        },
        ["bookbrainz"] = new()
        {
            Data = "CC0 (CC BY-SA 4.0)", Pictures = None, Business = BusinessUse.Yes, Site = "https://bookbrainz.org", Url = "https://bookbrainz.org/licensing",
            Note = "Base ouverte du projet MetaBrainz. Le catalogue est encore petit.",
        },
        ["openlibrary"] = new()
        {
            Data = Free, Pictures = Publishers, Business = BusinessUse.Yes, Site = "https://openlibrary.org", Url = "https://openlibrary.org/developers/licensing",
            Note = "Internet Archive ne réclame aucun droit sur la base. À ne pas utiliser comme moteur d'un site à fort trafic.",
        },
        ["wikidata"] = new()
        {
            Data = "CC0 (CC BY-SA 4.0)", Pictures = Each, FreePictures = true, Business = BusinessUse.Yes, Site = "https://www.wikidata.org", Url = "https://www.wikidata.org/wiki/Wikidata:Licensing",
            Note = "Wikidata est en CC0, les textes de Wikipédia en CC BY-SA 4.0, avec leur origine.",
        },
        ["commons"] = new()
        {
            Data = "CC0", Pictures = Each, FreePictures = true, Business = BusinessUse.Yes, Site = "https://commons.wikimedia.org", Url = "https://commons.wikimedia.org/wiki/Commons:Reusing_content_outside_Wikimedia",
            Note = "Portraits et illustrations. L'auteur et la licence de chaque image sont gardés et affichés ; sans licence écrite, elle n'est pas prise.",
        },
        ["inventaire"] = new() { Data = "CC0", Pictures = Each, Business = BusinessUse.Yes, Site = "https://inventaire.io", Url = "https://wiki.inventaire.io/wiki/Entities_data" },
        ["librivox"] = new()
        {
            Data = Free, Pictures = Free, FreePictures = true, Business = BusinessUse.Yes, Site = "https://librivox.org", Url = "https://wiki.librivox.org/index.php/Copyright_and_Public_Domain",
            Note = "Enregistrements, textes et pochettes sont dans le domaine public aux États-Unis.",
        },
        ["gutenberg"] = new()
        {
            Data = Free, Pictures = Silent, Business = BusinessUse.Unknown, Site = "https://www.gutenberg.org", Url = "https://github.com/garethbjohnson/gutendex",
            Note = "Passe par Gutendex, un service bénévole : son auteur conseille d'installer le vôtre. Son adresse se change ici.",
        },
        ["archive"] = new()
        {
            Data = Silent, Pictures = Each, Business = BusinessUse.Unknown, Site = "https://archive.org", Url = "https://archive.org/about/terms",
            Note = "Chaque document a ses propres droits, souvent écrits dans sa fiche.",
        },
        ["musicbrainz"] = new()
        {
            Data = "CC0 (CC BY-NC-SA 3.0)", Pictures = Publishers, Business = BusinessUse.Ask, Site = "https://musicbrainz.org", Url = "https://musicbrainz.org/doc/About/Data_License",
            Note = "Les données principales sont en CC0. MetaBrainz demande aux entreprises de soutenir le projet.",
        },
        ["audiobookdb"] = new()
        {
            Data = "Usage personnel", Pictures = Publishers, Credit = "Metadata from AudiobookDB", Business = BusinessUse.Ask, Site = "https://audiobookdb.org", Url = "https://audiobookdb.org/docs",
            Note = "Chaque personne met sa propre clé gratuite. La licence ne couvre ni les couvertures ni les résumés : ils ne sont pris que si vous le demandez.",
        },
        ["thebookdb"] = new()
        {
            Data = Silent, Pictures = Silent, Business = BusinessUse.Unknown, Site = "https://www.thebookdb.net", Url = "https://www.thebookdb.net/api.php",
            Note = "Le site n'écrit ni licence, ni limite, ni droits sur ses images. Désactivée au départ : à vous de juger.",
        },
        ["googlebooks"] = new()
        {
            Data = "Conditions de Google", Pictures = Publishers, Business = BusinessUse.Ask, Site = "https://books.google.com", Url = "https://developers.google.com/books/terms",
            Note = "Interdit de faire payer les utilisateurs sans l'accord écrit de Google.",
        },
        ["hardcover"] = new()
        {
            Data = "Comme Open Library", Pictures = Publishers, Business = BusinessUse.Ask, Site = "https://hardcover.app", Url = "https://hardcover.app/pages/policies",
            Note = "Une entreprise peut prendre les faits, mais ni les notes ni les avis des lecteurs.",
        },
        ["audible"] = new()
        {
            Data = Silent, Pictures = Publishers, Business = BusinessUse.No, Site = "https://www.audible.com", Url = "https://www.amazon.com/gp/help/customer/display.html?nodeId=GLSBYFE9MGKKQXXM",
            Note = "Adresse non documentée d'Amazon, dont les conditions interdisent l'accès automatique sans accord. Pour votre collection, à vos risques.",
        },
        ["audnexus"] = new()
        {
            Data = Silent, Pictures = Publishers, Business = BusinessUse.No, Site = "https://audnex.us", Url = "https://github.com/laxamentumtech/audnexus",
            Note = "Relais bénévole des données d'Audible : mêmes réserves. Ses auteurs renvoient maintenant vers AudiobookDB.",
        },
        ["libex"] = new()
        {
            Data = Silent, Pictures = Publishers, Business = BusinessUse.No, Site = "https://libexdb.com", Url = "https://github.com/LibexHQ/Libex",
            Note = "Le programme est libre (MIT), pas les données : elles viennent d'Audible. Désactivée au départ. Vous pouvez héberger le vôtre.",
        },
        ["itunes"] = new()
        {
            Data = "Conditions d'Apple", Pictures = "Pour promouvoir la boutique d'Apple", Business = BusinessUse.No, Site = "https://books.apple.com", Url = "https://performance-partners.apple.com/search-api",
            Note = "Apple donne ses images pour renvoyer vers sa boutique : le lien vers la fiche est gardé.",
        },
        ["isbndb"] = new() { Data = "Abonnement", Pictures = Publishers, Business = BusinessUse.Ask, Site = "https://isbndb.com", Url = "https://isbndb.com/isbn-database", Note = "La seule source payante. Elle n'est jamais nécessaire." },
        ["tmdb"] = new()
        {
            Data = "Usage non commercial", Pictures = Studios, Credit = "This product uses the TMDB API but is not endorsed or certified by TMDB.", Business = BusinessUse.Ask, Site = "https://www.themoviedb.org", Url = "https://www.themoviedb.org/api-terms-of-use",
        },
        ["tvmaze"] = new() { Data = "CC BY-SA", Pictures = Studios, Credit = "TVmaze", Business = BusinessUse.Yes, Site = "https://www.tvmaze.com", Url = "https://www.tvmaze.com/api" },
        ["fanarttv"] = new() { Data = "Usage non commercial", Pictures = Studios, Credit = "fanart.tv", Business = BusinessUse.Ask, Site = "https://fanart.tv", Url = "https://fanart.tv/terms-and-conditions/", Note = "Images faites par ses membres pour des films et des séries." },
        ["openverse"] = new()
        {
            Data = "CC0", Pictures = Each, FreePictures = true, Business = BusinessUse.Yes, Site = "https://openverse.org", Url = "https://docs.openverse.org/terms_of_service.html",
            Note = "L'auteur et la licence de chaque image sont gardés et affichés. Seules celles que l'on peut modifier et montrer partout sont proposées.",
        },
        ["penguin"] = new() { Data = Silent, Pictures = Publishers, Business = BusinessUse.Unknown, Site = "https://www.penguinrandomhouse.com", Url = "https://developer.penguinrandomhouse.com/docs/read/enhanced_prh_api/concepts/Images", Note = "Les couvertures de l'éditeur, à l'adresse qu'il documente." },
        ["ranobedb"] = new() { Data = "ODbL 1.0", Pictures = Publishers, Business = BusinessUse.No, Site = "https://ranobedb.org", Url = "https://ranobedb.org/api/docs/v0", Note = "Base ouverte des light novels, pour un usage non commercial." },
        ["deezer"] = new() { Data = "Conditions de Deezer", Pictures = Publishers, Business = BusinessUse.No, Site = "https://www.deezer.com", Url = "https://developers.deezer.com/termsofuse", Note = "Pour un usage personnel. Aucun son n'est pris, seulement la pochette." },
        ["showsite"] = new() { Data = Silent, Pictures = "Les droits restent à l'émission", Business = BusinessUse.Unknown, Note = "Lu comme le font les moteurs de recherche : la liste des pages et l'image de chacune, dans les limites de robots.txt." },
        ["youtube"] = new() { Data = "Conditions de YouTube", Pictures = "Les droits restent à l'émission", Credit = "YouTube", Business = BusinessUse.Ask, Site = "https://www.youtube.com", Url = "https://developers.google.com/youtube/terms/api-services-terms-of-service", Note = "Les images des vidéos de l'émission. Le lien vers la vidéo est gardé." },
        ["community"] = new()
        {
            Data = "CC0", Pictures = Each, FreePictures = true, Business = BusinessUse.Yes, Site = "https://github.com/Synthmania89/athenaeum-server/tree/main/artwork", Url = "https://github.com/Synthmania89/athenaeum-server/blob/main/artwork/README.md",
            Note = "Bannières, fonds et affiches faits par les utilisateurs d'Athenaeum, avec leur auteur et leur licence.",
        },
    };

    public static SourceTerms? Of(IMetadataProvider p) => p is IMetadataProviderTerms t ? t.Terms : Known.GetValueOrDefault(p.Key);
    public static SourceTerms? Of(string key) => Known.GetValueOrDefault(key);

    /// <summary>A licence that lets anybody show the picture, as long as the author is named: public domain, CC0, CC BY, CC BY-SA. Not "NC" or "ND".</summary>
    public static bool IsFree(string? license)
    {
        if (string.IsNullOrWhiteSpace(license)) return false;
        var l = license.Trim().ToLowerInvariant().Replace('-', ' ').Replace('_', ' ');
        if (l.Contains(" nc") || l.Contains(" nd") || l.Contains("noncommercial") || l.Contains("non commercial") || l.Contains("no deriv") || l.Contains("fair use")) return false;
        return l.StartsWith("cc0") || l.StartsWith("cc by") || l.StartsWith("cc zero") || l.Contains("public domain") || l.StartsWith("pd") || l is "publicdomain" || l.StartsWith("domaine public")
            || l.StartsWith("creative commons attribution") || l.StartsWith("gfdl") || l.StartsWith("fal") || l.Contains("no restrictions") || l.StartsWith("licence ouverte") || l.StartsWith("ogl");
    }
}
