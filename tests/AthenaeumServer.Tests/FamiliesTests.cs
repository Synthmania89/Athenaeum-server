using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>The same series in several languages is one page, and two series that only share a title are two.</summary>
public class FamiliesTests
{
    private static Families.Member Of(int id, string name, string? language, LibraryKind kind = LibraryKind.Manga, string? authors = null, string? original = null, string ids = "{}", string? folder = null, int? family = null, bool byHand = false, params int[] works) =>
        new(id, kind, name, original, authors, language, ids, folder ?? name, family, byHand) { Works = [.. works] };
    private static Dictionary<int, int?> Sort(params Families.Member[] all) => Families.Sort(all);

    [Fact]
    public void TheSameTitleInTwoLanguagesIsOne()
    {
        var now = Sort(Of(1, "One Piece", "fr", authors: "Eiichiro Oda"), Of(2, "One Piece", "English", authors: "Oda, Eiichiro"), Of(3, "Naruto", "fr", authors: "Masashi Kishimoto"));
        Assert.Equal(1, now[1]); Assert.Equal(1, now[2]); Assert.Null(now[3]);
    }

    [Fact]
    public void WhatIsNotInTwoKnownLanguagesStaysApart()
    {
        Assert.All(Sort(Of(1, "Batman", "en"), Of(2, "Batman", "en")).Values, Assert.Null);
        Assert.All(Sort(Of(1, "Batman", "en"), Of(2, "Batman", null)).Values, Assert.Null);
        Assert.All(Sort(Of(1, "Alice", "fr", authors: "Jean Dupont"), Of(2, "Alice", "en", authors: "Lewis Carroll")).Values, Assert.Null);
    }

    [Fact]
    public void ATitleThatTwoSeriesShareSaysNothingUnlessTheYearDoes()
    {
        Assert.All(Sort(Of(1, "Batman", "fr"), Of(2, "Batman", "fr"), Of(3, "Batman", "en")).Values, Assert.Null);
        var now = Sort(Of(1, "Batman", "fr", folder: "Batman (2011) (FR)"), Of(2, "Batman", "fr", folder: "Batman (2016) (FR)"), Of(3, "Batman", "en", folder: "Batman (2016) (EN)"), Of(4, "Batman", "en", folder: "Batman (2011) (EN)"));
        Assert.Equal(now[1], now[4]); Assert.Equal(now[2], now[3]); Assert.NotEqual(now[1], now[2]);
    }

    [Fact]
    public void AnotherTitleIsFoundByTheOriginalOneByTheSourceOrByTheWorks()
    {
        Assert.Equal(1, Sort(Of(1, "L'Attaque des Titans", "fr", original: "Shingeki no Kyojin"), Of(2, "Attack on Titan", "en", original: "Shingeki no Kyojin"))[2]);
        Assert.Equal(1, Sort(Of(1, "Les Chevaliers du Zodiaque", "fr", ids: """{"anilist":"30043"}"""), Of(2, "Saint Seiya", "en", ids: """{"anilist":"30043"}"""))[2]);
        Assert.Equal(1, Sort(Of(1, "Seul sur Mars", "fr", LibraryKind.Book, works: 7), Of(2, "The Martian", "en", LibraryKind.Book, works: 7))[2]);
        // One book of ten in common: a volume that is in two sagas, and not the same saga.
        Assert.Null(Sort(Of(1, "Robots", "fr", LibraryKind.Book, works: [1, 2, 3, 4, 5]), Of(2, "Foundation", "en", LibraryKind.Book, works: [5, 6, 7, 8, 9]))[2]);
    }

    [Fact]
    public void ATextGoesWithItsRecordingAndNotWithWhatIsDrawn()
    {
        var now = Sort(Of(1, "The Expanse", "en", LibraryKind.Book, "James S. A. Corey"), Of(2, "The Expanse", "en", LibraryKind.Audiobook, "James S.A. Corey"), Of(3, "The Expanse", "fr", LibraryKind.Audiobook, "James S. A. Corey"), Of(4, "The Expanse", "fr", LibraryKind.Comic, "James S. A. Corey"));
        Assert.Equal([1, 1, 1], new[] { now[1], now[2], now[3] }.Select(x => x ?? 0)); Assert.Null(now[4]);
    }

    [Fact]
    public void WhatSomebodySaidIsNotDiscussed()
    {
        // Joined by hand, whatever they are called; set apart by hand, whatever they are called.
        Assert.Equal(5, Sort(Of(5, "Bakuman", "fr", family: 5, byHand: true), Of(9, "Something else", null, family: 5, byHand: true))[9]);
        Assert.All(Sort(Of(1, "Dune", "fr", LibraryKind.Book, byHand: true), Of(2, "Dune", "en", LibraryKind.Book)).Values, Assert.Null);
        // A third language that comes later joins those that were joined by hand.
        Assert.Equal(5, Sort(Of(5, "Bakuman", "fr", family: 5, byHand: true), Of(9, "Bakuman", "en", family: 5, byHand: true), Of(2, "Bakuman", "es"))[2]);
    }

    [Theory]
    [InlineData("The Expanse (FR)", "fr"), InlineData("One Piece [EN] 12", "en"), InlineData("Dune (vf)", "fr"), InlineData("Akira (Japanese)", "ja"), InlineData("Tintin (VO)", null)]
    [InlineData("It (1986)", null), InlineData("Conversations (it)", null), InlineData("Tintin en Amérique", null), InlineData("Batman (2016)", null)]
    public void TheLanguageIsReadBetweenBrackets(string name, string? language) => Assert.Equal(language, NameParser.LanguageOf(name));

    [Fact]
    public void TheNearestFolderSaysTheLanguage()
    {
        var root = Path.Combine(Path.DirectorySeparatorChar.ToString(), "books");
        Assert.Equal("fr", NameParser.LanguageOf(Path.Combine(root, "Expanse (EN)", "Expanse (FR)", "01 - Leviathan.epub"), [root]));
        Assert.Null(NameParser.LanguageOf(Path.Combine(root, "Expanse", "01 - Leviathan.epub"), [root]));
        // The folder of the library is not looked at.
        Assert.Null(NameParser.LanguageOf(Path.Combine(root + " (FR)", "Expanse", "01.epub"), [root + " (FR)"]));
    }

    [Theory]
    [InlineData("HS02 - 25 ans d'illustrations", 2, "25 ans d'illustrations"), InlineData("Hors-série 3 - Le guide", 3, "Le guide"), InlineData("Special 1", 1, null)]
    public void ASpecialKeepsItsOwnNumber(string name, double number, string? title)
    {
        var p = NameParser.ParseItem(name, "Les Légendaires", LibraryKind.Comic);
        Assert.True(p.IsSpecial); Assert.Equal(number, p.Number); Assert.Equal(title, p.Title);
    }

    [Fact]
    public void TheLanguageIsNoPartOfTheTitleNorANarrator()
    {
        var p = NameParser.ParseItem("2011 - Leviathan Wakes (Jefferson Mays) (EN)", "The Expanse", LibraryKind.Audiobook);
        Assert.Equal(("Leviathan Wakes", "Jefferson Mays", "en"), (p.Title, p.Narrator, p.Language));
        var q = NameParser.ParseItem("Batman T03 - La mort (FR)", "Batman", LibraryKind.Comic);
        Assert.Equal((3d, "La mort", "fr"), (q.Number, q.Title, q.Language));
    }
}
