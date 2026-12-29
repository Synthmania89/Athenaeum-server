using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>What the folders of a library mean, without a server and without a file.</summary>
public class FoldersTests
{
    private const string Root = "/books";
    private static Found Book(string rel) => new(Root, $"{Root}/{rel}", rel.EndsWith(".epub") ? ItemFormat.Epub : ItemFormat.Archive, Path.GetDirectoryName($"{Root}/{rel}")!, "1", 1, []);
    /// <summary>An audiobook in a folder of its own.</summary>
    private static Found Heard(string rel) => new(Root, $"{Root}/{rel}", ItemFormat.Audio, Path.GetDirectoryName($"{Root}/{rel}")!, "1", 1, [$"{Root}/{rel}/a.mp3", $"{Root}/{rel}/b.mp3"]);
    private static Dictionary<string, Known> By(params (string Under, string Author)[] who) => new Dictionary<string, Known>(who.SelectMany(w => All.Where(b => b.Path.StartsWith($"{Root}/{w.Under}")).Select(b => KeyValuePair.Create(b.Path, new Known(w.Author, null, null, null)))));
    [ThreadStatic] private static List<Found>? _all;
    private static List<Found> All => _all ??= [];
    private static FolderPlan Plan(LibraryKind kind, Layout? layout, Func<Dictionary<string, Known>>? known, params string[] books)
    {
        _all = [.. books.Select(b => kind == LibraryKind.Audiobook && !Path.HasExtension(b) ? Heard(b) : Book(b))];
        return Folders.Plan(All, kind, layout ?? Layout.Default(kind), known?.Invoke());
    }
    private static string Roles(FolderPlan p) => string.Join("; ", p.Holders.Select(h => $"{h.Rel}={h.Role}").Concat(p.Series.Select(s => $"{s.Rel}=Series")).Order(StringComparer.Ordinal));
    private static Candidate At(FolderPlan p, string rel) => p.At[$"{Root}/{rel}"];

    [Fact]
    public void Three_floors_of_comics_are_a_collection_its_series_and_a_book_alone_in_it()
    {
        var p = Plan(LibraryKind.Comic, null, null, "Lantern Collection/Lantern/Lantern - Volume 01.cbz", "Lantern Collection/Lantern/Lantern - Volume 02.cbz", "Lantern Collection/Night Watch/Night Watch - Volume 01.cbz", "Lantern Collection/The Last Lamp.cbz", "Clockwork.cbz");
        Assert.Equal("Lantern Collection/Lantern=Series; Lantern Collection/Night Watch=Series; Lantern Collection=Collection", Roles(p));
        Assert.Equal(("dir:Lantern Collection/Lantern", "Lantern Collection"), (At(p, "Lantern Collection/Lantern/Lantern - Volume 01.cbz").GroupKey, At(p, "Lantern Collection/Lantern/Lantern - Volume 01.cbz").Within));
        Assert.Equal(("file:Lantern Collection/The Last Lamp.cbz", "Lantern Collection"), (At(p, "Lantern Collection/The Last Lamp.cbz").GroupKey, At(p, "Lantern Collection/The Last Lamp.cbz").Within));
        Assert.Equal(("file:Clockwork.cbz", null), (At(p, "Clockwork.cbz").GroupKey, At(p, "Clockwork.cbz").Within));
    }

    [Fact]
    public void Two_floors_are_a_series_and_its_books_with_no_collection()
    {
        var p = Plan(LibraryKind.Comic, null, null, "Clockwork/Clockwork T01.cbz", "Clockwork/Clockwork T02.cbz");
        Assert.Equal("Clockwork=Series", Roles(p));
        Assert.Empty(p.Holders);
    }

    [Fact]
    public void Series_only_leaves_nothing_above_them_and_a_loose_book_alone()
    {
        var p = Plan(LibraryKind.Book, new Layout { Levels = [FolderRole.Series] }, () => By(("Ivy Stone", "Ivy Stone")), "Ivy Stone/Realm of Ash/Ember Trilogy/One.epub", "Ivy Stone/Realm of Ash/Ember Trilogy/Two.epub", "Ivy Stone/The Orphan.epub", "Nora Bell/High.epub", "Nora Bell/Low.epub");
        Assert.Equal("Ivy Stone/Realm of Ash/Ember Trilogy=Series; Nora Bell=Series", Roles(p));
        Assert.Equal(("file:Ivy Stone/The Orphan.epub", null), (At(p, "Ivy Stone/The Orphan.epub").GroupKey, At(p, "Ivy Stone/The Orphan.epub").Within));
    }

