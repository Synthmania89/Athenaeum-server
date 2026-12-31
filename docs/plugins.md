# Make your own plugin

A plugin can add a page, a button, badges on the covers, a source of metadata, a theme, or work that runs in the background.
It is a small .NET project and, if it shows something, a file of plain JavaScript.

Two ways to start:

- **[The blank plugin](../templates/BlankPlugin)**: every function there is, empty, with a line that says what it does and an example. It
  comes with a small tool that gives it its name, packs it and writes the list that servers read. Download
  [Athenaeum-plugin-template.zip](https://github.com/Synthmania89/Athenaeum-server/releases/latest/download/Athenaeum-plugin-template.zip).
- **[Book of the Day](../plugins/Athenaeum.BookOfTheDay)**, one that works, to read or to copy: 90 lines of C#, 60 of JavaScript, every
  one of them explained. It picks a book from your shelves each day, with a button, a page and a badge.

<img src="images/plugin-example.webp" alt="The page of the Book of the Day plugin">

- [Your first plugin, in ten minutes](#your-first-plugin-in-ten-minutes)
- [What is in it](#what-is-in-it)
- [Its logo](#its-logo)
- [Identity and versions](#identity-and-versions)
- [In the server](#in-the-server)
- [In the interface](#in-the-interface)
- [A source of metadata](#a-source-of-metadata)
- [Give it to others](#give-it-to-others)
- [Add a plugin made by somebody else](#add-a-plugin-made-by-somebody-else)
- [It does not show up, or it is refused](#it-does-not-show-up-or-it-is-refused)
- [Good manners](#good-manners)

## Your first plugin, in ten minutes

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), and an Athenaeum Server to try it on. The commands are the same on
Windows, Linux and a Mac.

**1. Take the blank plugin.** Unzip
[Athenaeum-plugin-template.zip](https://github.com/Synthmania89/Athenaeum-server/releases/latest/download/Athenaeum-plugin-template.zip),
and open a terminal in its folder `my-plugin`.

**2. Give it its name.** This makes its id too, for life, and puts both everywhere they belong:

```sh
dotnet run --file make.cs name "Moon Phase" "Your name"
```

**3. Pack it.**

```sh
dotnet run --file make.cs pack
```

**4. Try it.** The zip is in `dist`. In Athenaeum: **Administration › Plugins › Install a .zip**, then **Restart**. Your plugin is
in the side menu, and says *It works.*

**5. Fill it in.** Open `web/moon-phase.js` and find `badges`:

```js
/** Small marks on a cover. For example: [{ pos: 'tr', text: 'NEW', tint: '#c2410c' }]; pos is tl, tr, bl or br. */
function badges(card) { return [] }
```

Make it `return [{ pos: 'tr', text: 'MOON', tint: '#4c5fd5' }]`, raise `<Version>` in `MoonPhase.csproj` to 1.0.1, `pack`, install the new
zip: it takes the place of the old one, and every cover has your badge.

Then give it [its logo](#its-logo). Ready to share it? [Give it to others](#give-it-to-others).

### Or copy one that works

You need Git too.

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
  logo.webp             its square picture, 320 x 320 (.png and .jpg work too). artwork/logo-maker.html draws one like ours
  MyPlugin.cs           the server's half
  web/my-plugin.js      the browser's half, if it shows something
  make.cs               in the blank plugin: the tool that names, packs and checks. It is not part of the plugin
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

## Its logo

<img src="images/guide-logos.webp" alt="The logos of our six plugins: an owl in stained glass, a gold frame, and a small sign">

The logo is what people see in the catalogue and on the card of your plugin. **The logo maker** draws one like ours, in a minute. It is a page
that you open in your browser: nothing to install, no Internet needed, and nothing leaves it.

<img src="images/guide-maker.webp" width="760" alt="The logo maker: a large preview, thirty-two owls, the colours of the glass and the signs">

**Get it**: open [logo-maker.html](../artwork/logo-maker.html), press the button **Download raw file** (the arrow, at the top right of the file), then open
what you downloaded with a double click. If you have a copy of this project, it is there already: `artwork/logo-maker.html`.

1. **The owl**: one of the thirty-two, or **Use a mascot of mine** for a picture with a transparent background.
2. **The glass**: a colour that no other plugin has. *Cut the glass otherwise* changes the pattern.
3. **The sign**: what your plugin does. Another one: on [lucide.dev](https://lucide.dev), **Copy SVG**, and paste it.
4. **Look at the small ones**: the sign must still be readable.
5. **Download logo.webp**, and put it next to `plugin.json`, in place of the one that is there. `pack` puts it in the zip.

Rather a fox than an owl? [Logos and mascots](maintaining.md#logos-and-mascots) has our colours, and a text to give to an AI that makes pictures, so that yours
is one of the family. Please, no known character, no brand, and nobody else's picture.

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

<img src="images/admin-plugins.webp" alt="The Plugins page: each plugin with its logo, version and description">

## In the server

Ask for these in the constructor of your services, or as parameters of your endpoints.

| Contract | Gives |
|---|---|
| `IPluginSettings` | the answers to your settings: `settings.Get(PluginId, "key")` |
| `IPluginStorage` | a folder of your own for data: `storage.Folder(PluginId)` |
| `ILibraryHost` | the libraries: list, books, search by title, scan, what each account may open; since 2.1, everything about one book, and its cover |
| `IReadingHost` | since 2.1: where people are in their books, as they turn the pages, and how many they finished |
| `IShelfHost` | the libraries **as one person sees them**: series with their volumes, single books and episodes, and a search by words, people, genres and years. What the account may not open is not in the answers. Each comes with a `Card`, to hand over to `A.ui` ([below](#covers-and-windows)) |
| `IGroupHost` | since 3.0.1: the folders that hold several series, collections, authors, studios, with their name, their text, their pictures and the numbers of their series. `Changed` says when they are others |
| `IJournalHost` | since 4.1: what the signed-in person has read, and when, with their passages. It is theirs alone: never show it to somebody else |
| `IDeviceHost` | since 4.1: books as a device that reads needs them: their file, their numbers at other places, and the place of the person. It can write that place too |
| `ITextHost` | since 4.1: the words of a book, chapter by chapter, and up to where a person has read them |
| `INoticeHost` | since 4.1: what happens, for a plugin that tells it elsewhere: new volumes, requests, a scan with errors |
| `IMailHost` | since 4.1: the mail of the server, when the administrator set one up |
| `IOutsideHost` | since 4.1: two `HttpClient`. `Guarded` refuses the devices of the home network: use it for every address that an ordinary account may type |
| `IFolderHost` | since 4.2: a folder of yours beside the books of a series, by its name: find them all, write a file in one, be told when a scan has ended. The scanner leaves the folders `Maps` and `Arts` alone. It writes only where the library keeps its information in its folders |
| `IThemeSource`, `ILogoSource` | not asked for, but given: [your themes](#themes) and [your logos](#logos) |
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
| `A.details.registerSection(id, (el, detail) => …, { place })` | a section of your own on those pages. `place: 'page'`, since 4.2: as wide as the page, under the volumes of a series and above the details of a book. Give back a function: it is called when the page is left. Such a section is on the page of a collection too, with `detail.type` = `'group'` and the numbers of its `series` |
| `A.details.drawSections(el, detail)` | since 4.2, for a plugin that draws the page of a collection itself: the wide sections of the other plugins |
| `A.details.registerMenu(id, detail => [...])` | lines in the **⋮** menu of those pages: `{ label, icon, run }` |
| `A.library.registerActions(id, library => [...])` | buttons at the top of the page of a library. `library.collections` is `true` when the page has a button for its collections already |
| `A.groups.registerPage(id, groupId => path)` | since 3.0.1: the page of a collection that a folder makes is yours, at the address you give. `null`: the server shows its own |
| `A.home.register(id, { title, place, render })` | a row of the home page. The administrator moves it among the others or turns it off; `place` (`first`, `middle`, `last`) is where it stands until then |
| `A.pages.register(id, { title, icon, render })` | a page of your own, at `/p/<plugin>/<id>`, listed in the side menu. `render(el, { rest })`: `rest` is what follows in the address, `/p/<plugin>/<id>/<rest>`. `tab: true` puts it next to the libraries, at the top; `bleed: true` gives it the whole width, for a picture from edge to edge |
| `configures: '<id of the plugin>'`, in a page or a menu entry | the card of your plugin in **Administration › Plugins** gets a **Configure** button that leads there. With `todo: 'text'`, the card says what is still missing (server 2.1.2) |
| `account: { text, button, linked }`, in a page | your page is listed in **Linked accounts**, in the profile of each person (server 2.1.2) |
| `A.search.registerSection(id, (el, { q, found }) => …)` | a section under the search results |
| `A.header.register(id, { label, icon, run, badge })` | a button at the top |
| `A.menu.register(id, { label, icon, run })` | an entry in the account menu |
| `A.shortcuts.register(id, [{ id, keys, label, run }])` | keys, such as `Shift+H` or `K` |
| `A.commands.register(id, { label, icon, title, run })` | since 4.1: an action found by its name in the search field, and with `Ctrl K` |
| `A.side.register(id, () => [{ label, path, icon, count }])` | since 4.1: lines of the side menu, under the libraries |
| `A.beside.register(id, at => ({ label, icon, render }))` | since 4.1: a button in the readers and in the player, that opens something next to the book: on the side on a computer, from below on a phone |
| `A.chosen.registerActions`, `A.filters.registerActions` | since 4.1: buttons for what was ticked in a list, and next to a filter that is on |
| `A.reader.registerSelection`, `A.passages.registerActions` | since 4.1: buttons for the words chosen in a book, and for a passage that was kept |
| `A.charts` | since 4.1: columns, lines, squares, rings, in the colours of the theme, with their figures as a table |
| `A.words(name)` | since 4.1: [your words in other languages](#languages) |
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

**Languages**: the interface speaks nine. English is enough for a first version; [the rest is one file for each language](#languages).
Arabic is written from right to left: use `margin-inline-start` rather than `margin-left`, and your page follows.

**Your scripts come from the server.** The page runs the files that your plugin gives (`script.js` and what it loads from its own address), and nothing else: no script from another
site, no `onclick="…"` in HTML, no `eval`. Use `addEventListener`, and put text in the page with `textContent`. Since server 3.0.1.

### Languages

Since server 4.1. Write one file for each language, `web/words/fr.json`, `es.json`, `ja.json`: the text of your page, then its translation.

```json
{ "Say hello": "Dire bonjour", "{n} books": "{n} livres" }
```

Embed them in the DLL, in your `.csproj`:

```xml
<EmbeddedResource Include="web/words/*.json" LogicalName="words.%(Filename).json" />
```

And read them, with the name of your DLL:

```js
const WORDS = A.words('My.Plugin')
const tr = text => WORDS[A.lang()]?.[text] ?? text
```

The server gathers the words of all the plugins in one small file, and each browser receives its own language, before your script runs. When the person changes
language, the new words are there when your page is drawn again. The language in which your page is written needs no file.

Since server 4.2.1, *Administration › Plugins* reads the same words for what your plugin says of itself: its `Description`, the names of its settings and the help under them. The line of the catalogue, which is read before the
plugin is there, has its languages in `texts`, in `plugin.json`: [see the manifest](#by-hand).

### Covers and windows

`A.ui` lends you what the interface draws with, so that your covers have their badges, their progress and their links like all the others:

| | |
|---|---|
| `A.ui.row(el, { title, to, cards })` | a row that goes sideways, with its arrows |
| `A.ui.grid(el, { cards })` | covers that fill the width |
| `A.ui.shelf(el, { parts, kind, rows, label })` | since 3.0.1: a shelf as in the libraries, `parts` being `[{ key, cards }]`, each with its name above it; one to three `rows` |
| `A.ui.episodes(el, { cards, named })` | episodes one under the other, each with a button to listen; `named` says the show |
| `A.ui.dialog({ title, wide, render, foot })` | a window; `render(el, close)` fills it |
| `await A.ui.confirm({ title, text, yes, danger })` | a question; `true` when the answer is yes |

A card is what the server gives for a series or a book (`api/…`, or `Card` of `IShelfHost`). Add `under` for a line below the title, `here: true` on a shelf that already
has the name of the series, or give `{ el, key }` to put something of your own in the row. The first three give a function that takes away what they drew: call it
when your page closes.

`IShelfHost`, `IThemeSource`, `A.ui`, `A.home`, `A.library`, `registerMenu`, `rest`, `tab` and `bleed` are there since server 2.8. Write
`"targetAbi": "2.8.0"` in your `plugin.json` when you use one of them, `"3.0.1"` for `IGroupHost`, `A.groups` and `A.ui.shelf`, `"3.0.3"` for `ILogoSource`, and `"4.1.0"` for what is marked *since 4.1*. [Collections](../plugins/Athenaeum.Collections) uses them all.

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
dark one, share a card. The id stays with the account of those who choose the theme, so do not change it. The 95 of Enhanced are in one file, a line for each:
[themes.json](../plugins/Athenaeum.Enhanced/web/themes.json).

## Logos

Since server 3.0.3. A drawing is what stands inside an SVG of 100 by 100, with `{1}` to `{5}` where a colour goes, and the name *Athenaeum* as one path in letters that go with it. A mix is
five colours. People choose one of each in *My profile › Logo*, and an administrator the one of the server, which the sign-in page wears too.

```csharp
public class MyLogos : ILogoSource
{
    public string Name => "Moons";
    public IReadOnlyList<LogoDrawing> Drawings { get; } =
        [new("moon", "Moon", Mark: "<path fill=\"{2}\" d=\"M70 12A42 42 0 1 0 88 62 34 34 0 0 1 70 12Z\"/>", Word: "M0 0L24-70…", WordWidth: 524)];
    public IReadOnlyList<LogoMix> Mixes { get; } =
        [new("sunset", "Sunset", ["#ffb347", "#ff7a59", "#ff4f7b", "#c74bd6", "#7a5cff"]), new("theme", "Colour of the theme", [])];
}

// in your plugin
public void ConfigureServices(IServiceCollection services) => services.AddSingleton<ILogoSource, MyLogos>();
```

`Mark` can also be the address of a square picture that your plugin serves without an account, `api/plugins/my-plugin/logos/moon.webp` (server 3.0.4): it keeps its own colours, and the mix is for the name.
`Mix` says which mix suits a drawing best.

Choose colours for a dark page: on a light theme they are drawn darker. The account keeps `moon.sunset`, so do not change the ids; when the plugin is gone, the logo of the server comes back.
Those of Enhanced are in one file: [logos.json](../plugins/Athenaeum.Enhanced/web/logos.json).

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

**A repository**, so that people find it in their catalogue and get the updates. It is a `manifest.json` somewhere on the web: the list of your
plugins, with the address of each zip and its **SHA-256**, a number that only that zip has. The server downloads the zip, works
out the number again, and refuses it when the two are not the same.

### With the blank plugin

**1. Pack it for its address.** Make a project on GitHub, and give its address once. It is kept in `plugin.json`:

```sh
dotnet run --file make.cs pack https://github.com/you/moon-phase
```

`dist` now has `MoonPhase-1.0.0.zip`, `manifest.json` with the right SHA-256, and the picture. Not on GitHub? Give the address of
the folder where the files will be.

**2. Publish.** On GitHub: **Releases › Draft a new release**, tag `v1.0.0`, drop in those three files, **Publish release**. The tag must be
the version, with a `v` in front.

**3. Check.** This reads what you published as a server does, and says what is wrong:

```sh
dotnet run --file make.cs check https://github.com/you/moon-phase
```

**4. Tell people.** Give them `https://github.com/you/moon-phase`.

**A new version**: raise `<Version>`, write what is new in `changelog`, `pack`, and make a new release with the new tag. Three things go together and
come from the same `pack`: the **version**, the **zip** and the **manifest.json**. A new zip with the old `manifest.json` is an update that no server sees.

### By hand

A `manifest.json` looks like this. It is a list, so it starts with `[`, even for one plugin:

```json
[{
  "guid": "d3a0c5e7-41b9-4f6e-8c2d-9b7f15e6a840",
  "name": "Book of the Day",
  "overview": "One book from your shelves, picked each morning.",
  "description": "One book from your own library, picked each day.",
  "owner": "Synthmania",
  "category": "Example",
  "imageUrl": "https://example.com/Athenaeum.BookOfTheDay.webp",
  "versions": [{
    "version": "1.1.0",
    "targetAbi": "2.0.0",
    "changelog": "First version.",
    "sourceUrl": "https://example.com/Athenaeum.BookOfTheDay-1.1.0.zip",
    "sha256": "231057e2641c4e9f4297f9838e7839a2583801071f1f46a89ee47496670a82ab",
    "timestamp": "2026-12-22T00:00:00Z"
  }]
}]
```

| | |
|---|---|
| `guid` | the id of the plugin: the same as in its `plugin.json` and in its code |
| `versions` | the newest **first**. Older ones can stay, for older servers |
| `version` | the one in the zip |
| `targetAbi` | the oldest Athenaeum Server that it runs on |
| `sourceUrl` | the address of the **zip itself**, not of a page about it |
| `sha256` | the SHA-256 of **that** zip. Capitals or small letters, it does not matter |
| `checksum` | the MD5, for servers and lists from before `sha256`. You can leave it out |
| `imageUrl`, `overview`, `description`, `category`, `owner`, `changelog`, `timestamp` | what people see. You can leave them out |
| `texts` | since 4.2.1: the same in other languages, `"texts": { "fr": { "overview": "…", "description": "…", "changelog": "…" } }`. The `changelog` there is that of the newest version. Older servers leave it aside |

The SHA-256 of a file:

```powershell
(Get-FileHash .\MoonPhase-1.0.0.zip).Hash        # Windows
```
```sh
sha256sum MoonPhase-1.0.0.zip                    # Linux
```

Built again, a zip can have another number, even when nothing changed: take the number of the file that you publish.

A GitHub release is a fine place for these files: `https://github.com/<you>/<project>/releases/latest/download/manifest.json` always
gives the newest one. A `manifest.json` in the main branch of the project works too. Several plugins? Put them in the same list, one after the other.

`SHA256SUMS.txt`, in the releases of this project, is for people who download a file and want to check it themselves. The server does not read
it: for a plugin, only the `sha256` of the `manifest.json` counts.

In this project, `deploy/build-plugins.sh <address>` builds every plugin and their list, `dist/manifest.json`. They come out in the same
[releases](../../../releases/latest) as the server and the apps, and every server knows that repository from the start.

## Add a plugin made by somebody else

<img src="images/admin-catalog.webp" alt="The Catalog, with the field to add plugins by link">

**1.** In **Administration › Plugins › Catalog**, paste a link in *Add by link*, and press **Add**. Any of these:

| Link | What happens |
|---|---|
| `https://…/manifest.json` | the repository is added, and its plugins show up right below |
| `https://github.com/somebody/their-plugin` | the same: the server looks for a `manifest.json` in the latest release, then in the main branch |
| `https://…/their-plugin-1.0.0.zip` | the plugin is installed at once, without its repository: add that one too, to get the updates |

**2.** Press **Install** on the card of the plugin, then **Restart** the server.

**3.** When its author publishes a newer version, the card of the plugin has an **Update** button. The server remembers the lists for an hour;
**Check for updates** reads them right away. It takes the updates of a plugin only from the repository that it came from. The repositories that you added are in the tab **Repositories**, where you
can take one away.

A plugin runs inside the server, with all its rights: add only those of people that you trust. The SHA-256 proves that the zip is the one that its
author put in the list, not that the author means well.

Before you add one, you can see whether it is well made, with the tool of the blank plugin:

```sh
dotnet run --file make.cs check https://github.com/somebody/their-plugin
```

## It does not show up, or it is refused

| What you see | Why | What to do |
|---|---|---|
| The new zip is in the release, and the server still offers the old version | the `manifest.json` is the old one. The server reads only that | publish the `manifest.json` of the same pack too |
| It is up to date in the release, and the server does not see it yet | it remembers the list for an hour | **Check for updates** |
| *Wrong checksum: download refused.* | the zip is not the one of the `sha256` | publish the zip and the `manifest.json` of the same pack |
| *Nothing at this address (404)* | the release is a draft or a pre-release, the project is private, or the file has another name | publish the release, and call the file `manifest.json` |
| *What is at this address is not a list of plugins.* | the link is a page about the file, or the list does not start with `[` | take the address of the file itself |
| *Version not found in the repository.* | `sourceUrl` or `version` is missing | fill them in |
| *This plugin needs a newer version of Athenaeum Server.* | its `targetAbi` is above your server | update the server |
| *This repository is made for another server* | every `targetAbi` is 10 or more: another program uses the same kind of list | its plugins do not run here |
| Two cards for one plugin, or an update that makes a second one | the `guid` changed between two versions | keep the same id for life |
| Installed, but nothing happens | the server was not restarted, or the plugin stopped on an error | restart, then look for its name in the log |

## Good manners

- **Rights.** `IShelfHost` only shows what an account may open. `ILibraryHost` shows everything. Check `AllowedLibraries(userId)`, and `HostBook.Adult`, before you show a book to
  somebody. The example does both.
- **Titles are text.** Put them in the page with `textContent`, never with `innerHTML`.
- **Addresses.** Keep to `/api/plugins/<your name>/`.
- **Files.** Never change or delete a file in a library.
- **Trust.** A plugin runs inside the server, with all its rights. Install only those whose author you trust, and say plainly
  what yours sends over the Internet.
