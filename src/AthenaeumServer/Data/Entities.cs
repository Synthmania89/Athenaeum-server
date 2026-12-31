namespace AthenaeumServer.Data;

/// <summary>What a library holds. Drives the scanner, the labels and the reader.</summary>
public enum LibraryKind { Comic = 0, Manga = 1, Book = 2, Audiobook = 3, Podcast = 4 }

/// <summary>Physical shape of an item.</summary>
public enum ItemFormat { Archive = 0, Pdf = 1, Epub = 2, ImageFolder = 3, Audio = 4 }

/// <summary>What the item number means. Display labels come from this ("Tome 3", "Chapitre 12").</summary>
public enum NumberKind { None = 0, Volume = 1, Chapter = 2, Issue = 3, Episode = 4 }

/// <summary>How the scanner groups files into series.</summary>
public enum GroupingMode { Folder = 0, EmbeddedMetadata = 1 }

public class Library
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public LibraryKind Kind { get; set; }
    /// <summary>Root folders, one per line.</summary>
    public string Paths { get; set; } = "";
    public int SortOrder { get; set; }
    public bool Visible { get; set; } = true;
    /// <summary>Adult libraries are hidden from every user who has not been granted access explicitly.</summary>
    public bool Adult { get; set; }
    public GroupingMode Grouping { get; set; } = GroupingMode.Folder;
    /// <summary>Read metadata.json / metadata.opf / ComicInfo.xml found next to or inside the files.</summary>
    public bool UseLocalMetadata { get; set; } = true;
    /// <summary>Treat a folder of loose images as one book.</summary>
    public bool ImageFolders { get; set; } = true;
    /// <summary>Look up descriptions and covers online for new series (off for adult image folders by default).</summary>
    public bool FetchMetadata { get; set; } = true;
    /// <summary>Metadata providers for this library, in order (comma separated); null = the defaults of its kind.</summary>
    public string? MetadataProviders { get; set; }
    /// <summary>Preferred metadata language for this library ("fr", "en"...); null = the server default.</summary>
    public string? MetadataLanguage { get; set; }
    /// <summary>Custom tile image key (uploaded), or null to use a series collage.</summary>
    public string? CoverKey { get; set; }
    /// <summary>"rtl", "ltr" or "vertical" for every series of this library; null = worked out for each one (<see cref="Media.Reading"/>).</summary>
    public string? ReadingMode { get; set; }
    /// <summary>What is known of its books, and the pictures that were chosen, are also written in its folders, next to them (<see cref="Scanning.Beside"/>).</summary>
    public bool KeepBeside { get; set; } = true;
    /// <summary>For books and audiobooks: those of one saga that are each in their own folder stand together on a page of the saga (<see cref="Scanning.LibraryScanner"/>).</summary>
    public bool SagaPages { get; set; } = true;
    /// <summary>Why nothing can be written in its folders. Null: it can.</summary>
    public string? BesideError { get; set; }
    /// <summary>What each floor of its folders stands for, as JSON (<see cref="Scanning.Layout"/>). Null: the usual one of its kind.</summary>
    public string? Layout { get; set; }
    /// <summary>For what is drawn from Japan and its neighbours: "manga", "manhwa" or "hentai", each with its own name, picture and shelves. Null: its kind says it all.</summary>
    public string? Category { get; set; }
    /// <summary>How it is shown, as JSON (<see cref="Api.LibraryView"/>). Null: the usual one of its kind.</summary>
    public string? View { get; set; }
    /// <summary>What it does differently, as JSON (<see cref="Scanning.Rules"/>): its picture, its files, its hour. Null: nothing.</summary>
    public string? Rules { get; set; }
    public DateTime? LastScanAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public IEnumerable<string> PathList => Paths.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

