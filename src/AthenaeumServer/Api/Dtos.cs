using AthenaeumServer.Data;

namespace AthenaeumServer.Api;

public record LibraryDto(int Id, string Name, LibraryKind Kind, int SortOrder, bool Adult, string? Cover, string? Blurhash,
    int SeriesCount, int ItemCount, DateTime? LastScanAt)
{
    /// <summary>"manga", "manhwa" or "hentai", for a library of what is drawn there; else null.</summary>
    public string? Category { get; init; }
    /// <summary>The name of its own drawing in the menus (4.1).</summary>
    public string? Icon { get; init; }
}

public record ProgressDto(int Page, string? Locator, double Position, double Percent, bool Finished, DateTime UpdatedAt, string? Pointer = null);

/// <summary>
/// A poster. Carries what badges need (genres, language, status, rating, formats, progress) so plugins
/// such as Athenaeum Enhanced draw them without one request per card.
/// </summary>
public record SeriesCardDto(int Id, int LibraryId, string Name, string? Cover, string? Blurhash, float Aspect, int ItemCount,
    int? Year, string? Authors, DateTime AddedAt, DateTime UpdatedAt, double ReadPercent,
    LibraryKind? Kind = null, string? Genres = null, string? Language = null, string? Status = null, string? AgeRating = null,
    double? Rating = null, long TotalPages = 0, double TotalDuration = 0, int Finished = 0, List<string>? Formats = null)
{
    /// <summary>"manga", "manhwa" or "manhua", when it is known.</summary>
    public string? Origin { get; init; }
    /// <summary>The only book there is in it: the page calls it by its series of books, its volume and its title.</summary>
    public TitleDto? Only { get; init; }
    /// <summary>A book that belongs to no series: it has no page but that of the book, which is this one.</summary>
    public int? ItemId { get; init; }
    /// <summary>"series", "saga" or "trilogy". Null for a book alone.</summary>
    public string? Form { get; init; }
    /// <summary>When one card stands for a book in all its forms: which ones are here.</summary>
    public List<LibraryKind>? Also { get; init; }
    /// <summary>When it is here in several languages: which ones ("fr", "en"), that of this card first.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public List<string>? Tongues { get; init; }
}
/// <summary>
/// One way to have a series or a book: to read or to listen to, in one language. <see cref="Id"/> is that of the series, or of the book. A series that has its books
/// in two languages in one folder is there twice, with the same number.
/// </summary>
public record WayDto(int Id, int SeriesId, int LibraryId, LibraryKind Kind, string? Language, string Name, string? Cover, string? Blurhash, int Count, double Percent, bool Finished)
{
    public string? Narrators { get; init; }
    public DateTime? OpenedAt { get; init; }
}
/// <summary>All the ways there are to have it. "Family": the number to keep the choice of the person under, in their preferences ("tongue:12").</summary>
public record WaysDto(int? Family, List<WayDto> List);
public record TitleDto(string? Title, string FileName, double? Number, NumberKind NumberKind, string? NumberLabel, bool IsSpecial, string? Saga, double? SagaNumber);

public record ItemCardDto(int Id, int SeriesId, ItemFormat Format, double? Number, NumberKind NumberKind, string? NumberLabel,
    string? Title, string FileName, bool IsSpecial, string? Cover, string? Blurhash, float Aspect, int PageCount, double Duration,
    int? Year, DateTime AddedAt, ProgressDto? Progress, string? Genres = null)
{
    /// <summary>The series of books it belongs to ("The Farseer Trilogy", 1), whatever its folder.</summary>
    public string? Saga { get; init; }
    public double? SagaNumber { get; init; }
    /// <summary>Magazines: "2024-06" or "2024-06-15".</summary>
    public string? Issued { get; init; }
    /// <summary>"fr", "en"…</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? Language { get; init; }
}

/// <summary>An episode in the list of its show. Rating: its own, which few have. A person without an id has no page yet.</summary>
public record EpisodeDto(ItemCardDto Item, string? Summary, DateTime? PublishedAt, double? Rating, List<EpisodePersonDto> People);
public record EpisodePersonDto(int? Id, string Name, string Role, string? Portrait, string? Blurhash);

public record ContinueDto(ItemCardDto Item, string SeriesName, int LibraryId, LibraryKind Kind)
{
    /// <summary>For a new release: its day, the cover of its series, and whether it is the only book there.</summary>
    public DateTime? PublishedAt { get; init; }
    public string? SeriesCover { get; init; }
    public bool Alone { get; init; }
    /// <summary>For the shelves of plugins.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? Authors { get; init; }
    /// <summary>For the card of a book that was begun, which says something about it: its own words, or those of its series.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? Summary { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public double? Rating { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? AgeRating { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public int? Year { get; init; }
}