    [Fact]
    public void Novels_begin_with_the_author_then_a_collection_then_a_trilogy()
    {
        var p = Plan(LibraryKind.Book, null, () => By(("Ivy Stone", "Ivy Stone")),
            "Ivy Stone/Realm of Ash/Ember Trilogy/One.epub", "Ivy Stone/Realm of Ash/Ember Trilogy/Two.epub", "Ivy Stone/Realm of Ash/Frost Trilogy/Three.epub", "Ivy Stone/Mist/Four.epub", "Ivy Stone/Mist/Five.epub", "Ivy Stone/The Orphan.epub", "Lone.epub");
        Assert.Equal("Ivy Stone/Mist=Series; Ivy Stone/Realm of Ash/Ember Trilogy=Series; Ivy Stone/Realm of Ash/Frost Trilogy=Series; Ivy Stone/Realm of Ash=Collection; Ivy Stone=Author", Roles(p));
        Assert.Equal("Ivy Stone/Realm of Ash", At(p, "Ivy Stone/Realm of Ash/Ember Trilogy/One.epub").Within);
        Assert.Equal(("file:Ivy Stone/The Orphan.epub", "Ivy Stone"), (At(p, "Ivy Stone/The Orphan.epub").GroupKey, At(p, "Ivy Stone/The Orphan.epub").Within));
        Assert.Null(At(p, "Lone.epub").Within);
    }

    [Fact]
    public void A_folder_with_only_books_is_an_author_when_the_books_say_so_and_a_series_when_they_do_not()
    {
        var p = Plan(LibraryKind.Book, null, () => By(("Stone, Ivy", "Ivy Stone"), ("Harry Lark", "Ana King")), "Stone, Ivy/One.epub", "Stone, Ivy/Two.epub", "Harry Lark/Three.epub", "Harry Lark/Four.epub");
        Assert.Equal("Harry Lark=Series; Stone, Ivy=Author", Roles(p));
        Assert.Equal("Ivy Stone", p.Holders.Single().Name);
    }

    [Fact]
    public void Before_anything_is_known_a_name_of_a_person_is_enough_but_not_with_volumes_or_its_own_name_on_the_books()
    {
        var p = Plan(LibraryKind.Book, null, null, "Ivy Stone/One.epub", "Ivy Stone/Two.epub", "Harry Lark/Harry Lark and the Door.epub", "Harry Lark/Harry Lark and the Key.epub", "The Long Road/01 - Dust.epub", "The Long Road/02 - Rain.epub");
        Assert.Equal("Harry Lark=Series; Ivy Stone=Author; The Long Road=Series", Roles(p));
    }

    [Fact]
    public void An_expected_author_whose_books_are_by_others_is_a_collection()
    {
        var p = Plan(LibraryKind.Book, null, () => By(("Star Harbour/Dawn", "Ana King"), ("Star Harbour/Dusk", "Leo Marsh")), "Star Harbour/Dawn/One.epub", "Star Harbour/Dawn/Two.epub", "Star Harbour/Dusk/Three.epub");
        Assert.Equal("Star Harbour/Dawn=Series; Star Harbour/Dusk=Series; Star Harbour=Collection", Roles(p));
    }

    [Fact]
    public void The_folder_of_an_audiobook_is_the_book_and_not_a_floor()
    {
        var p = Plan(LibraryKind.Audiobook, null, () => By(("Ivy Stone", "Ivy Stone")), "Ivy Stone/Ember Trilogy/01 - One", "Ivy Stone/Ember Trilogy/02 - Two", "Ivy Stone/The Orphan", "Dune of Glass");
        Assert.Equal("Ivy Stone/Ember Trilogy=Series; Ivy Stone=Author", Roles(p));
        Assert.Equal("dir:Ivy Stone/The Orphan", At(p, "Ivy Stone/The Orphan").GroupKey);
        Assert.Equal(("dir:Dune of Glass", null), (At(p, "Dune of Glass").GroupKey, At(p, "Dune of Glass").Within));
    }

    [Fact]
    public void Volumes_next_to_another_series_stay_together()
    {
        var p = Plan(LibraryKind.Comic, null, null, "Lantern/Lantern 01.cbz", "Lantern/Lantern 02.cbz", "Lantern/Annuals/Annual 01.cbz", "Lantern/Annuals/Annual 02.cbz");
        Assert.Equal("dir:Lantern", At(p, "Lantern/Lantern 01.cbz").GroupKey);
        Assert.Equal("dir:Lantern", At(p, "Lantern/Lantern 02.cbz").GroupKey);
        Assert.Equal("dir:Lantern/Annuals", At(p, "Lantern/Annuals/Annual 01.cbz").GroupKey);
    }

    [Fact]
    public void What_an_administrator_says_of_a_folder_comes_first()
    {
        var layout = Layout.Default(LibraryKind.Comic) with { Folders = new() { ["Lantern"] = FolderRole.Series, ["Moon/Works"] = FolderRole.Studio } };
        var p = Plan(LibraryKind.Comic, layout, null, "Lantern/First arc/1.cbz", "Lantern/Second arc/2.cbz", "Moon/Works/Tide/1.cbz", "Moon/Works/Tide/2.cbz");
        Assert.Equal("Lantern=Series; Moon/Works/Tide=Series; Moon/Works=Studio; Moon=Collection", Roles(p));
        Assert.All(new[] { "Lantern/First arc/1.cbz", "Lantern/Second arc/2.cbz" }, b => Assert.Equal("dir:Lantern", At(p, b).GroupKey));
        Assert.Equal("hand", p.Series.First(s => s.Rel == "Lantern").Why);
    }