public class Series
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    public Library? Library { get; set; }
    /// <summary>Stable grouping key computed by the scanner (folder path or normalized metadata name).</summary>
    public string GroupKey { get; set; } = "";
    public string FolderPath { get; set; } = "";
    public string Name { get; set; } = "";
    public string SortName { get; set; } = "";
    public string? OriginalName { get; set; }
    public string SearchText { get; set; } = "";
    public string? Summary { get; set; }
    public string? Authors { get; set; }
    /// <summary>Who drew it: pencils, colours, illustrations. Somebody who wrote and drew is in both.</summary>
    public string? Artists { get; set; }
    public string? Narrators { get; set; }
    /// <summary>The music of its page: the path of a "theme.mp3" of its folder, or "own:name" for one that was sent. Null: none.</summary>
    public string? Theme { get; set; }
    public string? Genres { get; set; }
    public string? Tags { get; set; }
    public string? Publisher { get; set; }
    public string? Language { get; set; }
    public int? Year { get; set; }
    public string? Status { get; set; }
    public string? AgeRating { get; set; }
    /// <summary>The same as a number of years, worked out at each save; null when nobody says.</summary>
    public int? Age { get; set; }
    /// <summary>For adults, from the age rating, genres and tags; kept up to date by <see cref="AppDb"/>. Null: not worked out yet.</summary>
    public bool? Adult { get; set; }
    public string? CoverKey { get; set; }
    public string? CoverBlurhash { get; set; }
    public float CoverAspect { get; set; } = 0.7f;
    /// <summary>Wide banner image from a metadata provider (AniList banner, Audible hero), used behind the series page.</summary>
    public string? BackdropKey { get; set; }
    public string? BackdropBlurhash { get; set; }
    /// <summary>Where the banner comes from: a source ("anilist", "tmdb"), "chosen" by an administrator, or "glass:&lt;cover&gt;" when the server drew it. Null: an old one, from a source.</summary>
    public string? BackdropSource { get; set; }
    /// <summary>A strip much wider than high, for wide screens, and a tall picture that is not the cover, for phones. Only when there is one; the credits are in <see cref="Artwork"/>.</summary>
    public string? BannerKey { get; set; }
    public string? PosterKey { get; set; }
    /// <summary>JSON object: field to the source it was taken from ("summary": "openlibrary").</summary>
    public string Sources { get; set; } = "{}";
    /// <summary>Its people are in the <see cref="Credit"/> table. False after each change of the names.</summary>
    public bool Indexed { get; set; }
    /// <summary>Country it comes from ("jp", "kr", "cn"), from a source or from its genres and folders. Empty: looked for and not known. Null: not looked for yet.</summary>
    public string? Origin { get; set; }
    /// <summary>Drawn in one long strip (webtoon). Null: not known.</summary>
    public bool? LongStrip { get; set; }
    /// <summary>"rtl", "ltr" or "vertical", chosen by an administrator for this series.</summary>
    public string? ReadingMode { get; set; }
    /// <summary>Last search for a banner.</summary>
    public DateTime? BackdropCheckedAt { get; set; }
    public double? Rating { get; set; }
    /// <summary>Last search for a rating. Null: not looked for yet.</summary>
    public DateTime? RatingCheckedAt { get; set; }
    /// <summary>True when the cover was chosen by an admin or a metadata provider; the scanner then leaves it alone.</summary>
    public bool CoverLocked { get; set; }
    /// <summary>Comma separated field names the scanner and providers must not overwrite.</summary>
    public string LockedFields { get; set; } = "";
    /// <summary>An administrator changed something here: from then on, no scan and no source touches it, until somebody asks for it. See <see cref="AppDb"/>.</summary>
    public bool Custom { get; set; }
    /// <summary>JSON object: provider name to external id.</summary>
    public string ProviderIds { get; set; } = "{}";
    public int ItemCount { get; set; }
    public long TotalPages { get; set; }
    public double TotalDuration { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? MetadataFetchedAt { get; set; }
    /// <summary>Last automatic lookup, matched or not, so unmatched series are not searched again on every pass.</summary>
    public DateTime? MetadataCheckedAt { get; set; }
    /// <summary>The collection, or the folder of the author, that it is in.</summary>
    public int? GroupId { get; set; }
    /// <summary>"series", "saga" or "trilogy", as an administrator said. Null: its name says it (<see cref="Forms"/>).</summary>
    public string? Form { get; set; }
    /// <summary>One book that belongs to nothing: its page is that of the book, and nobody is shown a series.</summary>
    public bool Alone { get; set; }
    /// <summary>The studios that made it. Only what somebody said, or a folder: never the publisher.</summary>
    public string? Studios { get; set; }
    /// <summary>
    /// The same series in another language, or read and listened to, shares this number (<see cref="Scanning.Families"/>): one card stands for all of them, and
    /// their pages lead to one another. Null: there is only this one. "family" among the locked fields: somebody decided, and it stays so.
    /// </summary>
    public int? FamilyId { get; set; }
    public List<Item> Items { get; set; } = [];
}

