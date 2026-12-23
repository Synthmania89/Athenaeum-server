using System.Security.Claims;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.BookOfTheDay;

/// <summary>
/// A small but complete plugin, to read and to copy. It has a setting, an endpoint, a service that looks into the
/// libraries, and a script that adds a button, a page and a badge to the interface.
/// The guide that goes with it: docs/plugins.md.
/// </summary>
public class BookOfTheDayPlugin : IPlugin
{
    // Yours for life, and the same as in plugin.json: this is how the server knows that a newer zip is an update.
    // Make your own with [guid]::NewGuid() or uuidgen.
    public static readonly Guid PluginId = Guid.Parse("d3a0c5e7-41b9-4f6e-8c2d-9b7f15e6a840");

    public Guid Id => PluginId;
    public string Name => "Book of the Day";
    public string Description => "One book from your own library, picked each day: a button in the menu, a page, and a badge on its cover.";
    public Version Version => typeof(BookOfTheDayPlugin).Assembly.GetName().Version!;   // <Version> of the .csproj

    // The administration draws the form and saves the answers. Read them with IPluginSettings.
    public IReadOnlyList<PluginSetting> Settings =>
    [
        new("from", "Pick from", SettingType.Select, "Everything", null, ["Everything", "Books", "Comics and manga", "Audiobooks"]),
        new("badge", "Mark today's book on its cover", SettingType.Bool, "true"),
    ];

    // Loaded in the browser once somebody is signed in. The version in the address makes browsers take the new file.
    public IReadOnlyList<ClientAsset> ClientAssets => [new("js", $"api/plugins/book-of-the-day/script.js?v={Version}")];

    // Your own classes. The server gives them what they ask for in their constructor.
    public void ConfigureServices(IServiceCollection services) => services.AddSingleton<Picker>();

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        // A prefix of your own, so that two plugins never fight over an address.
        var api = routes.MapGroup("/api/plugins/book-of-the-day");

        api.MapGet("/script.js", () => Results.Stream(typeof(BookOfTheDayPlugin).Assembly.GetManifestResourceStream("book-of-the-day.js")!, "text/javascript; charset=utf-8"));

        // RequireAuthorization: only for people who are signed in. Without it, anybody could ask.
        api.MapGet("/today", async (HttpContext http, Picker picker, IPluginSettings settings, CancellationToken ct) =>
        {
            var userId = int.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var book = await picker.TodayAsync(userId, settings.Get(PluginId, "from") ?? "Everything", ct);
            return Results.Ok(new { book = book == null ? null : new { book.Id, book.SeriesId }, badge = settings.Get(PluginId, "badge") != "false" });
        }).RequireAuthorization();
    }
}

/// <summary>Picks the book. The same day gives the same book to everyone who can open the same libraries.</summary>
public class Picker(ILibraryHost library)
{
    public async Task<HostBook?> TodayAsync(int userId, string from, CancellationToken ct)
    {
        // Never show what the account may not open. This is up to the plugin: ILibraryHost gives everything.
        var allowed = library.AllowedLibraries(userId);
        var shelves = new List<(int Id, int Books)>();
        foreach (var l in library.Libraries().Where(l => allowed.Contains(l.Id) && !l.Adult && Wanted(l.Kind, from)))
            shelves.Add((l.Id, (await library.BooksAsync(l.Id, 0, 1, ct)).Total));
        var total = shelves.Sum(s => s.Books);
        if (total == 0) return null;

        // A number that changes every day and jumps around the shelves; the next book if this one is 18+.
        var start = DateOnly.FromDateTime(DateTime.Now).DayNumber * 7919L % total;
        for (var i = 0; i < Math.Min(total, 50); i++)
        {
            var n = (int)((start + i) % total);
            foreach (var (id, books) in shelves)
            {
                if (n >= books) { n -= books; continue; }
                var book = (await library.BooksAsync(id, n, 1, ct)).Books.FirstOrDefault();
                if (book is { Adult: false }) return book;
                break;
            }
        }
        return null;
    }

    private static bool Wanted(MediaKind kind, string from) => from switch
    {
        "Books" => kind == MediaKind.Book,
        "Comics and manga" => kind is MediaKind.Comic or MediaKind.Manga,
        "Audiobooks" => kind == MediaKind.Audiobook,
        _ => kind != MediaKind.Podcast,
    };
}