public record SeriesDetailDto(int Id, int LibraryId, string LibraryName, LibraryKind Kind, string Name, string? OriginalName,
    string? Summary, string? Authors, string? Narrators, string? Genres, string? Tags, string? Publisher, string? Language,
    int? Year, string? Status, string? AgeRating, string? Cover, string? Blurhash, float Aspect, int ItemCount, long TotalPages,
    double TotalDuration, DateTime AddedAt, DateTime UpdatedAt, string LockedFields, string ProviderIds, bool CoverLocked,
    string? Backdrop, string? BackdropBlurhash, double? Rating, List<Metadata.ExternalLink> Links, DateTime? MetadataFetchedAt,
    List<ItemCardDto> Items, int? ContinueItemId, Dictionary<int, List<CompanionDto>> Companions,
    List<string>? Formats = null)
{
    public string? Origin { get; init; }
    /// <summary>The way it is read when the person has not chosen: "rtl", "ltr" or "vertical". Null for what is not drawn.</summary>
    public string? Reading { get; init; }
    /// <summary>A strip for wide screens and a tall picture for phones, when there are.</summary>
    public string? Banner { get; init; }
    public string? Poster { get; init; }
    /// <summary>The choice of an administrator for this series, or null.</summary>
    public string? ReadingMode { get; init; }
    public string? Artists { get; init; }
    /// <summary>The address of the music of the page.</summary>
    public string? Theme { get; init; }
    /// <summary>For administrators: changed by hand, so left alone by the scans and the sources.</summary>
    public bool Custom { get; init; }
    /// <summary>One book that belongs to no series: this page is that of the book.</summary>
    public bool Alone { get; init; }
    /// <summary>"series", "saga" or "trilogy"; and what an administrator said, or null when its name says it.</summary>
    public string Form { get; init; } = Forms.Series;
    public string? FormSaid { get; init; }
    public string? Studios { get; init; }
    /// <summary>The collection, the author or the studio whose folder it is in, from the nearest.</summary>
    public List<GroupLink> Within { get; init; } = [];
    /// <summary>The same series in its other languages, to read or to listen to. Null: there is only this one.</summary>
    public WaysDto? Ways { get; init; }
}

public record TrackDto(int Index, string? Title, double Duration, double Offset, string Mime, long Size);
public record ChapterDto(int Index, string Title, double Start, double End);

public record ItemDetailDto(ItemCardDto Card, int LibraryId, LibraryKind Kind, string SeriesName, string? SeriesCover,
    string? Summary, string? Authors, string? Narrators, string? Genres, string? Publisher, string? Language, string? Isbn,
    long Size, string Path, List<TrackDto> Tracks, List<ChapterDto> Chapters, int? PrevId, int? NextId, string Version,
    string ProviderIds, string LockedFields, bool CoverLocked, List<Metadata.ExternalLink> Links, DateTime? MetadataFetchedAt, DateTime? PublishedAt,
    List<CompanionDto> Companions, string? SeriesBackdrop, string? Tags, string? AgeRating, double? Rating)
{
    /// <summary>The series of books a source puts it in ("Dune", 2), whatever its folder.</summary>
    public string? Saga { get; init; }
    public double? SagaNumber { get; init; }
    public string? SeriesBanner { get; init; }
    public string? SeriesPoster { get; init; }
    public string? Origin { get; init; }
    public string? Reading { get; init; }
    public string? Artists { get; init; }
    public string? Guests { get; init; }
    /// <summary>The fields of the house: "lent" → "Marie".</summary>
    public Dictionary<string, string> Own { get; init; } = [];
    /// <summary>The address of the music of the page: its own, or that of its series.</summary>
    public string? Theme { get; init; }
    /// <summary>The summary is that of the series: this one has none of its own.</summary>
    public bool SeriesSummary { get; init; }
    /// <summary>For administrators: changed by hand, so left alone by the scans and the sources.</summary>
    public bool Custom { get; init; }
    /// <summary>The only book of its series.</summary>
    public bool Alone { get; init; }
    /// <summary>It belongs to no series: there is no other page to go to.</summary>
    public bool Standalone { get; init; }
    public string? Studios { get; init; }
    public List<GroupLink> Within { get; init; } = [];
    /// <summary>This very book in its other languages, to read or to listen to. Null: there is only this one.</summary>
    public WaysDto? Ways { get; init; }
}

/// <summary>The other form of the same book: the text of an audiobook, or the audiobook of a text.</summary>
public record CompanionDto(ItemCardDto Card, string SeriesName, string LibraryName, int LibraryId, LibraryKind Kind, string? Authors, string? Narrators);
/// <summary>A book offered in the link dialog. Score is 0 to 1 (how much title and author agree).</summary>
public record LinkCandidateDto(CompanionDto Item, double Score, bool Linked, int? LinkedTo);
public record LinkInput(int OtherId);