/// <summary>
/// A folder that holds several series: a collection, an author, a studio (<see cref="Scanning.Folders"/>). It is made again at every scan from the
/// folders, and keeps its number, its name and its pictures.
/// </summary>
public class Group
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    /// <summary>Its folder inside the library, with "/".</summary>
    public string Key { get; set; } = "";
    public string FolderPath { get; set; } = "";
    public Scanning.FolderRole Role { get; set; }
    public string Name { get; set; } = "";
    public string SortName { get; set; } = "";
    /// <summary>The one it is in: the collection of an author.</summary>
    public int? ParentId { get; set; }
    /// <summary><see cref="Metadata.Names.KeyOf"/> of the author, the artist or the studio.</summary>
    public string? PersonKey { get; set; }
    public string? Summary { get; set; }
    /// <summary>A picture that was chosen. Null: those of what is in it.</summary>
    public string? CoverKey { get; set; }
    public string? BackdropKey { get; set; }
    /// <summary>Comma separated: "name", "summary", "cover", "backdrop". What an administrator wrote stays.</summary>
    public string LockedFields { get; set; } = "";
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>How a library was arranged before its folders were read another way: to go back.</summary>
public class Arrangement
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    /// <summary>The layout that was in force then.</summary>
    public string? Layout { get; set; }
    /// <summary>"upgrade", "layout", "folder", "merge".</summary>
    public string Why { get; set; } = "";
    /// <summary>The series that were there and where each book was, compressed JSON.</summary>
    public byte[] Data { get; set; } = [];
}

public class Item
{
    public int Id { get; set; }
    public int SeriesId { get; set; }
    public Series? Series { get; set; }
    public int LibraryId { get; set; }
    public ItemFormat Format { get; set; }
    /// <summary>File path, or folder path for image folders and multi-file audiobooks.</summary>
    public string Path { get; set; } = "";
    public string FileName { get; set; } = "";
    public string? Title { get; set; }
    public double? Number { get; set; }
    public string? NumberLabel { get; set; }
    public NumberKind NumberKind { get; set; }
    public double SortKey { get; set; }
    public bool IsSpecial { get; set; }
    public string SearchText { get; set; } = "";
    public string? Summary { get; set; }
    public string? Authors { get; set; }
    public string? Artists { get; set; }
    public string? Narrators { get; set; }
    /// <summary>Podcast episodes: who is invited.</summary>
    public string? Guests { get; set; }
    /// <summary>As <see cref="Series.Theme"/>, when this book has its own.</summary>
    public string? Theme { get; set; }
    public string? Genres { get; set; }
    public string? Publisher { get; set; }
    public string? Language { get; set; }
    public string? Isbn { get; set; }
    public int? Year { get; set; }
    public string? Tags { get; set; }
    public string? AgeRating { get; set; }
    public double? Rating { get; set; }
    public DateTime? RatingCheckedAt { get; set; }
    public long Size { get; set; }
    /// <summary>Change detector: size + last write ticks of the file (or newest file of a folder).</summary>
    public string Signature { get; set; } = "";
    public int PageCount { get; set; }
    /// <summary>Ordered page entry names (archive entries or file names) separated by '\n'.</summary>
    public string? Pages { get; set; }
    public double Duration { get; set; }
    public string? CoverKey { get; set; }
    public string? CoverBlurhash { get; set; }
    public float CoverAspect { get; set; } = 0.7f;
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Podcast episodes: publication date from the feed or the file.</summary>
    public DateTime? PublishedAt { get; set; }
    /// <summary>JSON object of external ids: "isbn", "audible" (ASIN), "googlebooks", "openlibrary", "itunes", ...</summary>
    public string ProviderIds { get; set; } = "{}";
    /// <summary>Comma separated fields an admin edited; rescans and providers leave them alone.</summary>
    public string LockedFields { get; set; } = "";
    public bool CoverLocked { get; set; }
    public DateTime? MetadataFetchedAt { get; set; }
    public DateTime? MetadataCheckedAt { get; set; }
    /// <summary>As <see cref="Series.Custom"/>.</summary>
    public bool Custom { get; set; }
    /// <summary>The series of books it belongs to when a source says so ("Dune", 2): not the folder it is in, which is <see cref="Series"/>.</summary>
    public string? Saga { get; set; }
    public double? SagaNumber { get; set; }
    /// <summary>What says the language: "name", a mark on the file or its folders, "text", its own words, or "file", what it says of itself. Null: not looked at yet.</summary>
    public string? LanguageFrom { get; set; }
    /// <summary>The same book in all its forms: text, recordings, translations. Books and audiobooks only.</summary>
    public int? WorkId { get; set; }
    public string Sources { get; set; } = "{}";
    /// <summary>What an administrator adds of their own, as JSON: who it is lent to, its shelf (<see cref="Care.OwnFields"/>). Null: nothing.</summary>
    public string? Extra { get; set; }
    public bool Indexed { get; set; }
    public List<AudioTrack> Tracks { get; set; } = [];
    public List<AudioChapter> Chapters { get; set; } = [];
}

