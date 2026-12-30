# Blank Plugin

A plugin for [Athenaeum Server](https://github.com/Synthmania89/Athenaeum-server) with every function there is, all of them blank.
It builds and runs as it is. Fill in what you want, delete the rest.

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), and a server to try it on (4.1.0 or later). In a terminal, in this folder:

```sh
dotnet run --file make.cs name "Moon Phase" "Your name"             # once: its name, its id, its addresses
dotnet run --file make.cs pack                                      # dist/MoonPhase-1.0.0.zip
```

Then **Administration › Plugins › Install a .zip**, and restart the server. Your page is in the side menu: *It works.*

| File | What to fill in |
|---|---|
| `Plugin.cs` | its settings, its classes, its addresses |
| `web/blank-plugin.js` | what shows in the interface: covers, pages, buttons, menus, keys, the player, the reader |
| `web/blank-plugin.css` | your styles |
| `web/words/fr.json` | your words in French; one file for each language, `es.json`, `de.json`… |
| `Worker.cs` | work in the background, and what happens when somebody turns a page |
| `Source.cs` | a source of titles, texts, people and covers |
| `Themes.cs` | themes |
| `plugin.json` | its name, description and changelog |
| `BlankPlugin.csproj` | its version |
| `logo.webp` | its picture, a square of 320 by 320 (`.png` and `.jpg` work too). [The logo maker](https://github.com/Synthmania89/Athenaeum-server/blob/main/docs/maintaining.md#the-logo-maker) draws one like ours |

`Worker.cs`, `Source.cs` and `Themes.cs` are turned off: take away the `//` in front of them in `Plugin.cs`, in `ConfigureServices`.
A plugin without them? Delete the files.

## Give it to others

```sh
dotnet run --file make.cs pack https://github.com/you/moon-phase    # the zip, and manifest.json with its SHA-256
```

On GitHub, make a **release** with the tag `v1.0.0`, and drop in the zip, `manifest.json` and the picture that are in `dist`. Then:

```sh
dotnet run --file make.cs check https://github.com/you/moon-phase   # reads it as a server does, and says what is wrong
```

People paste `https://github.com/you/moon-phase` in **Administration › Plugins › Catalog › Add by link**.

**A new version**: raise `<Version>` in the `.csproj`, write what is new in `changelog`, `pack`, and make a new release with the new
tag. Always the zip **and** the `manifest.json` of the same pack: a server refuses a zip that is not the one of the list.

The whole guide: [Make your own plugin](https://github.com/Synthmania89/Athenaeum-server/blob/main/docs/plugins.md).