public record PagedDto<T>(int Total, List<T> Items);

/// <summary>"Ago": the seconds since this was true, for a place kept by a device while it had no network.</summary>
public record ProgressInput(int? Page, string? Locator, double? Position, double? Percent, bool? Finished, string? Pointer = null, double? Ago = null, double? Spent = null);

public record LibraryInput(string Name, LibraryKind Kind, List<string> Paths, int? SortOrder, bool? Visible, bool? Adult,
    GroupingMode? Grouping, bool? UseLocalMetadata, bool? ImageFolders, bool? FetchMetadata, List<string>? MetadataProviders, string? MetadataLanguage, string? ReadingMode = null, bool? KeepBeside = null, bool? SagaPages = null, string? Category = null, Scanning.Rules? Rules = null);

public record SeriesEditInput(string? Name, string? OriginalName, string? Summary, string? Authors, string? Narrators, string? Genres,
    string? Tags, string? Publisher, string? Language, int? Year, string? Status, string? AgeRating, List<string>? LockedFields,
    string? Origin = null, string? ReadingMode = null, string? Artists = null, double? Rating = null, bool? Custom = null, string? Studios = null, string? Form = null);

public record ItemEditInput(string? Title, double? Number, NumberKind? NumberKind, string? Summary, string? Authors, string? Narrators,
    string? Genres, string? Publisher, string? Language, string? Isbn, int? Year, List<string>? LockedFields, string? Saga = null, double? SagaNumber = null, string? Artists = null, string? Guests = null, double? Rating = null, bool? Custom = null, string? Tags = null, string? AgeRating = null);

public static class Map
{
    public static ProgressDto? Progress(Progress? p) => p == null ? null : new ProgressDto(p.Page, p.Locator, p.Position, p.Percent, p.Finished, p.UpdatedAt, p.Locator == null ? p.Pointer : null);

    public static ItemCardDto Card(Item i, Progress? p) => new(i.Id, i.SeriesId, i.Format, i.Number, i.NumberKind, i.NumberLabel, i.Title,
        i.FileName, i.IsSpecial, i.CoverKey, i.CoverBlurhash, i.CoverAspect, i.PageCount, i.Duration, i.Year, i.AddedAt, Progress(p), string.IsNullOrEmpty(i.Genres) ? i.Series?.Genres : i.Genres) { Language = Metadata.Languages.Two(i.Language), Issued = i.Format == ItemFormat.Audio ? null : Scanning.Issues.Said(i.PublishedAt), Saga = i.Saga, SagaNumber = i.SagaNumber };

    public static SeriesCardDto Card(Series s, double readPercent = 0, int finished = 0, LibraryKind? kind = null, List<string>? formats = null, string? genres = null) =>
        new(s.Id, s.LibraryId, s.Name, s.CoverKey, s.CoverBlurhash, s.CoverAspect, s.ItemCount, s.Year, s.Authors ?? s.Artists, s.AddedAt, s.UpdatedAt, readPercent,
            kind ?? s.Library?.Kind, string.IsNullOrEmpty(s.Genres) ? genres : s.Genres, s.Language, s.Status, s.AgeRating, s.Rating, s.TotalPages, s.TotalDuration, finished, formats) { Origin = Media.Reading.Type(s.Origin), Form = s.Alone ? null : Forms.Of(s) };

    /// <summary>A book that was begun, or that comes next: with what there is to say about it. What was emptied by hand stays empty.</summary>
    public static ContinueDto Begun(Item i, Progress? p)
    {
        var s = i.Series!; var closed = ByHand.Locks(i.LockedFields); bool Free(string field) => !closed.Contains(field);
        return new(Card(i, p), s.Name, i.LibraryId, s.Library!.Kind)
        {
            Alone = s.ItemCount == 1, SeriesCover = s.CoverKey, PublishedAt = i.PublishedAt,
            Summary = BrowseEndpoints.Beginning(i.Summary ?? (Free("summary") ? s.Summary : null), 320), Rating = i.Rating ?? (Free("rating") ? s.Rating : null), AgeRating = i.AgeRating ?? (Free("ageRating") ? s.AgeRating : null), Year = i.Year ?? s.Year,
            Authors = i.Authors ?? (Free("authors") ? s.Authors : null) ?? i.Artists ?? s.Artists,
        };
    }

    public static TitleDto Title(Item i) => new(i.Title, i.FileName, i.Number, i.NumberKind, i.NumberLabel, i.IsSpecial, i.Saga, i.SagaNumber);
}
