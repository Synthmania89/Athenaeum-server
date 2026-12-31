<p align="center">
  <img src="docs/images/banner.webp" alt="Athenaeum. Your books, comics, manga, audiobooks and podcasts, on your own server.">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/server-Windows%20%7C%20Linux-7c3aed" alt="Server: Windows and Linux">
  <img src="https://img.shields.io/badge/apps-Android%20%7C%20Windows%20%7C%20Linux-0e7490" alt="Apps: Android, Windows and Linux">
  <img src="https://img.shields.io/badge/languages-9-c2410c" alt="In nine languages: English, French, Spanish, Italian, Portuguese, German, Russian, Japanese, Arabic">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-GPL--3.0-c8a84b" alt="Licence: GPL-3.0"></a>
</p>

<p align="center">
  <a href="#install-the-server"><b>Install</b></a> &nbsp;|&nbsp;
  <a href="#get-the-apps"><b>Apps</b></a> &nbsp;|&nbsp;
  <a href="#plugins"><b>Plugins</b></a> &nbsp;|&nbsp;
  <a href="#what-it-does"><b>What it does</b></a> &nbsp;|&nbsp;
  <a href="#how-it-works"><b>How it works</b></a> &nbsp;|&nbsp;
  <a href="#how-to-use-it"><b>How to use it</b></a>
</p>

<h2 align="center">Athenaeum has become the ultimate server for everything book</h2>

<p align="center">
  Books, comics, manga, manhwa, audiobooks and podcasts, in one library that you host yourself.<br>
  Athenaeum brings together what usually takes several servers, and does each part properly.<br>
  <b>It is one of the most complete book servers that you can run at home today.</b>
</p>

<p align="center"><img src="docs/images/rule.svg" width="100%" alt=""></p>

### Why choose Athenaeum

| &nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp; | Strength | What it gives you |
|:-:|:--|:--|
| <img src="docs/images/icons/library.svg" width="22" align="absmiddle" alt=""> | **One&nbsp;server&nbsp;for&nbsp;everything** | Six kinds of media, one address, one account for each person, one search. |
| <img src="docs/images/icons/headphones.svg" width="22" align="absmiddle" alt=""> | **Reading&nbsp;and&nbsp;listening,&nbsp;together** | Open a book with its audiobook underneath. The place where you stopped follows you to every device. |
| <img src="docs/images/icons/wand-sparkles.svg" width="22" align="absmiddle" alt=""> | **A&nbsp;library&nbsp;that&nbsp;organises&nbsp;itself** | Titles, covers, summaries, authors, genres and series are filled in for you, and what you correct by hand is never overwritten. |
| <img src="docs/images/icons/gauge.svg" width="22" align="absmiddle" alt=""> | **Fast,&nbsp;even&nbsp;from&nbsp;outside** | Pages are sized for your screen, cached and prepared ahead. An EPUB is sent one chapter at a time, and the texts of the interface in your language only. |
| <img src="docs/images/icons/shield-check.svg" width="22" align="absmiddle" alt=""> | **Serious&nbsp;about&nbsp;security** | Strong password hashing, automatic lockout, devices that can be signed out one by one, a log of what was changed, and alerts for the administrator. |
| <img src="docs/images/icons/users.svg" width="22" align="absmiddle" alt=""> | **Made&nbsp;to&nbsp;be&nbsp;shared** | Rights for each library and for each action, an age limit for children, invitations by link, separate access to 18+ content, and a live view of who is reading. |
| <img src="docs/images/icons/plane.svg" width="22" align="absmiddle" alt=""> | **Available&nbsp;offline** | The Android app and the browser keep books, comics and audiobooks on the device, and send your progress back later. |
| <img src="docs/images/icons/blocks.svg" width="22" align="absmiddle" alt=""> | **Yours&nbsp;to&nbsp;extend** | Themes, plugins, custom CSS and a documented API. |
| <img src="docs/images/icons/lock-open.svg" width="22" align="absmiddle" alt=""> | **Free&nbsp;and&nbsp;independent** | Open source, no subscription, no account elsewhere. Your files, your accounts and your progress stay on your machine. |

### Technical specifications

| &nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp; | Component | Details |
|:-:|:--|:--|
| <img src="docs/images/icons/book-open.svg" width="22" align="absmiddle" alt=""> | **Media** | Books, comics, manga, manhwa, audiobooks and podcasts |
| <img src="docs/images/icons/file-stack.svg" width="22" align="absmiddle" alt=""> | **File&nbsp;types** | **30**, among them EPUB, KEPUB, PDF, MOBI, AZW3, FB2, TXT, DjVu, CBZ, CBR, CB7, M4B, MP3, M4A, AAC, FLAC, OGG, OPUS and WAV |
| <img src="docs/images/icons/tags.svg" width="22" align="absmiddle" alt=""> | **Metadata** | **46 sources**, with a main one and fallbacks for each library. Reads ComicInfo.xml, OPF, metadata.json and audio tags |
| <img src="docs/images/icons/server.svg" width="22" align="absmiddle" alt=""> | **Server** | .NET 10, one process, one port, SQLite built in. **No database to install** |
| <img src="docs/images/icons/monitor.svg" width="22" align="absmiddle" alt=""> | **Systems** | Windows 10, 11 and Server, Debian, Ubuntu, any Linux with systemd, Docker on **x64 and ARM64** |
| <img src="docs/images/icons/tablet-smartphone.svg" width="22" align="absmiddle" alt=""> | **Clients** | Any modern browser, where it can be installed and work offline, apps for Android (and Android Auto), Windows and Linux, Kobo and KOReader e-readers, and OPDS readers |
| <img src="docs/images/icons/braces.svg" width="22" align="absmiddle" alt=""> | **API** | REST, **more than 350 endpoints**, with API keys that can be limited to reading, to some libraries and to a date |
| <img src="docs/images/icons/puzzle.svg" width="22" align="absmiddle" alt=""> | **Extensions** | **12 official plugins**, a catalogue to install and update them, and your own in C# and JavaScript |
| <img src="docs/images/icons/key-round.svg" width="22" align="absmiddle" alt=""> | **Passwords** | Salted PBKDF2-SHA256, **600,000 iterations**. Lockout after five failed attempts |
| <img src="docs/images/icons/user-check.svg" width="22" align="absmiddle" alt=""> | **Accounts** | **90 days** of security history, sign-in with a code or a QR code, single sign-on with OpenID Connect |
| <img src="docs/images/icons/network.svg" width="22" align="absmiddle" alt=""> | **Network** | Works behind a reverse proxy with HTTPS, and under its own path |
| <img src="docs/images/icons/palette.svg" width="22" align="absmiddle" alt=""> | **Interface** | **110 themes** (15 built in, 95 with the Enhanced plugin), **9 languages**, right-to-left support |
| <img src="docs/images/icons/scale.svg" width="22" align="absmiddle" alt=""> | **Licence** | GPL-3.0 |

<p align="center">
  <b><a href="#install-the-server">Install the server</a></b> on Windows, Linux or Docker, or
  <b><a href="#get-the-apps">get the apps</a></b> for Android, Windows and Linux.
</p>

<p align="center"><img src="docs/images/rule.svg" width="100%" alt=""></p>

## In short

**Athenaeum is a home server for everything you read and listen to:** books, comics, manga, manhwa, audiobooks and podcasts. Point
it at your folders. It sorts them, finds covers and summaries, and gives everyone at home a beautiful library to open from a
browser, a phone or a computer. Read a comic on the couch, pick up the same page in bed, and let the audiobook carry on in
the kitchen.

It is free, it runs on your own machine, and it needs no account anywhere.

### Why it exists

This server was made because **nothing did the job we were looking for.**

For films and series, there are lovely home servers. For everything else, there is one tool for comics, another for audiobooks, a
third for podcasts. Each does its part well, and together they make several servers, with several addresses, several sets of
accounts and several looks.

We wanted one place, good to look at, open, and ours to change with themes and plugins, for everything that is read and listened
to. So we built it.

### From our shelf to yours

For a long while this was an internal project, and it was not good enough to release. It kept growing. Today it is stable,
complete, and frankly something we are proud of, so here it is: free, open, and yours to run.

<p align="center"><img src="docs/images/devices.webp" alt="Athenaeum on a computer and on two phones"></p>

## What it does