    [Fact]
    public void Names_floors_and_groupings_can_be_changed()
    {
        string[] books = ["Old/Vault Collection/1.cbz", "Old/Vault Collection/2.cbz", "Studio Pine/Cone/1.cbz", "Studio Pine/Cone/2.cbz"];
        Assert.Contains("Old/Vault Collection=Collection", Roles(Plan(LibraryKind.Comic, Layout.Default(LibraryKind.Comic) with { Names = new() { ["* Collection"] = FolderRole.Collection } }, null, books)));
        Assert.Contains("Studio Pine=Studio", Roles(Plan(LibraryKind.Comic, Layout.Default(LibraryKind.Comic) with { Levels = [FolderRole.Studio, FolderRole.Series], Smart = false }, null, books)));
        var none = Plan(LibraryKind.Comic, Layout.Default(LibraryKind.Comic) with { Collections = false }, null, books);
        Assert.Empty(none.Holders);
        Assert.Equal("dir:Studio Pine/Cone", At(none, "Studio Pine/Cone/1.cbz").GroupKey);
        // Not deeper than one folder: what is under it is its own.
        Assert.Equal("Old=Series; Studio Pine=Series", Roles(Plan(LibraryKind.Comic, Layout.Default(LibraryKind.Comic) with { Levels = [FolderRole.Series], Smart = false }, null, books)));
    }

    [Fact]
    public void As_before_every_folder_with_books_is_a_series()
    {
        var p = Plan(LibraryKind.Book, Layout.Default(LibraryKind.Book) with { Classic = true }, null, "Ivy Stone/One.epub", "Ivy Stone/Mist/Two.epub", "Lone.epub");
        Assert.Equal("Ivy Stone/Mist=Series; Ivy Stone=Series", Roles(p));
        Assert.Equal("dir:Ivy Stone", At(p, "Ivy Stone/One.epub").GroupKey);
    }

    [Fact]
    public void A_layout_is_kept_as_text_and_the_usual_one_is_not()
    {
        Assert.Null(Layout.Default(LibraryKind.Book).Text(LibraryKind.Book));
        var mine = Layout.Default(LibraryKind.Comic) with { Folders = new() { ["/Lantern\\Arc/"] = FolderRole.Pass }, Depth = 99, Levels = [FolderRole.Series, FolderRole.Author] };
        var back = Layout.Of(new Library { Kind = LibraryKind.Comic, Layout = mine.Text(LibraryKind.Comic) });
        Assert.Equal((12, FolderRole.Pass, 1), (back.Depth, back.Folders["Lantern/Arc"], back.Levels.Count));
        Assert.Equal(2, Layout.Of(new Library { Kind = LibraryKind.Comic, Layout = "{ not json" }).Levels.Count);
    }

    [Theory]
    [InlineData("Hobb, Robin", "Robin Hobb", true)]
    [InlineData("Robin HOBB", "Robin Hobb", true)]
    [InlineData("Hobb", "Robin Hobb", true)]
    [InlineData("Robin", "Robin Hobb", false)]
    [InlineData("J.K. Rowling", "J. K. Rowling", true)]
    [InlineData("Dune", "Frank Herbert", false)]
    public void A_folder_is_named_after_somebody(string folder, string person, bool same) => Assert.Equal(same, Folders.Same(folder, person));

    [Theory]
    [InlineData(true, false, "Book 01.m4b", "Book 02.m4b")]
    [InlineData(false, false, "Dune - Part 1.m4b", "Dune - Part 2.m4b")]
    [InlineData(false, false, "01.mp3", "02.mp3", "03.mp3")]
    [InlineData(false, false, "01 - The Letter.mp3", "02 - The Road.mp3")]
    [InlineData(true, true, "The Orphan.mp3", "The Letter.mp3")]
    [InlineData(true, true, "The Orphan.m4b")]
    [InlineData(false, false, "The Orphan.m4b")]
    public void Recordings_side_by_side_are_books_or_pieces_of_one(bool apart, bool shelf, params string[] files) => Assert.Equal(apart, LibraryScanner.BooksApart([.. files.Select(f => (f, 1000L))], shelf));

    [Theory]
    [InlineData(null, "The Farseer Trilogy", "trilogy")]
    [InlineData(null, "Le Cycle de Fondation", "saga")]
    [InlineData(null, "Clockwork", "series")]
    [InlineData("saga", "Clockwork", "saga")]
    public void What_several_books_are_called(string? said, string name, string form) => Assert.Equal(form, Forms.Of(said, name));
}
