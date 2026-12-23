# The server in detail

- [Files and folders](#files-and-folders)
- [Command line](#command-line)
- [Quiet installs](#quiet-installs)
- [Behind a reverse proxy](#behind-a-reverse-proxy)
- [Metadata sources](#metadata-sources)
- [Speed](#speed)
- [Podcast subscriptions](#podcast-subscriptions)
- [Where the code is](#where-the-code-is)
- [Building](#building)

## Files and folders

The port, the Base URL and the folders are written in one small file, apart from the program. Updates and uninstalls keep it.

| | Windows | Linux |
|---|---|---|
| Program | `C:\Program Files\Athenaeum Server` | `/opt/athenaeum` |
| Settings file | `C:\ProgramData\Athenaeum Server\athenaeum.json` | `/etc/athenaeum/athenaeum.json` |
| Setup log | `setup.log` and `startup-error.txt` next to it | `journalctl -u athenaeum` |

Another place: `--config <file>`, or the variable `ATHENAEUM_CONFIG`. An `athenaeum.json` next to the program makes it
portable.

The **data folder** holds the database, the covers, the plugins and the logs. It can be changed in **Administration ›
Settings › Server folders**, with separate folders for the metadata and the cache; the files are moved at the next start.
Choosing a folder that already holds an Athenaeum database takes it back as it is, with its libraries, accounts, settings
and plugins. Nothing is ever overwritten: a database that has to make room is put aside in `backup-…`.

## Command line

The installers call the program itself. So can you (`AthenaeumServer.exe` on Windows, `athenaeum` on Linux):

```
setup [--data-dir D] [--port N] [--base-url /x] [--metadata-dir D] [--cache-dir D]
      [--service install|skip] [--firewall localsubnet|any|off|keep] [--start]
uninstall [--purge]
config path | get port|url|DataDir|<key> | inspect <folder>
open
```

## Quiet installs

```
AthenaeumServer-<version>-win-x64-setup.exe /S /DATADIR=D:\Athenaeum /PORT=8100 /BASEURL=/books
msiexec /i AthenaeumServer-<version>-win-x64-en.msi /qn DATADIR=D:\Athenaeum PORT=8100      # or -fr, -es, -it, -pt, -de, -ru, -ja, -ar
sudo bash athenaeum-server-<version>-linux-x64.run --help
```

With the `.exe`, `/NOTRAY` leaves out the owl next to the clock.

## Behind a reverse proxy

Send everything to port 8100 and let large requests and long answers through. With [Caddy](https://caddyserver.com), https
included:

```
books.example.com {
    reverse_proxy 192.168.0.10:8100
}
```

With nginx:

```nginx
location / {
    proxy_pass http://192.168.0.10:8100;
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $scheme;
    proxy_buffering off;
    client_max_body_size 0;
}
```

With IIS: Application Request Routing and URL Rewrite, one rule that rewrites `(.*)` to `http://192.168.0.10:8100/{R:1}`.

To live under a path (`example.com/books`), set the Base URL `/books` in the installer or in the settings file.

A website that already has members can sign them in to Athenaeum without a second password:
[sign in from another website](single-sign-on.md).

## Metadata sources

Each library has a main source and fallbacks. Fields that you edit by hand are locked and stay yours.

The main source is asked first. If its answer has no summary, no genres, no rating or no picture, the next ones are asked for
what is missing, until the page is complete. A book that one source knows by its ISBN is asked for by that ISBN at the others,
so that they all speak of the same one. *Administration › Metadata › Fill in with the fallback sources* turns this off.

| For | Sources |
|---|---|
| Manga | MangaDex, AniList, MangaUpdates, MyAnimeList, Kitsu, MangaBaka, Bangumi, Wikidata |
| Comics | ComicVine (key), Metron (account), Grand Comics Database, Wikidata |
| Books | Google Books (key), Open Library, Hardcover (token), ISBNdb (key), FantLab, Inventaire, Wikidata |
| Audiobooks | Audible (10 regions), Audnexus, Apple Books, Hardcover, FantLab, AudioSilo, MusicBrainz, LibriVox, Wikidata |
| Podcasts | Apple Podcasts, Podcast Index (key), Taddy (key), Listen Notes (key), Podchaser (key), fyyd, RSS |
| Banners only | TVmaze, TMDB (key) |

**Wikidata** knows few summaries and many numbers: it gives a book its ids at Goodreads, LibraryThing, Open Library, Babelio, the BnF and
others, and tells which film or series was made from it.

Any source that speaks the "custom metadata provider" format works too. Keys go in **Administration › Metadata**, each
with a **Test** button.

What is already next to your files comes first: `ComicInfo.xml`, the OPF of an EPUB or next to it, `metadata.json`, audio
tags, chapters of an M4B.

### Banners

A series without a banner is looked for in the sources of its library, then at Kitsu for a manga, and for a book among the films and
series made from it (TVmaze, and TMDB with a free key). When there is none, a stained-glass window is drawn in the colours of its cover, more or less blurred.
A real banner takes its place as soon as one is found, and what you choose yourself (**⋮ › Images**) is never replaced. This
is done slowly, in the background; **Administration › Metadata › Banners** shows where it is, and turns off either part.

## Speed

- **Pages** are drawn at the width of the screen, once, and kept in the cache; a page that is about the right size already is sent as it is. The
  two after it are prepared while it is being read. The cache has a limit: **Administration › Settings › Cache**.
- **An EPUB** is sent one chapter at a time. Only the books kept on a phone are downloaded whole.
- **Scans stand aside** while somebody reads. If the books are on a slow disk or a network share, leave *Files read in parallel* at 2 or
  lower it to 1.
- When a page takes more than 3 seconds to read from the disk, the log says so, with the file. If the log says nothing, look at the network
  between the server and the browser.

## Podcast subscriptions

In a library of podcasts, **Subscribe to a podcast**: search by name, or paste the address of an RSS feed. An OPML file from
another app brings all its subscriptions at once. For each show, choose:

- **what to download**: new episodes as they come out (and the last few that are out already), every episode, or nothing by
  itself, so that you pick them on its page;
- **what to keep on the server**: everything, or the most recent ones. Older files are deleted, except those that somebody is
  listening to. Files that Athenaeum did not download are never touched.

The episodes go in the folder of the library, one folder for each show, so this library's folder must be writable by the server.
Feeds are read every 2 hours; change it in **Administration › Settings**. With Docker, do not mount that folder with `:ro`.

## Where the code is

| Folder | |
|---|---|
| `src/AthenaeumServer` | the server: API, scanner, pictures, readers, metadata, plugins (.NET 10, SQLite) |
| `src/Athenaeum.Plugins` | what a plugin can use |
| `web` | the interface (React 19, Vite, TanStack, Tailwind), built into the server's `wwwroot` |
| `apps` | Android (Kotlin), Windows and Linux (Tauri) |
| `plugins` | Enhanced, Requests, Discord, and Book of the Day, the example |
| `deploy` | installers: NSIS and MSI for Windows, `.run` and `.deb` for Linux |

The owl and the letters are drawn by `deploy/tools/logo` : one picture per theme, in `web/public/logo`. The owls that people pick as their picture come from `avatars.js`
in the same folder, and go to `web/public/avatars`.

## Building

```sh
cd web && npm ci && npm run build && cd ..
dotnet run --project src/AthenaeumServer          # http://localhost:8100

deploy/build-installers.sh                        # every installer, into dist/ (Linux: nsis, msitools, wixl, python3)
deploy/build-plugins.sh                           # the plugins' zips, into dist/
apps/desktop/build.sh                             # the Windows and Linux apps
```

A change to a database entity needs a migration: `dotnet ef migrations add <Name> -o Data/Migrations` in
`src/AthenaeumServer`.