public class AudioTrack
{
    public int Id { get; set; }
    public int ItemId { get; set; }
    public int Index { get; set; }
    public string Path { get; set; } = "";
    public string? Title { get; set; }
    public double Duration { get; set; }
    /// <summary>Position of this track's first second inside the whole book.</summary>
    public double Offset { get; set; }
    public string Mime { get; set; } = "audio/mpeg";
    public long Size { get; set; }
    public int Bitrate { get; set; }
}

public class AudioChapter
{
    public int Id { get; set; }
    public int ItemId { get; set; }
    public int Index { get; set; }
    public string Title { get; set; } = "";
    public double Start { get; set; }
    public double End { get; set; }
}

/// <summary>
/// An audiobook and the same book as text, linked by an admin so both open together ("read and listen").
/// An audiobook has one book; a book may have several audiobooks (two narrators, two languages, parts).
/// </summary>
public class ItemLink
{
    public int AudioItemId { get; set; }
    public int BookItemId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum CreditRole { Author = 0, Narrator = 1, Artist = 2, Guest = 3, Studio = 4 }

/// <summary>An author, an artist, a narrator, a guest. Made from the names written on the books; what the sources know of them is looked for afterwards.</summary>
public class Person
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>The name without spaces, dots and accents: "J. K. Rowling" and "J.K. Rowling" are one person.</summary>
    public string Key { get; set; } = "";
    public string SortName { get; set; } = "";
    public string? Summary { get; set; }
    public string? SummaryCredit { get; set; }
    public string? SummaryUrl { get; set; }
    public int? Born { get; set; }
    public int? Died { get; set; }
    public string? PortraitKey { get; set; }
    public string? PortraitBlurhash { get; set; }
    public string ProviderIds { get; set; } = "{}";
    /// <summary>Comma separated: "summary", "portrait". What an administrator chose is not replaced.</summary>
    public string LockedFields { get; set; } = "";
    public DateTime? CheckedAt { get; set; }
}

/// <summary>What somebody did for a book, or for a whole series of comics (then <see cref="ItemId"/> is null).</summary>
public class Credit
{
    public int Id { get; set; }
    public int PersonId { get; set; }
    public int SeriesId { get; set; }
    public int? ItemId { get; set; }
    public CreditRole Role { get; set; }
    public int Order { get; set; }
}

/// <summary>A book as its author wrote it: its text, its recordings and its translations are all this one.</summary>
public class Work
{
    public int Id { get; set; }
    /// <summary>Title and author, normalised; or an id every source shares.</summary>
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Author { get; set; }
    /// <summary>Ids of the work (never of one edition): "wikidata", "openlibrary", "audiosilo", "bookbrainz".</summary>
    public string ProviderIds { get; set; } = "{}";
    /// <summary>When the sources were asked for its editions.</summary>
    public DateTime? EditionsAt { get; set; }
}

/// <summary>An edition or a recording of a work that a source knows, whether it is in the library or not.</summary>
public class Edition
{
    public int Id { get; set; }
    public int WorkId { get; set; }
    /// <summary>"print", "ebook" or "audiobook".</summary>
    public string Format { get; set; } = "";
    public string Provider { get; set; } = "";
    public string? ExternalId { get; set; }
    public string? Title { get; set; }
    public string? Isbn { get; set; }
    public string? Asin { get; set; }
    public string? Publisher { get; set; }
    public string? Language { get; set; }
    public int? Year { get; set; }
    public int? Pages { get; set; }
    public double? Duration { get; set; }
    public bool Abridged { get; set; }
    public string? Narrators { get; set; }
    public string? Url { get; set; }
}

