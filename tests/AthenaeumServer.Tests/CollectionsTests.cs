using Athenaeum.Collections;
using Athenaeum.Plugins;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>The collections that the folders make in the plugin: one for each, never two, and what somebody put in one stays.</summary>
public class CollectionsTests
{
    private static HostGroup Group(int id, int library, string folder, string? name = null, string role = "collection", int? parent = null, bool adult = false) => new(id, library, MediaKind.Comic, role, name ?? folder[(folder.LastIndexOf('/') + 1)..]) { Folder = folder, ParentId = parent, Adult = adult, Series = [id * 10] };
    private static string Said(List<Collection>? l) => l == null ? "same" : string.Join("; ", l.Select(c => $"{c.Name}={string.Join('+', c.Folders.Select(f => f.Id))}"));

    [Fact]
    public void Each_folder_that_is_a_collection_has_one_and_asking_again_changes_nothing()
    {
        List<HostGroup> groups = [Group(1, 1, "Lantern"), Group(2, 1, "Ivy Stone", role: "author"), Group(3, 1, "Ivy Stone/Realm", parent: 2), Group(4, 1, "Lantern/Night", parent: 1)];
        var made = Folders.Follow([], groups);
        // A collection inside another is a part of it; one in the folder of an author is a collection.
        Assert.Equal("Lantern=1; Realm=3", Said(made));
        Assert.Null(Folders.Follow(made!, groups));
    }

    [Fact]
    public void One_that_an_administrator_made_before_takes_the_folder_of_that_name_and_two_libraries_make_one()
    {
        var own = new Collection("a", "read", "lantérn ") { Text = "Mine.", Members = [new("series", 99)] };
        var made = Folders.Follow([own], [Group(1, 1, "Lantern"), Group(7, 2, "Novels/Lantern", adult: true)])!;
        Assert.Equal("lantérn =1+7", Said(made));
        Assert.Equal(("Mine.", 1, false), (made[0].Text, made[0].Members.Count, made[0].Adult));
        // Two folders of one name in the same library are two collections.
        Assert.Equal("Best=1; Best=2", Said(Folders.Follow([], [Group(1, 1, "A/Best"), Group(2, 1, "B/Best")])));
        // Somebody's own is left alone.
        Assert.Equal("Lantern=; Lantern=1", Said(Folders.Follow([new Collection("p", "read", "Lantern") { Personal = true }], [Group(1, 1, "Lantern")])));
    }

    [Fact]
    public void A_name_that_changes_in_Athenaeum_is_followed_unless_one_was_chosen_here()
    {
        var made = Folders.Follow([], [Group(1, 1, "Lantern")])!;
        var renamed = Folders.Follow(made, [Group(1, 1, "Lantern", "Lantern Bay")])!;
        Assert.Equal(("Lantern Bay", made[0].Id), (renamed[0].Name, renamed[0].Id));
        Assert.Equal("My lamps", Folders.Follow([made[0] with { Name = "My lamps" }], [Group(1, 1, "Lantern", "Lantern Bay")])![0].Name);
    }

    [Fact]
    public void A_folder_that_is_gone_takes_its_collection_with_it_only_when_nothing_was_put_in()
    {
        var made = Folders.Follow([], [Group(1, 1, "Lantern"), Group(2, 1, "Moss")])!;
        made[1] = made[1] with { Members = [new("book", 5)] };
        Assert.Equal("Moss=", Said(Folders.Follow(made, [])));
        // Put away, it stays away; and the folder that comes back with another number is the same one.
        var away = Folders.Follow([made[0] with { Hidden = true }], [Group(31, 1, "Lantern")])!;
        Assert.Equal(("Lantern=31", true), (Said(away), away[0].Hidden));
    }
}
