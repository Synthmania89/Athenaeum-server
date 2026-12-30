# The server in detail

- [Files and folders](#files-and-folders)
- [Command line](#command-line)
- [Quiet installs](#quiet-installs)
- [Behind a reverse proxy](#behind-a-reverse-proxy)
- [Accounts and security](#accounts-and-security)
- [Mail](#mail)
- [The history of each person](#the-history-of-each-person)
- [Care of the library](#care-of-the-library)
- [The quay](#the-quay)
- [The Observatory and the tasks](#the-observatory-and-the-tasks)
- [Metadata sources](#metadata-sources)
- [Speed](#speed)
- [Deleting](#deleting)
- [Podcast subscriptions](#podcast-subscriptions)
- [Episodes of podcasts](#episodes-of-podcasts)
- [Music for the pages](#music-for-the-pages)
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

## Updating

Install the new version over the old one. The installer stops the server, replaces the program and starts it again. Libraries, accounts, places and settings are in the data folder, which
it does not touch.

A new version often has something to change in the **database**. The server does it by itself, at its first start:

1. **It makes a copy first**, in the folder `backups` of the data folder: `athenaeum-before-3.0.1-….db`. The last three are kept.
2. It brings the database to the new version. One hundred thousand books take a few seconds. Any older version will do: nothing has to be installed in between.
3. Whoever opens Athenaeum in the meantime sees a page that says what is going on, and the library opens by itself when it is ready. It is the same in the apps.

<img src="images/updating.webp" width="560" alt="Athenaeum is being updated: a safe copy of the database, the database goes to the new version, the last touches">

**If the update fails, the database is put back as it was** and the server stops, with the reason in `startup-error.txt`. Install the version from before to go on, and
[tell us](https://github.com/Synthmania89/athenaeum-server/issues).

**To go back to an older version** later on: stop the server, put the copy in the place of `athenaeum.db`, delete `athenaeum.db-wal` and `athenaeum.db-shm` if they are there, and install
that version. What was read since then is not in the copy.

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

The headers `X-Forwarded-For`, `-Proto` and `-Host` are believed when they come from the same machine or from a private network, which is
where a proxy usually is. When yours has a public address, name it in the settings file: `"TrustedProxies": ["203.0.113.7"]`, or
`Athenaeum__TrustedProxies__0=203.0.113.7` with Docker. Networks (`203.0.113.0/24`) and `*` for everybody work too.

Another website cannot show Athenaeum inside one of its pages. The website that signs your members in can, once its address is in the
settings.

To live under a path (`example.com/books`), set the Base URL `/books` in the installer or in the settings file.

A website that already has members can sign them in to Athenaeum without a second password:
[sign in from another website](single-sign-on.md). The same page explains how to sign in with Authentik, Keycloak and the like.

## Accounts and security

<img src="images/security.webp" alt="The accounts, with the security of one of them and a new password that the server suggests">

*Administration › Users* shows what happened to the accounts in the last ninety days: wrong passwords, locked accounts, devices that signed in,
passwords and rights that changed. Five wrong passwords lock an account for fifteen minutes. **Unlock** opens it at once, and **Password** gives a
new one to somebody who lost theirs. The password of a member of another website is changed on that website.

What people type is never kept: not the passwords, nor the names that do not exist, as a password sometimes ends up in the wrong box.

**What each person may do** is on their line: download, ask for books, send some, put them in their place, correct records and pictures, delete. An administrator may do everything. **What
they may see** is there too: their libraries, 18+ content, an **age limit**, and genres that stay hidden. A book that says no age can be shown or not. These limits hold everywhere: in the lists, in
the search, in the carousel, and in the other apps.

**Invite** makes a link: the person who opens it chooses a name and a password, and receives the rights that you set. It is good for a number of days and of people. Only a mark of the link is kept, so it
is shown once.

**Devices**: each sign-in is one, with its browser and the day it was last seen, in *My profile › My account* and on the line of the account. One of them can be signed out alone.

**API keys** (*Administration › API keys*) can only look, act as you do without the administration, or do everything; for some libraries, and until a date.

**The log of the changes** says who changed what in the administration, for a year. Never what somebody reads.

## Mail

*Administration › Settings › Mail*: the address of an SMTP server, its port, a name and a password, and the address that sends. **Send a trial** says whether it works. Without it, nothing is ever sent.

It serves for a **forgotten password**: a link that is good for one hour and works once, sent to the address that the person wrote in their profile. The page says the same thing whether the account
exists or not. The plugin [Links](../plugins/Athenaeum.Links) also uses it, to send books. Write the **public address of the site** in the same page: the links in the letters begin with it.

## The history of each person

The server keeps, for each person: the state of each book (to read, reading, paused, given up, finished) with its dates, their stars and their words, and the sittings: when, how long, from where to where, on
which kind of device. It is what *My reading* shows.

- **Nobody else reads it**, administrators included: no page and no route gives the history of somebody else. The Observatory has totals, without names or titles.
- **My profile › My reading › Reading journal**: a button stops it, another erases it for good, and it can be taken away as a file. Stopped, only the place in each book is kept.
- Passages and notes belong to the person too. *My reading › Passages* exports and imports them.

## Care of the library

*Administration › Care*:

| | |
|---|---|
| **State** | how complete the records are, on 100, what is missing, and the books that would gain the most. How the library grows, its formats, languages and years |
| **Doubles** | the same file, the same ISBN, the same book or title, and what they weigh. *Put the reading together* moves the places, notes, passages and lists of everybody to the one that you keep; the others stay on the disk |
| **Names** | people, genres, keywords and publishers: rename, put together, split, never take. What you decide is remembered for the next books |
| **Chapters** | audiobooks whose chapters are doubtful: none, too few, cut by the clock, numbers instead of names. Open one to move its chapters on the wave of the sound. The file is not changed |
| **My fields** | what you want to know about a book and nobody asks: lent to, shelf, signed. They are on its page, in the table, in the filters and in the export |
| **Files** | files that are gone or damaged, pictures that serve no more. And, **once you allow them**, two tools: rename the files after a pattern, and write the records inside EPUB, CBZ and audio files |

The two tools that change files are off until an administrator turns them on. They show everything before they do it, they check each copy before the old one goes, and *What was done* undoes a whole batch.

## The quay

Books that arrive wait in the folder `quay` of the data folder: dropped on the page (*Administration › The quay*, or **Add books** in the menu for those who may), sent by somebody, or copied into that folder.
For each one the server says what it is, whether you have it already, and where it will go. Correct what is wrong, and **Put away**: the file is copied into the library, checked, then taken off the quay. **Refuse** erases it from the quay only.

## The Observatory and the tasks

*Administration › Observatory* counts, for each hour: the requests, what was sent in pages, sound, whole books and covers, the time to answer, the errors, how many people came and for how many minutes they read or
listened, by kind of app, and the refusals. On 24 hours, a week, a month or a year. The counts are kept for four hundred days, and have neither names, nor titles, nor addresses. The country is only known behind Cloudflare, which gives it.

*Tasks* shows what runs in the background: reading the folders, looking for records, people and ratings, making banners, podcasts, writing next to the books. Each one can wait, start now, or try again what failed. All of them step aside
for somebody who reads.

**A photo of a page of paper** is read in the browser of the person, never by the server. The first time, the server fetches the letters of that language (*Tesseract*, 1 to 4 MB) from GitHub and keeps them.
Without Internet, a sentence can be typed instead.

## Metadata sources

Each library has a main source and fallbacks. What you change by hand [stays yours](#what-you-change-by-hand).

The main source is asked first. If its answer has no summary, no genres, no rating or no picture, the next ones are asked for
what is missing, until the page is complete. A book that one source knows by its ISBN is asked for by that ISBN at the others,
so that they all speak of the same one. *Administration › Metadata › Fill in with the fallback sources* turns this off.

| For | Sources |
|---|---|
| Manga | MangaDex, AniList, MangaUpdates, MyAnimeList, Kitsu, MangaBaka, Bangumi, Wikidata |
| Comics | ComicVine (key), Metron (account), Grand Comics Database, Wikidata |
| Books | Open Library, Google Books (key), Hardcover (token), Inventaire, Wikidata, BookBrainz, Apple Books, Project Gutenberg, Internet Archive, ISBNdb (key), FantLab, TheBookDB (key) |
| Audiobooks | AudioSilo, AudiobookDB (key), Open Library, Google Books (key), Hardcover (token), Apple Books, LibriVox, MusicBrainz, BookBrainz, Inventaire, Wikidata, Internet Archive, FantLab, Audible (10 regions), Audnexus, Libex |
| Podcasts | Apple Podcasts, Podcast Index (key), Taddy (key), Listen Notes (key), Podchaser (key), fyyd, RSS; for the pictures of episodes, the site of the show and YouTube (free key, optional) |
| Pictures only | Wikimedia Commons, [Athenaeum Community](../artwork/README.md), TVmaze, TMDB (key), fanart.tv (key), Openverse, Penguin Random House, RanobeDB, Deezer |

**Wikidata** knows few summaries and many numbers: it gives a book its ids at Goodreads, LibraryThing, Open Library, Babelio, the BnF and
others, and tells which film or series was made from it.

**⋮ › Identify** asks all of them, or the one you choose, in the language of the library or in another one. What you take in another language keeps
its title and its summary: both are locked. Audible is then asked in the shop of that language (French, English, German, Spanish, Italian, Japanese or
Portuguese), and so is Apple.

Any source that speaks the "custom metadata provider" format works too. Keys go in **Administration › Metadata**, each
with a **Test** button.

What is already next to your files comes first: `ComicInfo.xml`, the OPF of an EPUB or next to it, `metadata.json`, audio
tags, chapters of an M4B.

### Banners

A series without a banner is looked for in the sources of its library, then at Kitsu for a manga, and for a book among the films and
series made from it (TVmaze, and TMDB and fanart.tv with a free key), and in the pictures made by the community. When there is none, a stained-glass window is drawn in the colours of its cover, more or less blurred.
A real banner takes its place as soon as one is found, and what you choose yourself (**⋮ › Images**) is never replaced. This
is done slowly, in the background; **Administration › Metadata › Banners** shows where it is, and turns off either part.

What the server draws is the window of glass, or **Cinema**: the cover out of focus in a dark room. It is always marked as drawn by Athenaeum.

### Ratings

A source often knows a book well and has no opinion of it. So whatever has no rating is looked for again, slowly, in the background, and first when
somebody opens its page:

| For | Ratings from |
|---|---|
| Manga | MangaDex, AniList, MyAnimeList, Kitsu and the others of the library |
| Books, audiobooks | Open Library or Apple Books, whichever has more votes; Hardcover, Google Books and Audible when you use them |
| Comics | the readers of its volumes at Apple Books or Open Library |
| Podcasts | Podchaser with its free key, or else the average of the last reviews written on Apple Podcasts |
| Episodes of podcasts | Podchaser with its free key |

Fewer than five votes are not a rating (three, for an episode). Only sources that a library of yours uses are asked, in the language of the book. A series of books has the
average of its books. What was not found is looked for again after a month. **Administration › Metadata › Authors and works › Ratings** shows how many
are left, looks again now, or turns it off. A rating that you write yourself (**⋮ › Edit metadata**) stays, like every other field.

**The key of Podchaser**: make an account at podchaser.com, open [its API settings](https://www.podchaser.com/profile/settings/api), and copy the key and the
secret into **Administration › Metadata › Sources › Podchaser**. It does not have to be in an order. The podcasts are asked for again about a minute
later, then once a month. A hundred episodes cost about 400 points, and a free account has 25,000 each month (December 2026). When few are left, only
the shows are asked for.

### The kinds of pictures

| Kind | Where |
|---|---|
| Cover, audiobook cover | on the shelves |
| Backdrop (16:9) | behind the page and in the carousel |
| Banner (very wide) | instead of the backdrop on a large wide screen |
| Poster (tall) | instead of the backdrop on a phone |
| Portrait | authors, artists, narrators, hosts and guests |

**⋮ › Images** has two sides. **Online** asks the sources: all of them, or the one you click on. It begins with the title and the author of the book,
and with its numbers at the sources; type other words, click on a volume of the series or on a genre, or choose a language. Each picture has its size,
its author and its licence when the source says so. A source that does not answer has a small sign, and holds nobody up. **In the books** takes a picture from
your own files: the cover of any volume, a page of a comic or a PDF, or a picture inside an EPUB, whole or only a part of it (the front of an
unfolded jacket, one panel as a backdrop). In the reader, an administrator finds the same under the settings: *Use this page as a picture*. The
files of the books are never changed.

*Administration › Metadata › Rights and pictures › Picture sources by library type* is about what the server does **by itself**. On *Automatic*, the cover
comes from the source that gave the entry. With *My choice*, only the sources of your list are asked, in your order: by the numbers of the book there or
its ISBN, or by its title and author when there is no doubt. Openverse, Wikimedia Commons and RanobeDB find
pictures by words alone, so you have to look: they are in the window, and not in this list.
A library of books, comics or manga never takes the square cover of an audiobook.

You can also send your own picture. People who make pictures can [give them to every server](../artwork/README.md).

### Books, works and people

The same book can be on the shelves as a text, as a recording, and in another language. Athenaeum puts them together as one **work**: by
their numbers at the sources and their ISBN first, then by title and author. From there come *The same book, another way*, the series
of a book with the place of each volume, and the list of known editions, which is asked for only when somebody opens it.

Each author, artist, narrator, host and guest has a page, with a portrait and a biography when Wikidata, Wikipedia or Open Library know them. A
name is not enough: one of the books that you have must be theirs, or the notes of the episode must say the same of them. When it is wrong, or when
nobody was found, **⋮ › Identify** on that page shows the people of that name, to choose from.

**⋮ › Authors and artists**, on the page of a book, says who made it. Type a name, or choose it in the list. What is written there is locked: no source
changes it any more. On a comic, the authors of the series count for all its volumes; those of one volume are written on the page of that volume.

### The name of a book

A book is called by its **saga**, its **volume** and its **title**: *The Farseer Trilogy Volume.1 Assassin's Apprentice*. **Administration › Metadata ›
Behaviour** chooses which of the three is read first, second and third. Books that are alone in their folder are sorted by that name too, so the volumes
of a trilogy stand next to each other on the shelf.

- **⋮ › Edit metadata** begins with these three fields. The saga is chosen in the list of those that are on the server, or typed. Text and recordings
  share their sagas; comics and manga have theirs.
- **⋮ › Saga or trilogy**, on the page of a book or of a series, makes or changes one: tick its books in the order they are read, name it, and they
  are numbered. The number of each can be corrected. The list has the books of the folder and those by the same author; look for any other one above
  it. With Shift, everything between two books is ticked.
- The sources fill it in by themselves, and so do the `calibre:series` of an EPUB and the `series` of a `metadata.json`. A title that begins with its
  trilogy, *The Farseer Trilogy: Royal Assassin*, is taken apart.
- Without a saga, the name of the folder is used when its books are numbered. A comic or a manga is called by its series.

### The page of a saga

In a library of books or audiobooks, a folder that holds several books is a series, and has a page. When the books of one saga are **each in a folder of
their own**, or loose files, the saga gets that page itself: they are all on it, in their order, and it can be identified, have its own pictures and its
own text like any other. An audiobook library makes its own pages, apart from those of the books.

- It is made as soon as two of its books are here, whether the saga comes from a source, from the files, or from you.
- From a source, the name alone is not enough: the books must be in the same language, and have an author in common or stand in neighbouring folders. What you write
  is enough.
- In the folder of an author (*Jules Verne*, with all of his books), those of a saga have its page, and the others are books on their own.
- One folder with the files of several trilogies, all together, is one page with each trilogy in its place. When each trilogy has its folder, each has its
  page, and the folder above them is a [collection](folders.md#what-the-folders-mean).
- The sagas that the server made, those of your folders and those that you make are one and the same: add a book to any of them, rename it, change its type.
- **Two pages for one saga?** **⋮ › Join with another page** puts the books of one on the other. *Go back*, in **Administration › Libraries › Folders**, parts them.
- Take a book out of its saga, and it goes back to the page of its folder. No file is moved.
- To have one page for each folder instead: **Administration › Libraries › Edit › One page for each saga**.

### What you change by hand

The first change by hand makes a book or a series **customized**: a word next to its title says so to administrators. So does choosing which book it is in
**Identify**, or choosing a picture.

| On a customized entry | |
|---|---|
| Scans, *Search after every scan*, *Replace all* of a library | change nothing that is written, nor its numbers at the sources, its saga, its volume or its pictures. A blank may be filled, unless you emptied it |
| **Identify**, **Replace all** on its own page | do what you ask. Fields with a closed padlock stay |
| **Reset…** | forgets the whole entry, or only the fields that you tick, reads the file again and, if you wish, looks for it again. For a series, its books too. Reading progress is kept |
| The switch *Customized entry* in **Edit metadata** | turned off, the entry follows the sources again, but for the closed padlocks |

A file that is **renamed or moved** is recognized by its size and its date, and keeps its page and its readers. A folder with a new name is still the same
series. A volume that is replaced by another copy, in the same folder with the same number, is still that volume.

### When an entry is wrong

- **⋮ › Identify and compare** puts what a source says next to what you have, field by field. Take all of it, only what is missing, or tick. What you wrote by
  hand is not ticked for you.
- **Somebody does not belong there?** Point at their face, on the page of a series, a book or a collection, and click the **×**. The window says how many books carry the name before anything is done: only
  this page, or the page and its books, all at once. It can also put another name in its place. Their own page, their other books and the files are not touched.
- **⋮ › Reset…** forgets everything, or only some fields: the summary, the covers, the saga.
- **Administration › Libraries › Entries** goes through a library: entries that no source knew, those that look wrong, those without an author or a cover, and
  those that you corrected. Tick several and reset fields, look for them again, or change a name on all of them. What concerns the whole library shows first how much
  it will change, and asks you to write its name.

None of this moves, renames or deletes a file, and nobody loses their place in a book.

### Sagas and trilogies

A folder with several books is a series, and a series has a page of its own. **⋮ › Identify** on that page looks for *the series or saga*: its summary,
its authors, its poster and the order of its books. The books keep their own pages. The same window can look for *one book* instead, for a folder that
holds a single novel in several files.

Inventaire, Wikidata, Hardcover (with its key) and Audible know series. A new server does not ask Audible until you add it to an order, and it is often
the only one that knows a very large saga, such as *Realm of the Elderlings*. When no source has a text for the whole, the page shows that of the first
volume.

A scan does the same by itself for a series that nobody has identified, when the name and the author agree and at least one of its books is in the list.

**Administration › Metadata › Authors and works** also lists the books that you hold twice. Two readings of the same book are not a double.

### Terms and licences

Every source has its terms. Each card in **Administration › Metadata** says what they were when we read them, in December 2026, with a link. This
is a help, not legal advice.

- **Use and rights** has two questions. *Who is this server for?* For a business, only the sources that allow it are asked: AudioSilo, BookBrainz,
  Open Library, Wikidata, Wikimedia Commons, Inventaire, LibriVox, TVmaze and Openverse. *Which pictures?* All of them, or only those under a free
  licence (public domain, CC0, CC BY, CC BY-SA).
- The source, the author and the licence of a picture are kept with it. **Sources and credits**, on the page of a book, shows them to everybody,
  and so does the **Sources** page of the menu.
- A new server starts without Audible and Audnexus: Amazon does not document that address, and its terms forbid automatic access without an
  agreement. Libex gives the same data, and TheBookDB states no terms at all, so both wait for you to choose them. A server that was there before
  version 2.2 keeps its order; **Suggested order** changes it.
- **AudiobookDB** gives facts under a personal key. Its licence covers neither covers nor summaries: they are taken only if you turn that on.

No paid source is needed, and no source is needed alone: when one is down, the next ones answer.

### What is kept

Answers of the sources are kept on the server, from an hour (Google) to a month, and the same question is not asked twice. A source that says to
slow down is left alone for as long as it asks. **Administration › Metadata › Authors and works** shows how many answers are kept, and erases them.
AudiobookDB does not allow a shared copy of its answers, so they are not kept.

## Speed

- **Pages** are drawn at the width of the screen, once, and kept in the cache; a page that is about the right size already is sent as it is. The
  two after it are prepared while it is being read. The cache has a limit: **Administration › Settings › Cache**.
- **An EPUB** is sent one chapter at a time. Only the books kept on a phone are downloaded whole.
- **Scans stand aside** while somebody reads. If the books are on a slow disk or a network share, leave *Files read in parallel* at 2 or
  lower it to 1.
- When a page takes more than 3 seconds to read from the disk, the log says so, with the file. If the log says nothing, look at the network
  between the server and the browser.

## How a library is shown

Books and audiobooks are shown **by author**, with their face, comics and manga **by series**. Each author has a shelf: trilogies first, then sagas, series and the books on
their own. An empty part is not shown. The buttons at the top of the page change the way: authors, artists, studios, collections, series, or the grid. Everybody's
choice is their own, and is kept.

**Layout**, at the top of the page or in **Administration › Libraries**, is for administrators, one library at a time, with a preview:

- how it opens, in which order, and one, two or three rows on each shelf;
- the order of the parts, by drag and drop or with the arrow keys, and the parts to leave out;
- what is at the top of the page: *Resume*, *Recently added*, *Latest releases*;
- the blurred picture behind the page.

The small button next to the name of an author, a studio or a collection gives them **shelves of their own**. *Like the others* takes that back.

**A small note** appears next to a cover when the mouse stays on it for a second, when the keyboard is on it, or when a finger keeps it pressed: who wrote it, how it begins, where you are in it, and a button to open it.
Each account can turn this off in **My profile › Cards**, where the size of the covers is. The number of columns follows that size and the width of the screen.

A library of manga can say what it holds, in **Edit**: *Manga*, read from right to left, *Manhwa*, read downwards, or *Hentai*, only for accounts that may see 18+ content.

**Icon, kind and more**, in **Edit**: the icon in the menus, *Magazines* for a library of issues, by date, the formats that are taken, files and folders to leave out (`*.sample.*`, `Drafts`), the hour of the daily scan,
and from what per cent a book counts as begun and as finished.

**The display button**, at the top right of a library, is for each person: shelves, grid, list or table, the size of the covers, what is written under them, their density, and one card for all the forms of a book or one for each.

## Scans

The dashboard shows which library is being read, how far it is, and which ones wait. **Scan everything** goes through all of them, one after the other. A scan of one
library can start from **Administration › Libraries**, or from its line in the dashboard.

## The home page

**New releases** goes by the date on which a volume or an episode came out, **Recently added** by the day on which its file arrived. When a whole library
arrives on one day, that day follows the dates of release. The dates come from the feed of a podcast, from `ComicInfo.xml` (year, month and day), from
the EPUB and from the sources. A book that only has a year counts as the middle of it, and one that has no date comes last.
Volumes of a manga whose files say nothing have the year in which their series began.

The carousel shows a volume or an episode with its own title and text when it is the news, and the page of the series when all of it is new. It takes from
each library in turn what came out in the last twelve months, then the newest of the rest. Everybody chooses what it shows in **My profile**, and an
administrator what new accounts see, and the libraries it may take from, in **Administration › Settings**.

## Deleting

**⋮ › Delete**, on the page of a book, of an episode or of a whole series, erases it from the server **with its files**. It is there for administrators
only, and there is no recycle bin. The window shows first what will go: how many files, their size and where they are. Pictures, `.info` and `.nfo` files,
playlists and the like go with the book. Anything else in the folder is named and stays, unless you ask for it to go too. Folders that are empty
afterwards go; those of the library never do. A podcast that is deleted is unsubscribed from, unless you say otherwise.

## Podcast subscriptions

In a library of podcasts, **Subscribe to a podcast**: search by name, or paste the address of an RSS feed. An OPML file from
another app brings all its subscriptions at once. For each show, choose:

- **what to download**: new episodes as they come out (and the last few that are out already), every episode, or nothing by
  itself, so that you pick them on its page;
- **what to keep on the server**: everything, or the most recent ones. Older files are deleted, except those that somebody is
  listening to. Files that Athenaeum did not download are never touched.

**Add episodes**, on the page of the show, opens everything that the podcast has ever made: search for a guest, a subject or a number, tick what you
want, and download it all at once. What is in the library already says so.

**A show that came another way** goes on with a subscription: **Link to a subscription**, on its page, looks for its feed by its name. The episodes that
are in its folder are recognized, by title, number, day and length, and are not downloaded twice; the next ones arrive in the same folder. When the
server follows that podcast already, in a folder of its own, the two become one.

**Unsubscribe** is on the page of the show, in its ⋮ menu and in the settings of the subscription. The episodes stay, or go too if you ask. **Settings ›
Choose another** makes the subscription follow another feed: the show has moved, or you had taken a copy of it for the real one. What was downloaded is
found again in the new feed.

The episodes go in the folder of the library, one folder for each show, so this library's folder must be writable by the server.
Feeds are read every 2 hours; change it in **Administration › Settings**. With Docker, do not mount that folder with `:ro`.

## Listening to a podcast

The episode that is playing stands out in the list of its show, and is at the top of its page. In the player:

- **After this episode**: go on with the next one, or stop. The next one is the newer or the older one, as you like. It is a choice of each person.
- **Episodes** opens those of the show, without leaving the page. One that you had begun asks whether to *resume* or to *start over*.

## Episodes of podcasts

A show that was identified, or subscribed to, has a feed, and the feed has a page for each episode: title, notes, date and often a picture. A file is
tied to its episode by its number, its title, its date and its length. When it does not find it, **⋮ › Identify** on the episode searches the feed and
Apple Podcasts, by title, number or guest. [Podcast Index](https://podcastindex.org) keeps episodes that some feeds have dropped: its key is free,
in **Administration › Metadata**.

**Pictures.** Some feeds have one for each episode, others only that of the show. Athenaeum looks in this order, and stops at the first that has it:

1. the feed: the tags of Apple, of Podcasting 2.0 and of Yahoo (`itunes:image`, `podcast:image`, `media:thumbnail`), then a picture in the notes;
2. **the site of the show**, that the feed names: the list of its pages (the sitemap), its own news feeds, and the picture each page gives to whoever
   shares it. What `robots.txt` closes stays closed;
3. **the channel of the show on YouTube**, for podcasts that are filmed. Without a key, the last fifteen videos are known, and those that the notes lead
   to. With one, the whole channel. The key is free: at [console.cloud.google.com](https://console.cloud.google.com/apis/library/youtube.googleapis.com),
   enable *YouTube Data API v3*, make an API key, and paste it into **Administration › Metadata › Sources › YouTube**;
4. the directories: Podchaser, Podcast Index, Taddy, Listen Notes and Apple Podcasts, for the episodes of the library.

The site and the channel are found by themselves. When they are not, write them in **⋮ › External ids** of the show. An episode without a picture is
looked for again: often in its first days, then once a month.

Guests come from the feed when it names them. Otherwise they are read in the title and in the notes, for shows that receive people.

## Music for the pages

A series, a show or a book can have its music, which plays softly when its page opens. Put a `theme.mp3` in its folder and scan, or use **⋮ › Add a
theme song**: that one is kept by the server, in the folder `themes` of its data, and your own folders are not changed. The speaker button on the
page mutes it for that account, and **My profile › Page music** has the volume.

## Where the code is

| Folder | |
|---|---|
| `src/AthenaeumServer` | the server: API, scanner, pictures, readers, metadata, plugins (.NET 10, SQLite) |
| `src/Athenaeum.Plugins` | what a plugin can use |
| `web` | the interface (React 19, Vite, TanStack, Tailwind), built into the server's `wwwroot` |
| `apps` | Android (Kotlin), Windows and Linux (Tauri), and the plugin for KOReader (Lua) |
| `plugins` | Enhanced, Collections, Requests, Journal, Atlas, Kobo, Links, Import, Companion, Discord, Seasons, and Book of the Day, the example |
| `templates` | the blank plugin, to start your own from |
| `deploy` | installers: NSIS and MSI for Windows, `.run` and `.deb` for Linux |

The owl and the letters are drawn by `deploy/tools/logo` : one picture per theme, in `web/public/logo`. The owls that people pick as their picture come from `avatars.js`
in the same folder, and go to `web/public/avatars`.

## Building

```sh
cd web && npm ci && npm run build && cd ..
dotnet run --project src/AthenaeumServer          # http://localhost:8100

deploy/build-installers.sh                        # every installer, into dist/ (Linux: nsis, msitools, wixl, python3)
deploy/build-plugins.sh                           # the plugins' zips and the blank plugin, into dist/
dotnet run --file deploy/publish.cs               # a new version number, a plugin alone, SHA256SUMS.txt: see maintaining.md
apps/desktop/build.sh                             # the Windows and Linux apps
```

A change to a database entity needs a migration: `dotnet ef migrations add <Name> -o Data/Migrations` in
`src/AthenaeumServer`.