| | |
|---|---|
| **Read and listen** | [Books and comics](#read), [manga, manhwa and manhua](#manga-manhwa-and-manhua), [audiobooks](#listen), [podcasts](#podcasts), [both at the same time](#read-and-listen-at-the-same-time), [without a connection](#without-a-connection), [in your favourite reader](#in-your-favourite-reader), [your passages](#your-passages-and-your-notes), [your reading history](#your-reading-history), [maps and stars](#maps-of-the-worlds-you-read) |
| **Find and arrange** | [Search and filters](#find), [lists and a table](#as-airy-or-as-compact-as-you-like), [shelves by author, series or collection](#shelves-by-author-series-or-collection), [folders that are understood](#your-folders-say-what-belongs-together), [wrong entries put right](#when-an-entry-is-wrong), [a library kept tidy](#a-library-that-stays-tidy), [books that arrive](#the-quay-where-books-arrive), [the page of a book](#every-book-has-its-page), [trilogies and sagas](#every-trilogy-in-its-place), [collections](#collections-whatever-belongs-together), [covers](#the-cover-you-want-from-where-you-want), [banners](#a-banner-for-everything) |
| **Together** | [An account for each person](#share), [quick sign-in](#quick-sign-in-no-password-to-type), [who is here](#who-is-here), [a bell for what is new](#a-bell-for-what-is-new), [accounts that are looked after](#accounts-that-are-looked-after), [what each person may do](#what-each-person-may-do), [the life of the server](#the-observatory) |
| **Yours** | [Nine languages](#in-your-language), [110 themes, fonts and badges](#make-it-yours), [plugins](#plugins) |

### Read

<img src="docs/images/comic.webp" alt="The comic reader, with two pages side by side">

- **Comics, manga and manhwa** in CBZ, CBR, CB7, ZIP, PDF or plain folders of pictures. One page or two, or one long strip.
- **Books** in EPUB, right in the browser: size of the text, eight fonts (one of them for dyslexia) and your own, day and night colours, chapters, one page, two, or a text that scrolls.
- **MOBI, AZW3, FB2 and TXT** open like an EPUB. **PDF** as a real document: search it, choose its text, follow its table of contents, type its password once. **DjVu** for old scanned books.
- **Paper that is kind to the eyes**: twelve soft colours, each for the day, the evening and the night, or by the clock. See below.
- **Your place is kept**, down to the line, and follows you from one device to the next.
- **Quick, even from far away.** A book opens at your chapter without waiting for the rest of it, and a page comes at the size of
  your screen, the next ones ready behind it.
- **Look closely**: zoom with two fingers, or with Ctrl and the wheel, then drag the page in any direction. It stays sharp.
- **Right to left** for manga, and for books in Arabic and Hebrew.
- **Panel by panel** on a small screen: one press goes to the next drawing, in the order it is read. The files are not changed.
- **Fine layout**: justified text, hyphens, margins, the space between letters, words and paragraphs, and where you touch to turn the page, left hand included.
- **Search in the book**, and leaf through it without losing your place.
- **Read aloud**, by the voices of your device, a sentence at a time, with a timer.
- **You read it on paper too?** Take a photo of the page, and the book opens at the same place. The photo is read on your device, and is sent nowhere.
- **Further on another device?** It asks whether to go there, and does not move by itself.
- Even the sound of a page being turned, if you like it. It is real paper.

<img src="docs/images/papers.webp" alt="A book open on lavender paper with the settings of the page, and the same book on peach, mint, sky, linden, rose and lagoon, from pale to dark">

**Black on white tires the eyes.** Choose a paper, from ivory to lavender or mint, and its ink comes with it, softer or crisper as you like. Another ink, your own two colours, or
*Invert* for pale letters on a dark page: one tap each. It is measured, so that the text stays easy to read, and a PDF of a novel can be read on it too.

### Your passages and your notes

<img src="docs/images/passages.webp" alt="A chapter of Alice with three passages, in yellow, in pink and underlined in blue, and the panel that lists them with a note">

**Choose words in a book, and keep them**: in five colours, highlighted, underlined, wavy or struck out, with a note if you like.

- **All of them on one page**, *My reading › Passages*: by book, by colour, by date. Change several at once; what you throw away waits in a bin.
- **A panel in the reader** has the chapters with the time each one takes, your bookmarks, your passages and the search. On a phone it comes up from the bottom.
- **They are yours to take away**, as Markdown, CSV or JSON, and to bring back. The clippings of a Kindle can come in too.
- **On a page of a comic or a PDF**, a note or a bookmark. **In an audiobook**, a moment.
- With Enhanced, **a word gives its meaning**, a passage its translation, and the words that you keep come back to be learned.

### Manga, manhwa and manhua

<img src="docs/images/manga.webp" alt="A manga open on a computer, read from right to left, and a manhwa on a phone, read downwards in one long strip">

Three ways of drawing, three ways of reading. **Athenaeum tells them apart, and opens each one the right way:**

| | From | It opens |
|---|---|---|
| **Manga** | Japan | from **right to left**, one page or two side by side |
| **Manhwa** | Korea | **downwards**, in one strip without a gap, as wide as you like |
| **Manhua** | China | from **left to right**, or downwards when it is drawn as a strip |

- **It knows by itself**, from the source of the metadata, the genres, or the shape of the pages. For the odd one out, choose in the
  reader: for this series only, or for all of its kind. A whole library can have its own direction too.
- **Your place inside a strip**: a chapter can be fifty screens long. You come back to the panel where you stopped.
- **The next chapter** is at the end of the strip, one tap away.
- **All together or apart**: in one library, *Manga*, *Manhwa* and *Manhua* are one click from each other.
- **Summaries, covers and genres** from MangaDex, AniList, MyAnimeList, MangaUpdates, Kitsu, MangaBaka and Bangumi. And
  [Mihon](docs/other-apps.md#mihon) can read them too.

<img src="docs/images/manga-library.webp" alt="A library of manga, manhwa and manhua, with a button for each">

### Listen

<table><tr>
<td width="78%"><img src="docs/images/player.webp" alt="An audiobook playing, with its visualizer"><br><sub>On a computer</sub></td>
<td width="22%"><img src="docs/images/player-phone.webp" alt="The player of a phone, open on the chapters of an audiobook"><br><sub>On a phone</sub></td>
</tr></table>

- **Audiobooks** in M4B, MP3, M4A, FLAC, OGG and OPUS, one file or a folder of them.
- Chapters, speed, 30 second jumps, a volume that goes up to 150 %, and a player that stays while you look around. On a phone, the arrow opens it: every
  chapter is there, one tap away.
- A **visualizer** that moves with the voice, in the colours of your theme.
- **Up next**: a queue that you fill as you like. The speed goes from 0.5 to 4, to the hundredth, and is remembered for each series.
- **Chapters that say more**: a check on those that you have heard, the length of each, and the hour at which it will be over.
- **Fall asleep while listening**: at the end of the chapter, in two chapters, or after any time. The sound goes down first; shake the phone for a little more, and it goes back a few seconds the next day.
- **To a speaker or a TV**, with the cast button of your browser. **In the car**, with Android Auto and the Android app.
- **Wrong chapters?** Correct them on the wave of the sound, take their names from the book, and undo what you like. The file is not changed.

<img src="docs/images/chapters.webp" alt="The chapters of an audiobook: their beginnings in a list, and the wave of the sound around one of them, with buttons to move it">

### Podcasts

<img src="docs/images/podcast.webp" alt="The page of a podcast: the episode that is playing at the top, with what comes next, then the episodes in a list, and the hosts and guests on the side">

Podcasts are at home here, with a type of library of their own, not squeezed in among the audiobooks.

- **Subscribe**, and new episodes arrive by themselves. Search a show by its name, paste the address of its feed, or bring all
  your subscriptions from another app with an OPML file. For each show: every episode, the latest ones, or only those you pick,
  and how many to keep.
- **Add older episodes when you like**: search everything a show has made, by guest, subject or number, tick what you want and download it. What you
  already have says so.
- **Your own files too**: a folder of episodes is a show like any other, and can go on with a subscription. Its episodes are recognized and are not
  downloaded twice.
- **A page for each show**: cover, summary, genres, rating, hosts and guests. Below, **its episodes in a list**: the picture on the side, then the
  title, the day, the rating, what it is about and who speaks, with their faces. One button plays it, right there. A long show has a filter, by title,
  guest or subject, and thousands of episodes come as you go down.
- **A page for each episode**, with its own title, notes, date and picture, and **its guests**. They come from the feed of the show, then from
  Apple Podcasts and Podcast Index. **When a feed has no pictures**, they are found on the site of the show, or on its YouTube channel. Shows are recognized through these, Taddy, Listen Notes, fyyd, or the address of their RSS feed.
- **You see which one is playing**: it stands out in the list, and is at the top of the page with its time and what comes next.
- **The next episode begins by itself, or not**: *Continue* or *Stop*, in the player. Its menu has all the episodes of the show. One that you had begun asks whether to
  resume it or to start over.
- **The last episode in the carousel**: what is new on the home page is the episode itself, and not only the show.
- **The same player as audiobooks**: chapters, speed, sleep timer, your place in every episode, the visualizer, and the lock
  screen of your phone.
- With Enhanced, **skip the first seconds** of every episode, where the jingle and the ads live, and put bookmarks on the
  good parts.

<img src="docs/images/podcast-episodes.webp" alt="The menu of the episodes, open over the player: continue or stop after this one, and each episode with its date and what is left of it">

<table><tr>
<td width="73%"><img src="docs/images/episode.webp" alt="The page of one episode, with its picture, its notes, its host and its two guests"><br><sub>One episode has its own page</sub></td>
<td width="27%"><img src="docs/images/episodes-phone.webp" alt="The same list of episodes on a phone"><br><sub>The list, on a phone</sub></td>
</tr></table>

<table><tr>
<td width="76%"><img src="docs/images/find-episodes.webp" alt="All the episodes that a podcast has made: one is downloaded already, three are ticked, and a button downloads the three"><br><sub>Everything a show has made: tick what you want, what you have already says so</sub></td>
<td width="24%"><img src="docs/images/find-episodes-phone.webp" alt="The same window on a phone"><br><sub>And on a phone</sub></td>
</tr></table>

### Read and listen at the same time

<img src="docs/images/readlisten.webp" alt="Alice's Adventures in Wonderland, open as a book while its audiobook plays: the sentence that is being said is lit">

Link an audiobook to its book, once. **Resume with the book** then opens the text with the voice underneath. *Go to the
voice* brings the page to what is being read; *Listen from here* does the opposite. *Follow the voice* lights up the text and turns the page by itself: it is an
estimate, that you set by touching a sentence as the voice begins it.

### Without a connection

On Android, **Keep on this device** puts a comic, a book or an audiobook on the phone, or the next five of a series. On a plane, in
the metro or at the cabin, the app opens on what you kept. The page where you stopped is sent to the server when it is back.

**In a browser too**, when your server is on https: install Athenaeum from the menu of the browser, on a computer, a phone or an iPhone, and keep books on it in the same way.

### In your favourite reader

<img src="docs/images/other-apps.webp" alt="Other apps, in the profile, with the addresses for Mihon, for the readers that speak OPDS and for KOReader">

You are used to another app? Athenaeum opens its shelves to it, with your own name and password:

- **Mihon** reads your comics and manga, and marks the chapters as read here;
- **KOReader**, on an e-reader, downloads your books and opens them at the page where you stopped in the browser. Close it, and the
  browser knows where you are. With [our own plugin for it](docs/other-apps.md#with-our-plugin), your shelves, your passages, your reading time and your stars go both ways;
- **A Kobo e-reader**, as it is, with the [Kobo](plugins/Athenaeum.Kobo) plugin: the books you choose arrive by themselves, and the page and the passages come back;
- **Moon+ Reader, Librera, Panels** and every other **OPDS** app browse the library and download from it.

The addresses are in **My profile › Other apps**. [How to set up each one](docs/other-apps.md).

### Your reading history

<img src="docs/images/history.webp" alt="My reading: the books finished in December, with the stars they were given">

**What you have read, when, and how you liked it.** To read, reading, finished, paused, given up: each book has its state, its dates, your stars and a few words for yourself. Add
the books that you read before, and read one again: each time has its own line.

- **It is yours alone.** Nobody else sees it, not even an administrator. One button stops it, another erases it for good, and you can take it with you as a file.
- With the [Journal](plugins/Athenaeum.Journal), it becomes a year of small squares, figures, goals, badges, and the story of your year.
- With [Import](plugins/Athenaeum.Import), it begins with what you read elsewhere: Komga, Kavita, Audiobookshelf, Goodreads or The StoryGraph.

### Maps of the worlds you read

<img src="docs/images/atlas.webp" alt="Four views of the Atlas: a painted land whose mountains stand, with two travellers on their way; the real stars that science fiction has chosen; Treasure Island on its parchment; and the ready maps by kind">

With the [Atlas](plugins/Athenaeum.Atlas), the world of a series is **on its page**: a map in relief, painted, that you turn and fly over, down to the roofs; or a sky with its nebulae, its real stars and their
planets. It shows where you are in the story, and who is on the way.

- **38 maps wait for your books**: Oz, Camelot, Treasure Island, Arrakis among the stars, Roman Gaul, the Japan of the samurai, the Far West… The Atlas offers the one that goes with your books.
- **Make your own**: a continent, an archipelago, a corner of the real Earth, a dungeon, a galaxy. Draw a mountain with your finger, and see it stand up.
- **On the page of a collection too**, when a world has more than one series.
- **Your maps and your pictures live with your books**, in two folders, [`Maps` and `Arts`](docs/folders.md#maps-and-pictures-of-a-world). Drop a file there, and it is on the page.
- **In your language**: the ready maps, their places and their notes, in the nine languages, whoever added them.
- **Taken away as easily**: a map, one of its sheets, some pictures, with a bin that keeps them for 30 days.

A map also opens **next to the text, or next to the voice**. Put a map of your own, take the Earth, or let it draw an island. Places and
journeys appear as you read, and **what you have not reached yet stays in the mist**. For science fiction, the real stars around the Sun, in three dimensions, and yours among them.
And your whole library is a galaxy: a star for each book, that shines once it is read.

### Find

<img src="docs/images/library.webp" alt="A library of books as a grid, with badges on the covers, and above them the choice between authors, series, grid, list and table">

- **46 sources of covers, summaries and banners.** The open ones that people write together come first: Open Library, Wikidata,
  AudioSilo, BookBrainz, Inventaire, MusicBrainz, LibriVox, Project Gutenberg. Then Google Books, Hardcover, ComicVine, Metron,
  MangaDex, AniList, MyAnimeList, Apple Podcasts and others. A main source and fallbacks for each library, your own keys, and a
  button to test them. **You never need a paid one.**
- **Every book keeps its numbers**: ISBN, Goodreads, LibraryThing, Open Library, Audible, AniList and others, with a link to its page there.
- **What one source does not have, the next ones fill in**: the summary from here, the genres from there, the rating from a third.
- **Ratings for all of it**, podcasts included, looked for in the background.
- What you already have is respected: ComicInfo.xml, OPF, metadata.json, audio tags.
- **What was found stays with your books.** Information, numbers and chosen pictures are written in your folders, next to each book. Add them to another
  server, and everything is there at once. [How it works](docs/folders.md#what-athenaeum-writes-there)
- Search that forgives accents and word order, and finds people, collections and genres too. `Ctrl K` goes anywhere: a book, a page, a setting, or an action such as *dark theme*.
- **Filter on anything**: genre, author, language, year, length, rating, state, format, age, what is missing. What you want, and what you do not. Keep a filter as a collection that fills itself.
- **Explore**: every genre with its books, short ones for tonight, long ones for the winter.
- **In front of a shelf in a bookshop?** Point your phone at the barcode: *do I have it already?*

### Shelves, by author, series or collection

<img src="docs/images/shelves.webp" alt="A library of books by author: the portrait of Jane Austen beside her books, with how many of them were read, and Lewis Carroll below">

A library is not only a grid of covers. **Each author has a shelf, with their face**: trilogies, sagas, series and the books that stand alone, each in its part. Comics and manga
come by series, or by artist, studio or collection.

- **It moves the way you do**: arrows, wheel, finger or keyboard. The page behind takes the colours of what you look at, out of focus.
- **A series shows its volumes** behind the first one. **A book on its own opens at once**, with no page in between.
- **Everybody chooses their own way** to look at a library, the grid included.
- **Stay on a cover for a second, and a small note says what it is**: who wrote it, how it begins, where you are in it, and a button to read. On a phone, keep a finger on it.
- **Administrators set each library**: what comes first, one to three rows, which parts, in which order. An author can have shelves of their own. The preview shows it before it
  is kept.

<table><tr>
<td width="77%"><img src="docs/images/presentation.webp" alt="The window Layout: how the library opens, the rows on each shelf, and the parts to drag into order"><br><sub>How a library is shown, one choice at a time</sub></td>
<td width="23%"><img src="docs/images/shelves-phone.webp" alt="The same shelves on a phone"><br><sub>And on a phone</sub></td>
</tr></table>

<img src="docs/images/preview.webp" alt="A small note next to a cover: the name, the author, the year, the first words of the summary and a button to read">

### As airy or as compact as you like

<img src="docs/images/lists.webp" alt="The same library as a list, with the progress of each book, and as a table whose cells can be corrected">

Shelves, a grid, **a list** with one line for each book, or **a table** whose columns you choose and whose cells you correct. One button at the top of each page changes the size of
the covers, what is written under them, and how close everything stands. **A series can be small squares**, one for each volume: read, begun, not read, or missing.

<p align="center"><img src="docs/images/card-size.webp" width="620" alt="The button for the display, open: how close things stand, the size of the covers, what is written under them, the page of a book, and the theme"></p>

Tick several books, and mark, download, edit or delete them together. **Magazines** have a kind of their own, by year. **Fields of your own**, *lent to*, *shelf*, *signed*, follow each book
into the table, the filters and the export.

### Your folders say what belongs together

<img src="docs/images/folders.webp" alt="The folders of a library of comics: the floors on one side, and on the other a collection with its three series, and the series that stand alone">

**An author, then a trilogy, then its books. A collection, then its series, then their volumes.** You have probably arranged them like this already, and Athenaeum understands it:

- **Two folders above a book** make an author or a collection, and a series. **One** makes a series. **None**, and it is a book on its own.
- **The books have a word too**: a folder that is not named after the author of its books is not taken for an author.
- **Arranged differently?** Drag what each floor means, *Author*, *Collection*, *Studio*, *Series*, and look at the result before you apply it. One folder can be an exception.
- **You can always go back.** Your files never move, and nobody loses their page.

[How to name and arrange your files](docs/folders.md#what-the-folders-mean).

### When an entry is wrong

<table><tr>
<td width="62%"><img src="docs/images/compare.webp" alt="An entry and what a source says, field by field: summary, genres, tags, publisher and ISBN"><br><sub>What you have, and what the source says: take what you want</sub></td>
<td width="38%"><img src="docs/images/remove-person.webp" alt="The window Remove Alexandre Dumas: this page only, or this page and its three books"><br><sub>Somebody who does not belong there</sub></td>
</tr></table>

- **Compare before you take**, field by field. What you wrote by hand stays, unless you say otherwise.
- **An × on a face** takes a person out of a book, of a series, or of the series and all of its books at once. It says how many first.
- **Forget only what is wrong**: the summary, the covers, the saga. Or everything, and start afresh.
- **A page for the whole library**: what no source knew, what looks wrong, what has no author or no cover, with the tools to correct many at once.

### A library that stays tidy

<img src="docs/images/care.webp" alt="The Care page: a mark out of 100 for the records, what is missing, and the books to begin with">

**Administration › Care** says how complete your library is, and where to begin.

- **Doubles**: the same file, the same ISBN, the same title. Put two records together, and the places, notes and lists of everybody go to the one that you keep.
- **Names**: one author written in three ways, a genre that you never want again. What you decide is remembered for the next books.
- **Files**: rename them after a pattern, or write the title, the authors and the summary inside them. **These tools are off until you turn them on**, they show everything before they do it, and all of it can
  be undone.
- **What is gone, damaged or useless**: files that disappeared, books that do not open, pictures that serve no more.

### The quay, where books arrive

Drop books on the page, or in a folder of the server: **they wait on the quay**. You see what they are, correct them if needed, and each one goes to its place, under the right name. You can let somebody
at home send books, and keep the last word.

### Every book has its page

<img src="docs/images/book.webp" alt="The page of a book: its author, the readings and the sittings of the person, and the passages that they kept">

The kind of page that films have, for books and audiobooks:

- **Who wrote it, who drew it, who reads it**: each of them has a face on the page of the book, and a page of their own, with a few words and all that you
  have of them. When a source forgot somebody, add them yourself.
- **A theme song**, if you like: a `theme.mp3` in its folder plays softly on its page, and stops as soon as you read or listen.
- **Its series**, every volume in its place, even when they are in different folders.
- **A saga or a trilogy has a page too**, with its own summary and poster, its books in their order, and the list of those you do not have yet.
- **The same book, another way**: the text, the recording and the translation find each other.
- **One page for all its languages.** A series that you have in English and in French is one card and one page. Choose the language to read in, and the one to listen to: the next volume is in it too.
- **Its other editions**, in print, as an ebook or read aloud, with publisher, year, language and ISBN.
- **Where everything comes from**: each picture keeps its author and its licence, one click away.

### Every trilogy in its place

<img src="docs/images/trilogy.webp" alt="The Edit metadata window: the saga, chosen in the list of those that are on the server, the volume, the title, and how the book will be called">

- **A book is called by its trilogy, its volume and its title**: *Extraordinary Voyages Volume.12 The Mysterious Island*. You decide which of the three
  is read first.
- **The sources know most sagas.** For the others, choose one in the list, or type a new name.
- **A saga has its page, wherever its files are.** Eight books in eight folders stand together on it, in their order. On paper and read aloud,
  each has its own.
- **Series, saga or trilogy?** Its name says it, and you can change it. Its story is under its name, its books come right after, then what people think of it.
- **Make one yourself**: tick the books in the order they are read, name it, and they are numbered. A folder with three trilogies? One after the other.
- The end of a volume leads to the next, even when it is in another folder.
- **What you change is yours.** No scan and no source touches it again, even when you rename or move the file.

<img src="docs/images/series.webp" alt="The page of the Extraordinary Voyages: the picture of its first volume, its five books in their order, on a background of stained glass">

<img src="docs/images/saga.webp" alt="The Saga window: six books of one author are ticked, each with its place in the saga, and a seventh is not">

### Collections: whatever belongs together

<img src="docs/images/collection.webp" alt="The page of a collection: a large card with its covers and its years from 1851 to 2026, its sagas on a shelf, a line with a bar for each year, then a section for each saga">

A universe, an author, a decade. With the [Collections](plugins/Athenaeum.Collections) plugin, **books, audiobooks, comics and manga from any library stand on one page**:

- **Each saga has its own section**, and the books that stand alone have theirs, by kind.
- **From the first year to the last**: the years follow what comes in. Click a year on the line, or see everything *by year*.
- **A folder can be one.** *Lantern Bay Collection*, with its three series inside, has its page here by itself, and follows the folder.
- **It can fill itself.** Give it words, authors, genres or years: what is added to the libraries later comes in alone.
- **⋮ › Add to a collection**, on the page of any book, saga or podcast. Its cover and its banner come from one of its titles, or from you.
- **Podcasts have collections of their own**, made for listening: the last episodes of all the shows first.
- **Nobody sees in a collection what their account may not open**: not the book, nor its year, nor its cover.

<img src="docs/images/collection-year.webp" alt="The same collection by year, on a light theme: 1851, 1864, 1865 and on, each with its covers">

<table><tr>
<td width="55%"><img src="docs/images/collection-podcasts.webp" alt="A collection of three podcasts: the latest episodes, and the shows next to them"><br><sub>Three podcasts, and their last episodes together</sub></td>
<td width="45%"><img src="docs/images/collection-add.webp" alt="The window Add to a collection, with three collections and a button for a new one"><br><sub>⋮ › Add to a collection</sub></td>
</tr></table>

### The cover you want, from where you want

<img src="docs/images/pictures.webp" alt="The Images window: a title, an author, a language, a button for each source with the number of covers it has, and the covers themselves">

- **Ask every source at once, or only one.** Covers, backdrops, banners and posters, in every kind of library.
- **In the language that you choose**, or in all of them. The same goes for the title and the summary of a book.
- **Not the right words?** Type others, or click on a volume of the series.
- The server can choose for you, from the sources that you trust, in your order.

### A banner for everything

<img src="docs/images/glass.webp" alt="Four series, each with a banner of stained glass in the colours of its cover">

Films have banners. Books mostly do not. So when no source has one, Athenaeum **makes a stained-glass window in the colours of
the cover**. When a film or a series was made from the book, its picture can take that place: from TVmaze, without a key, and from
TMDB and fanart.tv, with a free one. Or put your own.

<img src="docs/images/from-page.webp" alt="A part of a manga page, framed to become the backdrop of its series">

**The best picture is sometimes on page 12.** Take the cover of any volume, a page, or just one panel of it, and make it the cover or the
backdrop. The files of your books are never touched.

Do you draw? [Give your banner to everybody](artwork/README.md): every Athenaeum server will show it, with your name.

### Share

<img src="docs/images/signin.webp" alt="The sign-in page: Who's reading today?">

- **An account for each person**, with a picture to click on the sign-in page: their own photo, or an owl.
- The administrator chooses **who opens which library**, and **who may see 18+ content**. That content never appears in the
  banner of the home page unless it is turned on for the person.
- Each person has their own theme, font, language, reading settings and places, on every device.

<p align="center"><img src="docs/images/owls.webp" width="800" alt="Sixteen of the owls to choose from: a wizard, a pirate, a bookworm, a unicorn, a dinosaur, an astronaut"></p>

**26 owls to be your picture**, each in 10 plumages and on 10 backgrounds. There is a wizard, a pirate, a bookworm and a rock
star, and eleven for kids: a unicorn, a dinosaur, an astronaut, a robot, one still in its egg.

#### Quick sign-in: no password to type

<img src="docs/images/quick.webp" alt="Quick sign-in: the code of an account, and a phone that asks for it">

A long password on a phone or a TV is nobody's idea of fun. Use a short code instead:

1. On a device that is already signed in, click your picture, then **Quick sign-in**. Your code appears.
2. On the new device, open Athenaeum, choose **Quick sign-in**, and type the code. Or point the phone's camera at the square.

It works the other way round too: the new device shows six digits, and you type them in the same window to let it in.

A code works **once**, for a few minutes, and wrong guesses are blocked. It opens *your* account, so keep it to yourself. The
administrator can turn all this off in **Administration › Settings**.

### Who is here

<img src="docs/images/who-live.webp" alt="The home page with the list of the people who are connected: Leo listens to The Call of the Wild, Nora has a personal reading behind stained glass, and Maya is looking around. The same list on a phone">

A button at the top shows how many people are connected. Click it to see **who reads or listens to what**, on which device, and how far they
are. It comes with the [Enhanced](plugins/Athenaeum.Enhanced) plugin, and those who read in KOReader or Mihon count too.

- **What is personal stays personal.** What you may not open, 18+ or a closed library, is only *personal reading*, *personal listening* or
  *personal podcast*. No title, no cover, not even why: a pane of stained glass stands in its place.
- **Each person chooses what the others see**: what they read, only that they are here, or nothing at all.
- **It is only the present.** What was read is written in the [reading history](#your-reading-history) of each person, that nobody else can open: not even an administrator, who sees totals and never titles.

### What each person may do

- **Rights, one by one**: download, ask for books, send some, put them in their place, correct, delete.
- **For children**: an age limit, and genres that they do not see.
- **Invite somebody with a link**: they choose their name and their password.
- **Forgotten password?** With a mail server, a link that is good for one hour.
- **One account for the whole house**, with Authentik, Keycloak, Authelia, Pocket ID or another OpenID Connect provider. [How to set it up](docs/single-sign-on.md).
- **Your devices**, in your profile, and a button to sign one of them out.

### A bell for what is new

<img src="docs/images/bell.webp" alt="The page of a manhwa that is followed, with the bell open: a new episode, three new chapters and a new book, and an alert for the administrator. The same bell on a phone">

**Follow** a series, a manga or a podcast from its page. When a new volume, chapter or episode arrives, the bell tells you, with the link to open it.
It is in the [Enhanced](plugins/Athenaeum.Enhanced) plugin too. **Outside the site**, on a phone with ntfy, Telegram, Discord or Pushover, by mail or in the browser, it rings with [Links](plugins/Athenaeum.Links).

- **One line for what came together**: three chapters on the same evening are one alert, not three.
- **It knows what you are in the middle of**, and offers to follow it.
- **For administrators**, the same bell rings when somebody tries to get into an account, and when a new version of the server or of a plugin is out.

### Accounts that are looked after

<img src="docs/images/security.webp" alt="The accounts, with the security of one of them: locked after five mistakes, four wrong passwords, the devices that signed in. In front, a new password that the server suggests">

- **Security alerts** for each account: wrong passwords, accounts that were locked, devices that signed in, and who changed a password or a right.
- **Somebody lost their password?** Give them a new one: the server can suggest one that is easy to read out. The account is unlocked at once, and
  its old sessions end.
- **Five mistakes lock an account** for fifteen minutes, and changing a password signs the other devices out.
- What people type is never kept: neither the passwords, nor the names that do not exist. [How it works](docs/server.md#accounts-and-security).

### The Observatory

<img src="docs/images/observatory.webp" alt="The Observatory: what happens right now, what the server sent each day for a month, the people and the hours read">

**The life of your server, in pictures.** What it sends each hour or each day, in pages, sound and whole books; who comes, from which apps, at what time of the day; the processor, the memory, the disks; how fast
it answers. On 24 hours, a week, a month or a year.

**Only totals.** Who reads what is written nowhere in it. Next to it, the tasks that run in the background, with a button to pause each one, and a log of who changed what in the administration.

### In your language

<img src="docs/images/languages.webp" alt="The same page in German, Japanese and Arabic, which is written from right to left">

**English, français, español, italiano, português, Deutsch, русский, 日本語 and العربية.** Not only the pages: the plugins, the
apps, the installers, and the owl next to the clock. Arabic is written from right to left, everywhere. Each person chooses, and
the summaries of the books can come in that language too.

A sentence sounds odd in yours? [Tell us, or fix it](CONTRIBUTING.md): we do not speak all nine at home.

### Make it yours

<img src="docs/images/themes.webp" alt="The same library in nine of the fifteen themes">

- **15 themes, 13 fonts, 3 logos**, and your own CSS on top.
- With Enhanced, **95 more themes**: soft ones in a light and a dark version, light, dark, vivid, and of several colours.
- With Enhanced, **sixteen mascots for the logo**, from a nomad of the desert to a storm knight, and **twenty-two simple drawings**, each in nine mixes of colours or in that of your theme.
- With Enhanced, **badges in stained glass**, smoked crystal or enamel, in the size and the corner that you want.
- Covers **as large or as small as you want**, with a slider in your profile. The columns and the room between them follow.
- **Pick up where you left off**: each card has the rating, the age, the year, who made it and what it is about. The cards of your collections too.
- A home page to arrange: what the banner shows, from which libraries, which rows, in which order.
- **An accent, corners, a pattern behind the page**, on top of any theme, from the palette at the top. Your own fonts, for the interface and for the books.
- **Your profile in four parts**, with themes, logos and fonts by family, and lines that fold.

<img src="docs/images/continue.webp" alt="The home page: the cards of what was begun, each with who made it, its first words and how far it was read, and under them the cards of the collections">

<img src="docs/images/logos-simple.webp" alt="The mascots of Enhanced, our owl in sixteen worlds of stories, and under them the same worlds as simple drawings">

<img src="docs/images/themes-more.webp" alt="Twenty-four of the themes of Enhanced, from soft pink to neon and to the northern lights">

<img src="docs/images/themes-mixed.webp" alt="The twelve newest themes of Enhanced, each of several colours: midsummer night, lava, orchid and jade, cherry and mint, desert night, mermaid, cabinet of curiosities, black opal, macarons, hydrangea, watermelon and majolica">

<img src="docs/images/badges.webp" alt="Three covers, with their badges in stained glass, in smoked crystal and in enamel">

## Plugins

<img src="docs/images/admin-plugins.webp" alt="The Plugins page: a card for each plugin, with its logo, version and description">

Plugins give Athenaeum its extras, and you can write your own. One is built in, the others are downloads: **Administration ›
Plugins › Catalog**, or the `.zip` files of the [latest release](../../releases/latest), next to the server and the apps.

| | Plugin | What it brings |
|---|---|---|
| <img src="web/public/plugins/metadata.webp" width="84" alt=""> | **Metadata**<br>built in | The 46 sources of covers, summaries, genres, portraits and banners. |
| <img src="plugins/Athenaeum.Enhanced/logo.webp" width="84" alt=""> | **[Enhanced](plugins/Athenaeum.Enhanced)**<br>`Athenaeum.Enhanced-….zip` | Who is here and what they read, a bell for what is new in the series that you follow, 95 more themes. Badges in coloured glass on the covers: format, genres that open when you point at them, language, rating, new. Keyboard shortcuts, a Random button, bookmarks, reviews, hidden series, a sleep timer, links to stores. |
| <img src="plugins/Athenaeum.Collections/logo.webp" width="84" alt=""> | **[Collections](plugins/Athenaeum.Collections)**<br>`Athenaeum.Collections-….zip` | Books, audiobooks, comics and manga of every library on one page, each saga in its section, with a cover, a banner and its years. It can fill itself. Podcasts have collections of their own. |
| <img src="plugins/Athenaeum.Requests/logo.webp" width="84" alt=""> | **[Requests](plugins/Athenaeum.Requests)**<br>`Athenaeum.Requests-….zip` | Ask for a book, an audiobook, a comic or a manga that is missing: the library updates itself when it arrives, and the person who asked is told. Follow a catalogue or a web comic like a podcast. Works with [Shelfarr](https://github.com/Pedro-Revez-Silva/shelfarr), Readarr, Kapowarr, Mylar3, Suwayomi, Uchiyomi and KamiYomu. |
| <img src="plugins/Athenaeum.Journal/logo.webp" width="84" alt=""> | **[Journal](plugins/Athenaeum.Journal)**<br>`Athenaeum.Journal-….zip` | Your year of reading, day by day: figures, goals, more than 130 badges, a notebook for each book, what to read next, and the story of your year. For you alone. |
| <img src="plugins/Athenaeum.Atlas/logo.webp" width="84" alt=""> | **[Atlas](plugins/Athenaeum.Atlas)**<br>`Athenaeum.Atlas-….zip` | The worlds of your books: maps that follow the page, star maps, who is who, next to the text or the voice. The whole library as a galaxy. |
| <img src="plugins/Athenaeum.Kobo/logo.webp" width="84" alt=""> | **[Kobo](plugins/Athenaeum.Kobo)**<br>`Athenaeum.Kobo-….zip` | A Kobo e-reader takes its books from Athenaeum as from its own shop, and brings back the page, the time and the passages. |
| <img src="plugins/Athenaeum.Links/logo.webp" width="84" alt=""> | **[Links](plugins/Athenaeum.Links)**<br>`Athenaeum.Links-….zip` | Notices on your phone, books by mail or to a Kindle, Hardcover, Readwise, and notes for Obsidian. Each person plugs in their own. |
| <img src="plugins/Athenaeum.Import/logo.webp" width="84" alt=""> | **[Import](plugins/Athenaeum.Import)**<br>`Athenaeum.Import-….zip` | What you read elsewhere comes with you: Komga, Kavita, Audiobookshelf, Goodreads and The StoryGraph. A trial first, then it is written. |
| <img src="plugins/Athenaeum.Companion/logo.webp" width="84" alt=""> | **[Companion](plugins/Athenaeum.Companion)**<br>`Athenaeum.Companion-….zip` | *Where were we?* The story up to your page, who is who, and answers that do not spoil the ending. Off at first. It thinks at your place with Ollama, or at a service with your key and a limit for the month. |
| <img src="plugins/Athenaeum.Discord/logo.webp" width="84" alt=""> | **[Discord](plugins/Athenaeum.Discord)**<br>`Athenaeum.Discord-….zip` | What you read and listen to, on your Discord profile: cover, page, chapter, time. The server does it, so there is nothing to install, and it works from a phone, KOReader and Mihon too. Each person links their account and arranges their card. |
| <img src="plugins/Athenaeum.Seasons/logo.webp" width="84" alt=""> | **[Seasons](plugins/Athenaeum.Seasons)**<br>`Athenaeum.Seasons-….zip` | Snow that settles on the covers at Christmas, pumpkins, lanterns, petals, confetti: thirty-seven holidays from around the world. No sound, nothing in the readers. Each person picks theirs, and the days around them. |
| <img src="plugins/Athenaeum.BookOfTheDay/logo.webp" width="84" alt=""> | **[Book of the Day](plugins/Athenaeum.BookOfTheDay)**<br>`Athenaeum.BookOfTheDay-….zip` | One book from your shelves, picked each day. Also the example to start your own plugin from. |

### Enhanced

<img src="docs/images/who-is-here.webp" alt="Two windows: the people who are connected with what they read or listen to, one of them kept private behind stained glass, and the alerts with a new episode, three new chapters and a new book">

The one that adds the most: [who is here](#who-is-here), [the bell](#a-bell-for-what-is-new), 95 themes and [badges in stained glass](#make-it-yours),
keyboard shortcuts, bookmarks, reviews, a Random button and a sleep timer. [Everything it does](plugins/Athenaeum.Enhanced).

### Collections

<img src="docs/images/collection-rules.webp" alt="A collection that fills itself: the words voyage, moon and earth, from 1850 on, and what they find in the libraries">

Give it a few words, and it fills itself with what you have, and with what you add later. [See a collection](#collections-whatever-belongs-together),
or [everything it does](plugins/Athenaeum.Collections).

### Requests

<img src="docs/images/requests.webp" alt="The Requests page, with three books to ask for">

A book is missing? Anybody can ask for it, the administrator says yes, and the person is told when it arrives. The free books of
Project Gutenberg and LibriVox arrive at once. For the others, the application that you already use looks for them, with the sources that you gave it.

<img src="docs/images/requests-subscriptions.webp" alt="The Subscriptions page: two that are followed with what they brought, and three to begin with">

Follow an OPDS catalogue or a web comic like a podcast: what comes out goes to the library by itself. The pictures of a web comic become
a `.cbz` that the reader opens like any other. [Everything it does](plugins/Athenaeum.Requests).

### Journal

<img src="docs/images/journal.webp" alt="The journal: a square for each day of the year, the challenges of the month, how much is left of each book, and the latest badges">

A square for each day, a goal for the year, badges to win, and *what to read tonight?* when you have an hour. It is yours alone. [Everything it does](plugins/Athenaeum.Journal).

### Atlas

Maps, stars and characters, no further than your page. [See the worlds](#maps-of-the-worlds-you-read), or [everything it does](plugins/Athenaeum.Atlas).

### Kobo

<img src="docs/images/kobo.webp" alt="The page of a Kobo: its shelves, what it does with passages and with the shop, and the covers of what it receives">

Change one line in the e-reader, once. From then on, it syncs with your server. [Everything it does](plugins/Athenaeum.Kobo).

### Links

<img src="docs/images/links.webp" alt="The page My links: notices, books by mail, Hardcover, Readwise and Obsidian, and the window with the six ways to be told">

Nothing leaves the server as long as you have plugged in nothing. [Everything it does](plugins/Athenaeum.Links).

### Import

<img src="docs/images/import.webp" alt="What a trial found in a list: eight books, seven of them recognized, each with its state, its date and its stars">

First a trial that writes nothing, then your pages, your dates and your stars are here. [Everything it does](plugins/Athenaeum.Import).

### Companion

<img src="docs/images/companion.webp" alt="The companion next to the seventh chapter of Alice: the story up to this page">

You come back to a book after two months. *Where were we?* It has read what you have read, and not one page more. [Everything it does](plugins/Athenaeum.Companion).

### Discord

<img src="docs/images/discord.webp" alt="The Discord page: the styles of the card, and the card as friends see it">

Your friends see what you read, with its cover, in the style that you choose. Whole series can stay hidden. [Everything it does](plugins/Athenaeum.Discord).

### Seasons

<img src="docs/images/seasons.webp" alt="The home page at Christmas: snow on the covers and the boxes, a string of lights under the bar, an owl and its tree in the corner">

<img src="docs/images/seasons-feasts.webp" alt="Halloween, Easter, Lunar New Year, Day of the Dead, Tanabata and Diwali, each with its garland, its owl and what gathers on the covers">

Thirty-seven holidays, each at its time of the year. [Everything it does](plugins/Athenaeum.Seasons).

### Book of the Day

<img src="docs/images/book-of-the-day.webp" alt="The Book of the Day: The Midnight Owl, with its cover, its summary and a button to open it">

A new idea every morning, from your own shelves. [How it is made](plugins/Athenaeum.BookOfTheDay).

### Add them, and keep them up to date

**Our repository of plugins** is already in every server. This is its link, should you need it:

```
https://github.com/Synthmania89/athenaeum-server/releases/latest/download/manifest.json
```

**Add plugins from someone else:** Administration › Plugins › Catalog › *Add by link*. Paste the link of their `manifest.json`, of
their GitHub project, or of a `.zip`. The server checks the SHA-256 of each download against the list of its author. Something does not show up?
[Here is why](docs/plugins.md#it-does-not-show-up-or-it-is-refused).

**Install one from its file:** Administration › Plugins › *Install a .zip*, then *Restart*.

**Keep them up to date.** Each plugin has an id and a version. The server compares them with the releases of this project, and
puts an **Update** button on the card when a newer one is out, with what is new. Your settings stay.

### Write your own

[Make your own plugin](docs/plugins.md) takes you from an empty folder to a plugin in the catalog, with a
complete example and its source code.

**The blank plugin** has every function there is, empty and explained: badges, buttons, pages, menus, keys, the player, the reader, themes, a source of
covers, work in the background. Take [Athenaeum-plugin-template.zip](../../releases/latest/download/Athenaeum-plugin-template.zip), and:

```sh
dotnet run --file make.cs name "Moon Phase" "Your name"             # its name and its id
dotnet run --file make.cs pack https://github.com/you/moon-phase    # the zip, and manifest.json with its SHA-256
dotnet run --file make.cs check https://github.com/you/moon-phase   # is it well published?
```

People paste the address of your project in *Add by link*, and they get your updates.

<img src="docs/images/guide-logos.webp" alt="The logos of our twelve plugins: an owl in stained glass, a gold frame and a small sign">

**Its logo**: open [`artwork/logo-maker.html`](artwork/logo-maker.html) in a browser, and choose the owl, the glass and the sign. Or [draw a mascot of your own](docs/maintaining.md#logos-and-mascots).

## Install the server

Everything is in the [latest release](../../releases/latest). Take the file for your system, run it, then open
**http://localhost:8100**. A short assistant makes your account and your first libraries.

| System | File | How |
|---|---|---|
| **Windows** 10, 11, Server | `AthenaeumServer-…-win-x64-setup.exe` | Double-click. Installs a Windows service. |
| **Windows**, for administrators | `AthenaeumServer-…-win-x64-en.msi`, or `-fr`, `-es`, `-it`, `-pt`, `-de`, `-ru`, `-ja`, `-ar` | For group policy and quiet installs. |
| **Debian, Ubuntu** | `athenaeum-server_…_amd64.deb` | `sudo apt install ./athenaeum-server_…_amd64.deb` |
| **Any Linux** with systemd | `athenaeum-server-…-linux-x64.run` | `sudo bash athenaeum-server-…-linux-x64.run` |
| **Docker**: a NAS, a Raspberry Pi, anything | [`compose.yaml`](compose.yaml) | `docker compose up -d`, see below |

<details>
<summary><b>With Docker</b></summary>
<br>

```sh
docker run -d --name athenaeum --restart unless-stopped \
  -p 8100:8100 \
  -e PUID=1000 -e PGID=1000 -e TZ=America/New_York \
  -v ./athenaeum-data:/data \
  -v /path/to/books:/media/books:ro \
  -v /path/to/audiobooks:/media/audiobooks:ro \
  ghcr.io/synthmania89/athenaeum-server:latest
```

`/data` keeps your settings, accounts, covers and plugins. Mount your own folders under `/media`. Read-only (`:ro`) is enough to
read and listen; without it, information and pictures are kept next to your books, podcasts are downloaded, and an administrator can delete.
The image is for Intel, AMD and ARM 64-bit machines. More in [the install guide](docs/install.md#docker).

</details>

**Updating** is the same: run the newer file. It finds the server that is there and keeps your libraries, accounts, settings
and plugins.
**The database is copied first**, brought to the new version by itself, and put back if anything goes wrong. Visitors see [a page that says so](docs/server.md#updating) in the
meantime.

When a newer version is out, the dashboard says so, with what is new and the right file.

The installers are not signed yet, so Windows SmartScreen shows a warning: *More info*, then *Run anyway*. `SHA256SUMS.txt`
in the release lets you check that a file is the right one.

**Step by step, for each system:** [the install guide](docs/install.md), with the first start, updating, uninstalling, and what
to do when something does not work. Ports, folders and the command line: [the server in detail](docs/server.md).

### On Windows: the owl next to the clock

<img src="docs/images/tray.webp" alt="The menu of the owl next to the clock, and her three looks: running, one moment, stopped">

The server runs in the background, even when nobody is signed in. The owl is there to talk to it:

- **double-click** her to open Athenaeum;
- **right-click** her to start, stop or restart the server, or to open its data and its logs. Windows may ask for an
  administrator;
- if the server stops by itself, she turns grey and tells you.

The installer puts her there. If you do not see her, click the `^` arrow and drag her next to the clock. *Hide this icon* only
closes the owl, never the server; she comes back from the Start menu.

## Get the apps

<img src="docs/images/app-connect.webp" alt="The first page of the apps, which found a server on the network">

| | File |
|---|---|
| **Android** 8 and later | `Athenaeum-…-android.apk` |
| **Windows** 10 and 11 | `Athenaeum-…-windows-setup.exe`, or the `portable.zip` that needs no install |
| **Linux** | `Athenaeum_…_amd64.deb`, `Athenaeum-….x86_64.rpm` or the AppImage |

At the first start, the app looks for your server on the network, or asks for its address. It then adds what a browser
cannot do: listening with the screen off, buttons on the lock screen and the headset, media keys, an icon next to the clock,
true full screen, and on Android, books kept on the phone, **two widgets** for the home screen (what you are in the middle of, and a shelf), and **Android Auto** in the car. On a computer, two buttons, `Alt` and the arrows, or the side buttons of the mouse go back and forward.

On an iPhone, an iPad, a Mac or a TV, open the same address in the browser. On https, *Share › Add to Home Screen* makes it an app of its own, that keeps books too.

**Step by step:** [Android](docs/install.md#android), [Windows](docs/install.md#windows-app), [Linux](docs/install.md#linux-app),
[iPhone, iPad, Mac, TV](docs/install.md#iphone-ipad-mac-tv).

## How it works

```mermaid
flowchart LR
  F["Your folders<br>books, comics, manga, audiobooks, podcasts"] -->|scan, then watch| S
  M["46 online sources"] -->|covers, summaries| S
  P["Plugins"] --- S
  S["Athenaeum Server"] --> D[("Library<br>one SQLite file")]
  S --> W["Browser"]
  S --> A["Android app"]
  S --> C["Windows and Linux apps"]
  S --> O["Kobo, KOReader, Mihon,<br>OPDS readers"]
```

1. **It scans.** The names of your folders and files, and the information inside them, become authors, collections, series, volumes and chapters.
   New files are noticed by themselves. Your files are never moved, renamed or changed, unless an administrator turns those tools on and asks for it.
2. **It completes.** Covers, summaries, genres and banners come from the sources that you choose, and are kept on your
   machine.
3. **It serves.** One program, one port, one address. The web interface, the pages of a comic at the right size for the
   screen, the sound: everything comes from it. Nothing else to install, no database to look after.
4. **It remembers.** Where each person is in each book, on the server, so that every device agrees.

## How to use it

### 1. Arrange your files

One folder for each kind, and in it **one folder for each series, show or author**. An author or a collection can hold several series. A number in the name
gives the order.

```text
Comics/
├── Clockwork Harbour/                                a series
│   ├── cover.jpg                                     its cover, if you have one
│   ├── Clockwork Harbour T01 - The Fog.cbz           volume 1, "The Fog"
│   └── Clockwork Harbour T02 - The Brass Key.cbz     volume 2, "The Brass Key"
└── Lantern Bay Collection/                           a collection
    ├── Lantern Bay/                                  a series of the collection
    │   └── Lantern Bay T01.cbz
    └── The Keeper's Dog.cbz                          a comic on its own, in the collection

Manga/
└── Moon Baker/
    ├── Moon Baker v01.cbz                            volume 1
    └── Moon Baker Chapter 12.cbz                     chapter 12

Books/
├── Jane Austen/                                      an author
│   └── Emma.epub                                     a book on its own
└── Jules Verne/
    └── Captain Nemo/                                 a series
        └── 01 - Twenty Thousand Leagues.epub         volume 1

Audiobooks/
└── Jules Verne/
    ├── Around the World in Eighty Days/              one folder for each audiobook
    │   └── Around the World in Eighty Days.m4b       a single file...
    └── 1864 - Journey to the Centre (Ann Reader)/    the year, and who reads it
        ├── 01 - The Old Parchment.mp3                ...or its parts
        └── 02 - The Descent.mp3

Podcasts/
└── The Night Shelf/                                  the show
    └── 2026-06-04 - Maps That Lie.mp3                an episode, and its date
```

Webtoons as folders of pictures, discs, seasons, specials, what each part of a name means, covers and metadata files:
**[How to name and arrange your files](docs/folders.md)**.

The server never changes your books by itself. **⋮ › Delete**, for administrators, erases a book, an episode or a whole series with its files, and shows first what
will go.

### 2. Make your libraries

The assistant asks for them at the first start. Later: **Administration › Libraries › Add**. Choose a type, a name, and one or
more folders. Make as many as you like, they all appear in the menu.

<img align="right" width="380" src="docs/images/scan.webp" alt="A scan of all the libraries: Comics is being read, 412 of 960, one library of five is done">

The dashboard shows which one is being read, how far it is, and which ones wait.

**What your folders mean** is under **Libraries › Folders**, with a preview, and **how a library is shown** under **Libraries › Layout**.

<br clear="right">

### 3. Choose where covers come from

<img src="docs/images/admin-metadata.webp" alt="The sources of each type of library, with their order">

**Administration › Metadata.** Most sources work right away. ComicVine, Google Books, Metron, Hardcover and AudiobookDB want a free
key or an account; paste it, press *Test*. If a book was taken for another, open it, then **⋮ › Identify**.

Is your server for a business? Say so under **Rights and pictures**: it then asks only the sources that allow it.

### 4. Invite people

<img src="docs/images/admin-users.webp" alt="The accounts: the state of security at the top, then each person, and one of them open: what they can do, their libraries, and what they can see">

**Administration › Users › Invite**, and send the person the link. Or make the account yourself. Then choose the libraries that each person may open, and what they may do. The same page shows the
[security alerts](#accounts-that-are-looked-after), unlocks an account, and gives a new password to somebody who lost theirs.

### 5. Read and listen

- Click a cover, then *Read* or *Listen*. The home page keeps what you started under **Continue**.
- In a reader, the button at the top right holds the settings: pages, direction, text.
- To pair an audiobook with its book: open the audiobook, **Read and listen › Link a book**.
- With Enhanced, press `?` for every shortcut. The most useful: `/` search, `R` something at random, `K` play or pause, `B`
  bookmark, `T` sleep timer.

### 6. Open it from outside

Put a reverse proxy with https in front of port 8100. With [Caddy](https://caddyserver.com), this is the whole file:

```
books.example.com {
    reverse_proxy localhost:8100
}
```

nginx, IIS and a path such as `/books`: [Behind a reverse proxy](docs/server.md#behind-a-reverse-proxy).

## Good to know

What is not there yet, so that nothing takes you by surprise:

- Books kept on the device are for the Android app, and for a browser on https. The Windows and Linux apps need the server.
- OPDS readers do not see the audiobooks and the podcasts: the format was made for reading.
- Mihon and KOReader were tested against what their own code asks for, not yet on every device. Tell us if yours frowns.
- Most sources were tried for real. These were only tested against stand-ins that answer like them: Wikidata, Wikipedia and Wikimedia
  Commons (they refused our test machine, which shares its address with many others), and those that want a key: AudiobookDB, TheBookDB,
  TMDB, fanart.tv, Podchaser, and YouTube with its key. Openverse too, which had enough of our test machine. Tell us when a real one frowns.
- The Discord plugin was tested against a stand-in that imitates Discord, and uses a way that Discord does not document. Tell us how it goes.
- Requests was tested with a real Shelfarr, Kapowarr and Mylar3. Readarr, Suwayomi, Uchiyomi, KamiYomu, and the sites of its free books
  and web comics, have only been tried against stand-ins that imitate them: tell us how yours behave.
- Android Auto was tried on a simulated phone and not yet in a car. An app that does not come from the Play Store shows there after a switch in the settings of Android Auto, *Developer settings › Unknown sources*.
- The Kobo plugin and our plugin for KOReader were tested against stand-ins that ask what the real ones ask. So were Links, Import and the Companion: tell us how the real ones behave.
- A model can be wrong, the one of the Companion too. It never receives a page that you have not read.
- Books protected by DRM cannot be opened.

## More

| | |
|---|---|
| **[Install guide](docs/install.md)** | the server and the apps, step by step, on every system |
| **[Your files](docs/folders.md)** | how to name and arrange them, with an example of each kind |
| **[Your library in other apps](docs/other-apps.md)** | Mihon, KOReader, OPDS readers |
| [The server in detail](docs/server.md) | folders, command line, quiet installs, reverse proxy, sources |
| [Make your own plugin](docs/plugins.md) | a guide, with a [blank plugin](templates/BlankPlugin) to fill in, an example and its source code |
| [API](docs/api.md) | keys, routes, metadata |
| [Sign in from another website](docs/single-sign-on.md) | for a portal that already has members |
| [The apps](apps/README.md) | how they are built |
| [Looking after Athenaeum](docs/maintaining.md) | for those who keep the project: change, publish, repair, draw a logo. [As a PDF](docs/Athenaeum-guide.pdf) |
| [Changes](CHANGELOG.md) | what is new in each version |

### Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js 22](https://nodejs.org).

```sh
git clone https://github.com/Synthmania89/athenaeum-server
cd athenaeum-server/web && npm ci && npm run build && cd ..
dotnet run --project src/AthenaeumServer
```

## A work in progress, and proud of it

Athenaeum will keep growing, changing and getting better. We build it late at night, in our free time, after our day jobs,
because we love it and because we use it. So it moves in jumps, and we read everything that you send us.

- **Suggestions**: we are wide open to them. What is missing? What annoys you? [Open an issue](../../issues), one line is enough.
- **Contributions**: code, a translation, a plugin, a better sentence in the guides. [CONTRIBUTING.md](CONTRIBUTING.md) gets you
  started, and [Make your own plugin](docs/plugins.md) is the easiest first step.
- **Bugs**: tell us your version and what you were doing. That is how it gets stable.
- **A star** on this page costs nothing, and helps others find it.

### Buy these owls a coffee

<a href="https://ko-fi.com/L8H62CY64I"><img src="docs/images/coffee.webp" alt="Two owls with a mug of coffee each, at night, in front of their books. Buy these owls a coffee, on Ko-fi. Thank you!"></a>

Donations are never needed, and always very welcome. They go into the project, and into the coffee of those late nights.
**[ko-fi.com/L8H62CY64I](https://ko-fi.com/L8H62CY64I)**

## Why an owl?

<img align="right" width="190" src="web/public/logo/owl-welcome.webp" alt="The owl of Athenaeum, on an open book">

Athena, goddess of wisdom, could have picked any animal. A lion. An eagle. Something with a good roar. She picked a bird about
as tall as a paperback.

It was the little owl, and it was so much hers that science still calls it *Athene noctua*. Athens loved it enough to put it on
its money. As for an *athenaeum*, it was first a house of Athena, then a place to read and learn. So the name came with a bird,
and the bird came with a job:

| She stands for | In Athens | Here |
|---|---|---|
| **Wisdom** | intelligence and good judgment | She knows that "just one more chapter" has never been one chapter. She says nothing. |
| **Knowledge** | seeing what others cannot | She finds volume 7 in a folder called `New folder (3)`. |
| **Vigilance** | seeing through darkness and deception | She knows the page where you fell asleep, whatever you say in the morning. |
| **Protection** | guardian of the city and its people | Guardian of everyone still awake at 2 a.m. |

That last one is us. We build this at night, after work, for people who read and listen at night. Somewhere around the third
coffee, we looked up, and there she was on the screen, with those eyebrows, judging our code. She was right about the code. We
kept her.

So if you are under the covers right now, at an hour that you will not admit to, with the light turned down and your earbuds in:
you are not up too late. **You are under the protection of a goddess.**

Good night. Or, let us be honest: next chapter.

## Credits

**Built by [Synthmania](https://github.com/Synthmania89) and Nyx.**

Athenaeum is an independent project, not affiliated with the sources and services it can use. The libraries, fonts, icons and
ideas it is made with are listed in [THIRD-PARTY.md](THIRD-PARTY.md).

The covers in the pictures were drawn for this page. The books they show are in the public domain, except the comics, the manga
and the manhwa, which do not exist. Yet.

Athenaeum is free software, under the [GNU General Public License, version 3](LICENSE).