/// <summary>Where a picture kept by the server comes from. Its key is that of the picture, so the credit follows it wherever it is shown.</summary>
public class Artwork
{
    public string Key { get; set; } = "";
    public Athenaeum.Plugins.ImageKind Kind { get; set; }
    /// <summary>Key of the source; "upload" for a file sent by an administrator, "link" for an address pasted by one, "athenaeum" for what the server drew.</summary>
    public string Provider { get; set; } = "";
    public string? Url { get; set; }
    /// <summary>Page of the picture at its source.</summary>
    public string? Page { get; set; }
    public string? Author { get; set; }
    /// <summary>As the source writes it. Null: it says nothing.</summary>
    public string? License { get; set; }
    public string? LicenseUrl { get; set; }
    /// <summary>Drawn by the server from the cover. Never shown as a picture of the publisher.</summary>
    public bool Generated { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}

public class User
{
    /// <summary>Same id as the portal's users table.</summary>
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string Role { get; set; } = "user";
    /// <summary>Image key of the user's avatar (served by /img/{key}/{w}).</summary>
    public string? AvatarUrl { get; set; }
    public DateTime FirstSeenAt { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;
    /// <summary>JSON blob for reader and player preferences (reading direction, speed, theme...).</summary>
    public string Preferences { get; set; } = "{}";
    /// <summary>Local accounts (created on this server) have a password; portal users do not.</summary>
    public string? PasswordHash { get; set; }
    /// <summary>The password was changed then: whoever signed in before signs in again.</summary>
    public DateTime? SessionsFrom { get; set; }
    /// <summary>KOReader signs in with the MD5 of the password: this is a hash of that, made when the person types the password here.</summary>
    public string? KoreaderHash { get; set; }
    /// <summary>A disabled account cannot sign in or use the API.</summary>
    public bool Disabled { get; set; }
    /// <summary>The role was set in Athenaeum's admin page: it wins over the role the portal sends.</summary>
    public bool RoleSetHere { get; set; }
    /// <summary>Not listed on the login page; signs in by typing the name.</summary>
    public bool HiddenOnLogin { get; set; }
    /// <summary>May see 18+ content: series rated so, and adult libraries by default. Null: administrators yes, the others no.</summary>
    public bool? AllowAdult { get; set; }
    public bool SeesAdult => AllowAdult ?? IsAdmin;
    /// <summary>18+ content in the big banner of the home page too: only when an administrator turned it on for this person.</summary>
    public bool AdultInBanner { get; set; }
    /// <summary>The person does not want what they read to be kept (<see cref="BookRead"/>, <see cref="ReadingSession"/>).</summary>
    public bool NoJournal { get; set; }
    /// <summary>What a person who is not an administrator may do (<see cref="Auth.Rights"/>).</summary>
    public int Rights { get; set; } = (int)Auth.Rights.Usual;
    /// <summary>Books for older people than this are not shown. Null: no limit.</summary>
    public int? MaxAge { get; set; }
    /// <summary>With <see cref="MaxAge"/>: what says no age is shown all the same.</summary>
    public bool Unrated { get; set; } = true;
    /// <summary>Genres that are not shown to this person, with commas.</summary>
    public string? HiddenGenres { get; set; }
    /// <summary>To write to them: a forgotten password, a book sent to their reader.</summary>
    public string? Email { get; set; }
    /// <summary>Who they are at the identity provider: its address, a space, and the number it gives them.</summary>
    public string? Subject { get; set; }
    public bool IsLocal => PasswordHash != null;
    public bool IsAdmin => Role.Equals("admin", StringComparison.OrdinalIgnoreCase);
}

public class UserLibraryAccess
{
    public int UserId { get; set; }
    public int LibraryId { get; set; }
    public bool Allowed { get; set; }
}

public class Progress
{
    public int UserId { get; set; }
    public int ItemId { get; set; }
    public int SeriesId { get; set; }
    /// <summary>0-based page for comics, PDFs and image folders.</summary>
    public int Page { get; set; }
    /// <summary>EPUB CFI or any reader-specific locator.</summary>
    public string? Locator { get; set; }
    /// <summary>The same place in an EPUB as KOReader writes it ("/body/DocFragment[4]/body/p[12]/text().0").</summary>
    public string? Pointer { get; set; }
    /// <summary>Seconds into the book for audio.</summary>
    public double Position { get; set; }
    public double Percent { get; set; }
    public bool Finished { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    /// <summary>Taken out of "Continue" by the person, at that moment: it stays out until the book is read further (<see cref="Back"/>).</summary>
    public DateTime? AsideAt { get; set; }

    /// <summary>Where it is, to know after a save whether the person went on reading: a page opened and closed again at the same place is not reading.</summary>
    public (int, string?, string?, double, bool) Place() => (Page, Locator, Pointer, Position, Finished);
    /// <summary>Back in "Continue" when the place is another one than before.</summary>
    public void Back((int Page, string? Locator, string? Pointer, double Position, bool Finished) before)
    {
        if (AsideAt == null) return;
        var words = Locator != before.Locator && before.Locator != null || Locator == null && Pointer != before.Pointer;
        if (Page != before.Page || words || Math.Abs(Position - before.Position) > 5 || Finished != before.Finished) AsideAt = null;
    }
}

/// <summary>How a reading of a book ended, or that it did not.</summary>
public enum ReadState { Reading = 0, Finished = 1, Paused = 2, Dropped = 3 }

/// <summary>
/// One time that a person reads a book: the second time is another one. It keeps the title, so that it can still be told when the book has left the
/// library. Only that person sees it, and may erase it.
/// </summary>
public class BookRead
{
    public int Id { get; set; }
    public int UserId { get; set; }
    /// <summary>Not a foreign key: the reading stays when the book goes.</summary>
    public int ItemId { get; set; }
    public int SeriesId { get; set; }
    public int LibraryId { get; set; }
    public LibraryKind Kind { get; set; }
    public string Title { get; set; } = "";
    public string? Maker { get; set; }
    public ReadState State { get; set; }
    /// <summary>Null when nobody knows: read before the server kept count, or marked with a whole series.</summary>
    public DateTime? StartedAt { get; set; }
    /// <summary>When it was finished or given up.</summary>
    public DateTime? EndedAt { get; set; }
    public double Percent { get; set; }
    /// <summary>The last time something happened to it.</summary>
    public DateTime At { get; set; } = DateTime.UtcNow;
    /// <summary>Stars, 0.5 to 5, of this reading. The reviews that others see are something else.</summary>
    public double? Rating { get; set; }
    public string? Note { get; set; }
    /// <summary>Written by the person, and not by reading.</summary>
    public bool ByHand { get; set; }
}

/// <summary>A moment spent in a book, from when it was opened until it was left alone.</summary>
public class ReadingSession
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int ItemId { get; set; }
    public int ReadId { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime EndedAt { get; set; }
    /// <summary>The seconds that were read or listened to, without the pauses.</summary>
    public int Seconds { get; set; }
    public double From { get; set; }
    public double To { get; set; }
    /// <summary>Pages turned forward, for what has pages.</summary>
    public int Pages { get; set; }
    /// <summary>"web", "android", "mihon", "koreader", or "hand".</summary>
    public string Via { get; set; } = "web";
}

/// <summary>A book on the list of what a person wants to read. It leaves it when it is begun.</summary>
public class WantedBook
{
    public int UserId { get; set; }
    public int ItemId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// A passage that a person marked in a book, a page of a comic with a note, or a moment of an audiobook. Only that person sees it. It is erased in two
/// steps: first put aside (<see cref="DeletedAt"/>), so that a click too many can be undone and the e-readers hear about it.
/// </summary>
public class Mark
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int ItemId { get; set; }
    public int SeriesId { get; set; }
    /// <summary>Kept for when the book has left the library.</summary>
    public string Book { get; set; } = "";
    /// <summary>The range in an EPUB, as a CFI; null for a page or a moment.</summary>
    public string? Cfi { get; set; }
    /// <summary>The same as KOReader writes it: its beginning and its end.</summary>
    public string? Pointer { get; set; }
    public string? PointerEnd { get; set; }
    /// <summary>For what has pages, from 0.</summary>
    public int? Page { get; set; }
    /// <summary>For PDF: the rectangles on the page, "x,y,w,h;…", from 0 to 1.</summary>
    public string? Boxes { get; set; }
    /// <summary>For what is listened to, in seconds.</summary>
    public double? Position { get; set; }
    /// <summary>Where in the book, 0 to 1: what puts the marks in their order.</summary>
    public double Percent { get; set; }
    public string? Chapter { get; set; }
    public string? Text { get; set; }
    public string? Note { get; set; }
    /// <summary>"yellow", "green", "blue", "pink", "violet".</summary>
    public string Color { get; set; } = "yellow";
    /// <summary>"fill", "line", "strike", "wave".</summary>
    public string Style { get; set; } = "fill";
    /// <summary>"web", "koreader", "kobo", "file".</summary>
    public string Via { get; set; } = "web";
    /// <summary>Its name on the device it comes from.</summary>
    public string? Key { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeletedAt { get; set; }
}

/// <summary>What the server did in one hour, as totals: no address, no name, no title. For the charts of the administration.</summary>
public class HourTotal
{
    /// <summary>The hour, in UTC.</summary>
    public DateTime Hour { get; set; }
    public string Name { get; set; } = "";
    public long Count { get; set; }
    public long Bytes { get; set; }
    public long Ms { get; set; }
}

/// <summary>One reading of the folders of a library: what came, what went, and how long it took.</summary>
public class ScanRun
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    public DateTime At { get; set; }
    public double Seconds { get; set; }
    public int Found { get; set; }
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Removed { get; set; }
    public int Errors { get; set; }
    public string? Message { get; set; }
}

/// <summary>What a subscription downloads by itself.</summary>
public enum FeedMode { Nothing = 0, New = 1, Everything = 2 }

/// <summary>A podcast the server follows: its feed is read every few hours and its episodes are put in a folder of a podcast library.</summary>
public class PodcastFeed
{
    public int Id { get; set; }
    public int LibraryId { get; set; }
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Author { get; set; }
    public string? Summary { get; set; }
    public string? Image { get; set; }
    /// <summary>The site of the show, as the feed says.</summary>
    public string? Site { get; set; }
    /// <summary>Folder of the show, inside a folder of the library.</summary>
    public string Folder { get; set; } = "";
    /// <summary>The show in the library, once a first episode has been scanned.</summary>
    public int? SeriesId { get; set; }
    public FeedMode Mode { get; set; } = FeedMode.New;
    /// <summary>How many downloaded episodes to keep; 0: all of them.</summary>
    public int Keep { get; set; }
    /// <summary>With <see cref="FeedMode.New"/>, episodes out after this are downloaded.</summary>
    public DateTime Since { get; set; } = DateTime.UtcNow;
    public DateTime? CheckedAt { get; set; }
    public string? Error { get; set; }
    public string? ETag { get; set; }
    public DateTimeOffset? Modified { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public enum EpisodeState { Listed = 0, Waiting = 1, Downloaded = 2, Failed = 3, Removed = 4 }

/// <summary>An episode a feed talks about, downloaded or not.</summary>
public class PodcastEpisode
{
    public int Id { get; set; }
    public int FeedId { get; set; }
    public string Guid { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Summary { get; set; }
    public DateTime? PublishedAt { get; set; }
    public string AudioUrl { get; set; } = "";
    public double? Duration { get; set; }
    public long Size { get; set; }
    public int? Number { get; set; }
    /// <summary>Its own picture. Null: it has none, and shows that of the show.</summary>
    public string? Image { get; set; }
    /// <summary>The source of the picture, when it is not the feed.</summary>
    public string? ImageFrom { get; set; }
    /// <summary>Last time the picture was looked for elsewhere than in the feed.</summary>
    public DateTime? ImageCheckedAt { get; set; }
    /// <summary>Its page on the site of the show.</summary>
    public string? Page { get; set; }
    public EpisodeState State { get; set; }
    public string? Path { get; set; }
    /// <summary>The file came from this subscription (and not from the folder as it was before): only those are ever deleted.</summary>
    public bool Mine { get; set; }
    public int? ItemId { get; set; }
    public string? Error { get; set; }
    public int Tries { get; set; }
    public DateTime? DownloadedAt { get; set; }
}

/// <summary>Where a KOReader device is in a file, known by the digest KOReader gives it. Files that are not in the library are kept too.</summary>
public class KoreaderPlace
{
    public int UserId { get; set; }
    public string Document { get; set; } = "";
    public string Progress { get; set; } = "";
    public double Percentage { get; set; }
    public string Device { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
}

/// <summary>The digest KOReader gives to a file of the library.</summary>
public class FileDigest
{
    public int ItemId { get; set; }
    public string Digest { get; set; } = "";
    /// <summary>Signature of the file it was made from.</summary>
    public string Signature { get; set; } = "";
}

/// <summary>What the server has written in the folders for a series ("s12") or a book ("i345").</summary>
public class BesideNote
{
    public string Owner { get; set; } = "";
    /// <summary>Digest of what was written, to write only what changed.</summary>
    public string Digest { get; set; } = "";
    /// <summary>The files, one per line.</summary>
    public string Files { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public class Setting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>A named API key for an app or script, acting as the admin who created it.</summary>
public class ApiKey
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>SHA-256 of the key; the key itself is shown once, at creation.</summary>
    public string KeyHash { get; set; } = "";
    /// <summary>First characters, to recognise a key in the list.</summary>
    public string Prefix { get; set; } = "";
    public int UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt { get; set; }
    /// <summary>It may look and not touch.</summary>
    public bool ReadOnly { get; set; }
    /// <summary>The only libraries it opens, by number, with commas. Null: those of its owner.</summary>
    public string? Libraries { get; set; }
    public DateTime? ExpiresAt { get; set; }
}

/// <summary>A link that lets somebody make their own account, with the rights that were chosen beforehand.</summary>
public class Invite
{
    public int Id { get; set; }
    /// <summary>SHA-256 of what is in the link; the link itself is shown once.</summary>
    public string Hash { get; set; } = "";
    public string? Note { get; set; }
    public int Rights { get; set; }
    /// <summary>Libraries that are opened or closed on purpose, as JSON {"3":true}. Null: the usual ones.</summary>
    public string? Access { get; set; }
    public int? MaxAge { get; set; }
    public int Uses { get; set; }
    public int MaxUses { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public string By { get; set; } = "";
}

/// <summary>A browser or an app where somebody is signed in (Auth/Devices.cs). Its number is a digest of its token.</summary>
public class Device
{
    public string Id { get; set; } = "";
    public int UserId { get; set; }
    /// <summary>"Firefox, Windows".</summary>
    public string Name { get; set; } = "";
    public string? Country { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime SeenAt { get; set; } = DateTime.UtcNow;
    /// <summary>Signed out from elsewhere then: its token opens nothing any more.</summary>
    public DateTime? OutAt { get; set; }
}

/// <summary>What an administrator, or whoever has the right, changed: who, when, what. The values themselves are not written here: some are secrets.</summary>
public class Change
{
    public int Id { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public int UserId { get; set; }
    public string By { get; set; } = "";
    /// <summary>"item", "series", "library", "account", "settings", "plugin", "key", "file"…</summary>
    public string What { get; set; } = "";
    public string? Target { get; set; }
    /// <summary>The name it had then.</summary>
    public string? Name { get; set; }
    /// <summary>"edit", "add", "delete", or the last word of the address.</summary>
    public string Action { get; set; } = "";
    /// <summary>The fields that were sent, with commas.</summary>
    public string? Detail { get; set; }
}

/// <summary>One line of what happened to the accounts (Auth/SecurityLog.cs).</summary>
public class SecurityEvent
{
    public int Id { get; set; }
    /// <summary>The first and the last time, when it happened several times.</summary>
    public DateTime FirstAt { get; set; }
    public DateTime At { get; set; }
    /// <summary>Null: nobody here has that name.</summary>
    public int? UserId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string? From { get; set; }
    public string? Device { get; set; }
    /// <summary>The administrator who did it.</summary>
    public string? By { get; set; }
    public int Count { get; set; }
    public bool Seen { get; set; }
}

/// <summary>A file on the quay: it came in, nobody has put it on a shelf yet (Care/Quay.cs).</summary>
public class Arrival
{
    public int Id { get; set; }
    /// <summary>Its name on the quay, from the folder of the quay.</summary>
    public string File { get; set; } = "";
    public long Size { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    /// <summary>Who brought it. Null: it was found in the folder.</summary>
    public int? UserId { get; set; }
    public string? By { get; set; }
    /// <summary>What was read in it, or chosen since, as JSON (Care/Quay.cs).</summary>
    public string About { get; set; } = "{}";
    /// <summary>"waiting", "placed" or "refused".</summary>
    public string State { get; set; } = "waiting";
    /// <summary>Where it went.</summary>
    public string? Went { get; set; }
    public string? Error { get; set; }
}

/// <summary>What the tools for files did to one file, and how to undo it (Care/FileTools.cs).</summary>
public class FileStep
{
    public int Id { get; set; }
    /// <summary>What was done in one go has the same one.</summary>
    public string Batch { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string By { get; set; } = "";
    public int? ItemId { get; set; }
    /// <summary>"move" or "write".</summary>
    public string Kind { get; set; } = "";
    public string From { get; set; } = "";
    /// <summary>Moved: its new place. Written: the part of the file as it was, kept in the data folder.</summary>
    public string To { get; set; } = "";
    public bool Undone { get; set; }
    public string? Error { get; set; }
}

/// <summary>"This sentence is said at this second": what ties the text of a book to its recording. Put by the ears of whoever reads (Api/SpokenEndpoints.cs).</summary>
public class SpokenAnchor
{
    public int Id { get; set; }
    public int BookId { get; set; }
    public int AudioId { get; set; }
    /// <summary>Which file of the book, in the order of reading.</summary>
    public int Part { get; set; }
    /// <summary>Letters from the start of that file.</summary>
    public int Letter { get; set; }
    public double Second { get; set; }
    public int UserId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}
