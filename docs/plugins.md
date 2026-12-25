# Make your own plugin

A plugin can add a page, a button, badges on the covers, a source of metadata, a theme, or work that runs in the background.
It is a small .NET project and, if it shows something, a file of plain JavaScript.

The best way to start is to copy one that works. **[Book of the Day](../plugins/Athenaeum.BookOfTheDay)** was written for
that: 90 lines of C#, 60 of JavaScript, every one of them explained. It picks a book from your shelves each day, with a
button, a page and a badge.

<img src="images/plugin-example.webp" alt="The page of the Book of the Day plugin">

- [Your first plugin, in ten minutes](#your-first-plugin-in-ten-minutes)
- [What is in it](#what-is-in-it)
- [Identity and versions](#identity-and-versions)
- [In the server](#in-the-server)
- [In the interface](#in-the-interface)
- [A source of metadata](#a-source-of-metadata)
- [Give it to others](#give-it-to-others)
- [Good manners](#good-manners)

## Your first plugin, in ten minutes

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), Git, and an Athenaeum Server to try it on.

**1. Copy the example.** In PowerShell on Windows, or in a terminal on Linux:

```sh
git clone https://github.com/Synthmania89/athenaeum-server
cd athenaeum-server/plugins
cp -r Athenaeum.BookOfTheDay My.Plugin
```

**2. Give it its name.** In `My.Plugin`, rename `Athenaeum.BookOfTheDay.csproj` to `My.Plugin.csproj`. The folder and the
project must have the same name, that is how the build finds it.

**3. Give it its identity.** Make a new id, with `[guid]::NewGuid()` in PowerShell or `uuidgen` on Linux. Put it in two places:
`guid` in `plugin.json`, and `PluginId` in the `.cs` file. Change the name and the description there too. Then replace
`book-of-the-day` with a short name of your own everywhere it appears, in the `.cs`, the `.js` and the `.csproj`, and
`__bookOfTheDay` in the `.js`: two plugins must not answer at the same address.

**4. Build the zip.**

```powershell
.\build.ps1 My.Plugin                    # Windows, in the plugins folder
```
```sh
../deploy/build-plugins.sh               # Linux: every plugin
```

**5. Try it.** The zip is in `dist`. In Athenaeum: **Administration › Plugins › Install a .zip**, then **Restart**.

Change something, raise `<Version>` in the `.csproj`, build, install the new zip: it takes the place of the old one.

## What is in it

```
My.Plugin/
  My.Plugin.csproj      the project, and the version
  plugin.json           who it is: id, name, description
  logo.webp             its square picture, 320 x 320 (.png and .jpg work too)
  MyPlugin.cs           the server's half
  web/my-plugin.js      the browser's half, if it shows something
```

The heart of it is one class:

```csharp
public class BookOfTheDayPlugin : IPlugin
{
    public static readonly Guid PluginId = Guid.Parse("d3a0c5e7-41b9-4f6e-8c2d-9b7f15e6a840");

    public Guid Id => PluginId;
    public string Name => "Book of the Day";
    public string Description => "One book from your own library, picked each day.";
    public Version Version => typeof(BookOfTheDayPlugin).Assembly.GetName().Version!;

    // A form in the administration. The server draws it and saves the answers.
    public IReadOnlyList<PluginSetting> Settings =>
    [
        new("from", "Pick from", SettingType.Select, "Everything", null, ["Everything", "Books", "Comics and manga", "Audiobooks"]),
        new("badge", "Mark today's book on its cover", SettingType.Bool, "true"),
    ];

    // Loaded in the browser once somebody is signed in.
    public IReadOnlyList<ClientAsset> ClientAssets => [new("js", $"api/plugins/book-of-the-day/script.js?v={Version}")];

    public void ConfigureServices(IServiceCollection services) => services.AddSingleton<Picker>();

    public void MapEndpoints(IEndpointRouteBuilder routes) { /* your addresses, under /api/plugins/<name>/ */ }
}
```

And in the browser:

```js
const A = window.Athenaeum.plugin('book-of-the-day')

A.header.register('open', { label: 'Book of the Day', icon: SUN, run: () => A.navigate('/p/book-of-the-day/today') })

A.pages.register('today', { title: 'Book of the Day', icon: SUN, render: async el => {
  const { book } = await A.api.get('api/plugins/book-of-the-day/today')
  el.textContent = book ? `Today: ${book.id}` : 'No book for today.'
} })
```

The whole of it: [BookOfTheDayPlugin.cs](../plugins/Athenaeum.BookOfTheDay/BookOfTheDayPlugin.cs) and
[book-of-the-day.js](../plugins/Athenaeum.BookOfTheDay/web/book-of-the-day.js).

## Identity and versions

`plugin.json` travels in the zip, next to the DLL. The server reads it without running anything.

```json
{
  "guid": "d3a0c5e7-41b9-4f6e-8c2d-9b7f15e6a840",
  "name": "Book of the Day",
  "description": "One book from your own library, picked each day.",
  "owner": "Synthmania",
  "category": "Example",
  "targetAbi": "2.0.0",
  "repository": "https://github.com/Synthmania89/athenaeum-server/releases/latest/download/manifest.json",
  "changelog": "First version."
}
```

| | |
|---|---|
| `guid` | The plugin's **id, for life**. The same as `IPlugin.Id`. A zip with an id that the server knows is an update, whatever the file is called. |
| version | Written once, as `<Version>` in the `.csproj`. The build copies it into the zip. |
| `targetAbi` | The oldest server it runs on. An older server refuses it, and says which version it needs. |
| `repository` | The `manifest.json` where its new versions come out ([Give it to others](#give-it-to-others)). Leave it out if you have none. |
| `changelog` | What is new. Shown next to the **Update** button. |

**How updates work.** The server compares the installed version with those in its repositories, by id. A newer one shows up on
the plugin's card, with its changelog and an **Update** button. The new version is put next to the old one, takes its place
at the next start, and keeps the settings and the data, since both belong to the id. A plugin only takes updates from the
repository it comes from, so that nobody else can publish one under its id.

<img src="images/admin-plugins.webp" alt="The Plugins page: each plugin with its logo, version and description, and an update that is ready">

## In the server

Ask for these in the constructor of your services, or as parameters of your endpoints.

| Contract | Gives |
|---|---|
| `IPluginSettings` | the answers to your settings: `settings.Get(PluginId, "key")` |
| `IPluginStorage` | a folder of your own for data: `storage.Folder(PluginId)` |
| `ILibraryHost` | the libraries: list, books, search by title, scan, what each account may open; since 2.1, everything about one book, and its cover |
| `IReadingHost` | since 2.1: where people are in their books, as they turn the pages, and how many they finished |
| `IShelfHost` | the libraries **as one person sees them**: series with their volumes, single books and episodes, and a search by words, people, genres and years. What the account may not open is not in the answers. Each comes with a `Card`, to hand over to `A.ui` ([below](#covers-and-windows)) |
| `IThemeSource` | not asked for, but given: [your themes](#themes) |
| `IHttpClientFactory`, `ILogger<T>` | the usual tools of ASP.NET Core |

Settings can be `Text`, `Password`, `Number`, `Bool`, `Select` and `TextArea`.

Who is asking, in an endpoint:

```csharp
api.MapGet("/today", (HttpContext http) =>
{
    var userId = int.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var isAdmin = http.User.IsInRole("admin");
    …
}).RequireAuthorization();          // signed-in people only; RequireAuthorization("admin") for administrators
```

For work in the background, register a `BackgroundService` with `services.AddHostedService<MyWorker>()`.

The contracts are all in one file, with comments: [Contracts.cs](../src/Athenaeum.Plugins/Contracts.cs).

## In the interface

`Athenaeum.plugin('name')` gives your plugin a space of its own. You register small functions, the interface draws what they
return in its own style, so everything follows the theme.

| | |
|---|---|
| `A.badges.register(id, card => [...])` | badges on the covers. A badge is `{ pos: 'tl' \| 'tr' \| 'bl' \| 'br', text or icon, tint, label }`; `tint` is the colour of its glass |
| `A.cards.registerFilter(id, card => bool)` | hide some cards |
| `A.cards.registerActions(id, card => [...])` | small buttons on the cards |
| `A.details.registerInfo`, `registerLinks`, `registerActions` | rows, links and buttons on the pages of series and books |
| `A.details.registerSection(id, (el, detail) => …)` | a section of your own on those pages |
| `A.details.registerMenu(id, detail => [...])` | lines in the **⋮** menu of those pages: `{ label, icon, run }` |
| `A.library.registerActions(id, library => [...])` | buttons at the top of the page of a library |
| `A.home.register(id, { title, place, render })` | a row of the home page. The administrator moves it among the others or turns it off; `place` (`first`, `middle`, `last`) is where it stands until then |
| `A.pages.register(id, { title, icon, render })` | a page of your own, at `/p/<plugin>/<id>`, listed in the side menu. `render(el, { rest })`: `rest` is what follows in the address, `/p/<plugin>/<id>/<rest>`. `tab: true` puts it next to the libraries, at the top; `bleed: true` gives it the whole width, for a picture from edge to edge |
| `configures: '<id of the plugin>'`, in a page or a menu entry | the card of your plugin in **Administration › Plugins** gets a **Configure** button that leads there. With `todo: 'text'`, the card says what is still missing (server 2.1.2) |
| `account: { text, button, linked }`, in a page | your page is listed in **Linked accounts**, in the profile of each person (server 2.1.2) |
| `A.search.registerSection(id, (el, { q, found }) => …)` | a section under the search results |
| `A.header.register(id, { label, icon, run, badge })` | a button at the top |
| `A.menu.register(id, { label, icon, run })` | an entry in the account menu |
| `A.shortcuts.register(id, [{ id, keys, label, run }])` | keys, such as `Shift+H` or `K` |
| `A.player.state()`, `toggle()`, `seek(s)`, `setRate(r)`, `playItem(id)` | the audio player |
| `A.player.registerMarkers(id, itemId => [...])` | marks on the progress bar |
| `A.reader.state()` | what is open in the reader, and where |
| `A.prefs.get(key)`, `set(key, value)` | choices of each person, kept with the account on every device |
| `A.api.get`, `post`, `put`, `del` | talk to the server, signed in |
| `A.navigate(path)`, `A.toast(text)`, `A.me()` | change page, show a message, the account |
| `A.lang()`, `A.locale()` | the language (`en`, `fr`, `es`, `it`, `pt`, `de`, `ru`, `ja`, `ar`), and its name for dates and numbers: `toLocaleDateString(A.locale())` |
| `A.on('route' \| 'player' \| 'player:time' \| 'reader', …)` | be told when something happens |

A card holds what badges need: `type`, `id`, `title` or `name`, `genres`, `language`, `rating`, `formats`, `progress`. An icon is
the text of an SVG, 24 by 24.

**Colours and pieces**: `var(--accent)`, `var(--text)`, `var(--dim)`, `var(--bg)`, `var(--card)`; the classes `surface`, `btn`,
`btn-primary`, `btn-ghost`, `chip` and `input`. With them, your page looks right in every theme, light, dark or
bright. Text on the accent colour is `var(--on-accent)`, and text in the accent colour `var(--accent-text)`: never black or white by hand.

**Languages**: the interface speaks nine. English is enough for a first version; a table by language, as in the example, does
the rest. Arabic is written from right to left: use `margin-inline-start` rather than `margin-left`, and your page follows.

### Covers and windows

`A.ui` lends you what the interface draws with, so that your covers have their badges, their progress and their links like all the others:

| | |
|---|---|
| `A.ui.row(el, { title, to, cards })` | a row that goes sideways, with its arrows |
| `A.ui.grid(el, { cards })` | covers that fill the width |
| `A.ui.episodes(el, { cards, named })` | episodes one under the other, each with a button to listen; `named` says the show |
| `A.ui.dialog({ title, wide, render, foot })` | a window; `render(el, close)` fills it |
| `await A.ui.confirm({ title, text, yes, danger })` | a question; `true` when the answer is yes |

A card is what the server gives for a series or a book (`api/…`, or `Card` of `IShelfHost`). Add `under` for a line below the title, `here: true` on a shelf that already
has the name of the series, or give `{ el, key }` to put something of your own in the row. The first three give a function that takes away what they drew: call it
when your page closes.

`IShelfHost`, `IThemeSource`, `A.ui`, `A.home`, `A.library`, `registerMenu`, `rest`, `tab` and `bleed` are there since 2.7.1, in the files of 25 December 2026. Write
`"targetAbi": "2.7.1.1"` in your `plugin.json` when you use one of them. [Collections](../plugins/Athenaeum.Collections) uses them all.

## Themes

A theme is a page colour, a text colour and an accent. The server works out the rest: panels, lines, grey texts, buttons, and the shades that keep it all readable.

```csharp
public class MyThemes : IThemeSource
{
    public IReadOnlyList<InterfaceTheme> Themes { get; } =
    [
        new("my-lagoon", "Lagoon", Background: "#eaf7f8", Text: "#1f4045", Accent: "#7ccbd3") { Group = "light", Names = new Dictionary<string, string> { ["fr"] = "Lagon" } },
        // Two or three colours: the buttons and the bars go from one to the next, and the background can have lights of its own.
        new("my-aurora", "Aurora", "#07131f", "#dff5f0", "#3ee6a8")
        {
            Group = "mixed", Accent2 = "#8a6bff", Accent3 = "#35b8ff",
            Gradient = "radial-gradient(70rem 40rem at 100% 30%, #2d2a5e, transparent 72%), linear-gradient(0deg, #07131f 30%, #0e2233)",
        },
    ];
}

// in your plugin
public void ConfigureServices(IServiceCollection services) => services.AddSingleton<IThemeSource, MyThemes>();
```

They appear in *My profile › Theme*, on the shelf of their `Group`: `pastel`, `light`, `dark`, `vivid`, `mixed`, or a name of your own. Two themes with the same `Family`, a light one and a
dark one, share a card. The id stays with the account of those who choose the theme, so do not change it. The 83 of Enhanced are in one file, a line for each:
[themes.json](../plugins/Athenaeum.Enhanced/web/themes.json).

## A source of metadata

Implement `IMetadataProvider`, and register it. It then appears in Administration › Metadata, next to the built-in ones.

```csharp
public class MySource(IHttpClientFactory http) : IMetadataProvider
{
    public string Key => "mysource";
    public string Name => "My source";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book };

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct)
    {
        // Ask your source for query.Title and query.Author, and return what it knows.
        return [new MetadataCandidate(Key, "42", "The Time Machine", 1895, "H. G. Wells")];
    }

    public async Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct) => new()
    {
        Provider = Key, ExternalId = externalId, Title = "The Time Machine", Authors = ["H. G. Wells"], Genres = ["Science Fiction"],
        Images = [new RemoteImage("https://example.com/cover.jpg")],
    };
}

// in your plugin
public void ConfigureServices(IServiceCollection services) => services.AddSingleton<IMetadataProvider, MySource>();
```

For manga, say where the series comes from: `Origin = "KR"` makes it a manhwa, and `LongStrip = true` opens it as one long strip
(server 2.1).

A source can say more (server 2.2). Implement these on the same class, only those that make sense:

| | |
|---|---|
| `IMetadataProviderTerms` | the licence of its data and pictures, the credit it wants, and whether a business may use it. A source that says nothing is left aside on a server used by a business |
| `IEditionProvider` | the other editions and recordings of a book |
| `IPersonProvider` | an author, an artist or a narrator: portrait, biography, dates. You get some of their books, to tell two people of the same name apart. For the host or the guest of a podcast (server 2.3), `About` has what the notes say of them |
| `IPersonSearch` | everybody that your source has under a name, for an administrator to choose from (server 2.3) |
| `IEpisodeProvider` | single episodes of podcasts (server 2.3) |
| `IBookSeriesProvider` | series of books as a whole: their title, text and pictures, and their volumes in order (server 2.3) |

In a `MetadataResult`, `Authors` wrote it and `Artists` drew it: they are shown apart since server 2.3. `InSeries` gives the series of the book and its place in it. In a `RemoteImage`, `Author`, `License`, `LicenseUrl` and `Page` are
shown under the picture, and `Kind` can be a `Banner`, a `Poster`, an `AudiobookCover` or a `Portrait`.

## Give it to others

**A file.** Send the zip, that is enough.

**A repository**, so that people get updates. It is a JSON file somewhere on the web, a `manifest.json`. `deploy/build-plugins.sh <address>` writes it for you, as `dist/manifest.json`:

```json
[{
  "guid": "d3a0c5e7-41b9-4f6e-8c2d-9b7f15e6a840",
  "name": "Book of the Day",
  "overview": "One book from your shelves, picked each morning.",
  "owner": "Synthmania",
  "category": "Example",
  "imageUrl": "https://example.com/Athenaeum.BookOfTheDay.webp",
  "versions": [{
    "version": "1.1.0",
    "targetAbi": "2.0.0",
    "changelog": "First version.",
    "sourceUrl": "https://example.com/Athenaeum.BookOfTheDay-1.1.0.zip",
    "checksum": "the MD5 of the zip",
    "timestamp": "2026-12-22T00:00:00Z"
  }]
}]
```

<img src="images/admin-catalog.webp" alt="The Catalog, with the field to add plugins by link">

People paste its link in **Administration › Plugins › Catalog › Add by link**, and your plugins show up right below. The
address of your GitHub project is enough, if its latest release or its main branch has a `manifest.json`. A GitHub release
is a fine place for these files: the address `https://github.com/<you>/<project>/releases/latest/download/manifest.json` always
gives the newest one. New versions go at the top of `versions`.

The plugins of this project come out that way, in the same [releases](../../../releases/latest) as the server and the apps. Every
server knows that repository from the start.

## Good manners

- **Rights.** `IShelfHost` only shows what an account may open. `ILibraryHost` shows everything. Check `AllowedLibraries(userId)`, and `HostBook.Adult`, before you show a book to
  somebody. The example does both.
- **Titles are text.** Put them in the page with `textContent`, never with `innerHTML`.
- **Addresses.** Keep to `/api/plugins/<your name>/`.
- **Files.** Never change or delete a file in a library.
- **Trust.** A plugin runs inside the server, with all its rights. Install only those whose author you trust, and say plainly
  what yours sends over the Internet.
