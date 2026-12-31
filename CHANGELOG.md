# Changes

## 4.2.1

Maps and pictures can be taken away as easily as they are added, and plugins speak your language, down to the names on their maps.

**Take away a map or pictures, with Atlas 2.2**
- **From the page of the series**: *⋮* removes a map, one of its sheets, or the pictures that you choose. You are told what leaves, for whom, and which file.
- **One press brings it back**, and a bin keeps everything for 30 days, in the same folder as the books.
- **Hide a map from a page**, for yourself alone: nobody else loses it.

**In your language**
- **The page of the plugins** shows the descriptions, the settings, the catalogue and what is new in the language of whoever reads.
- **The 31 ready maps**, their 600 places and their notes are in the nine languages, whoever added them.
- **Characters, ties and what one learns of them** follow the language too, when the map has it.

**Fixed**
- A map kept beside the books could not be saved a second time in the same visit: it said that it had been changed elsewhere.
- A sheet of *who is who* showed the names in the language of its author.

**For those who make plugins**
- A plugin's description and settings are translated by its own words, and `texts` in the manifest holds the other languages of the catalogue. [How it works](docs/plugins.md#languages)

## 4.2.0

One page for a series in all its languages, and the worlds of your books on their own page. The database is copied before it is brought to this version; your libraries, places and settings stay as they are.

**A book in several languages is one page**
- **One card, one page** for a series that you have in English and in French, to read or to listen to. Choose the language to read in and the one to listen to: it is remembered, for each person.
- **The next volume is in your language**, and so are the volumes listed. Change on the way: the other edition opens at the same place.
- `(FR)`, `[EN]`, `VF`, `(English)` and the like are understood on folders and on files, for books, comics and manga.
- **A book without a mark is read by the server**, which knows nearly thirty languages by their words or their letters.
- *⋮ › Other languages* puts two series together, or sets them apart.

**Maps and pictures of the worlds**
- A series can have a folder **`Maps`** and a folder **`Arts`**. They are not taken for books any more.
- With **Atlas 2**, the page of a series, of a book or of a collection shows its world: maps in relief that you fly over, skies with their real stars and planets, 31 ready maps by kind and 7 to fetch, and a gallery of the pictures in `Arts`.

**Better**
- **Specials that have a number** stand in their order.
- **A folder for each volume**, `03 - Title/Title.epub`, gives its number to the book.
- **Comics and manga keep their own colours.** The page themes of the reader are for text: they are no longer offered for drawings.

**For those who make plugins**
- `IFolderHost`: a folder of your own beside the books. `registerSection` with `place: 'page'`: a section as wide as the page, on collections too. [How it works](docs/plugins.md#in-the-server)

## 4.1.0

The largest version so far. Reading, listening, looking for a book, taking care of a library and running the server: each of them has been gone over, and six plugins are new. Your libraries, places and settings
stay as they are, and the database is copied before it is brought to this version.

**Reading**
- **Passages and notes**: five colours, four styles, in books, PDF and comics. *My reading › Passages* gathers them, exports them (Markdown, CSV, JSON) and imports those from elsewhere.
- **Search in the book**, chapters with their length, a panel with chapters, bookmarks and passages, and the time that is left in the chapter and in the book.
- **A book reads itself aloud**, with the voices of the device, their speed and a timer.
- **The page as you like it**: justified text, hyphens, spaces, margins, one long page, where to touch, left hand, and your own fonts.
- **Leaf through** a book without losing your place, and *You are further on your phone. Go there?* when it is so.
- **More formats**: MOBI, AZW, AZW3, KEPUB, FB2, TXT and DjVu. A PDF can be searched, its words chosen, and its password typed.
- **Comics, frame by frame**, on every screen. Double pages can be moved by one, and the space between them set.
- **The text lights up with the recording**, sentence by sentence, for a book that is linked to its audiobook.

**Listening**
- **A list of what comes next**, a speed up to 4× that each book remembers, and how far a skip goes.
- **Chapters that say more**: search, a tick on those that are heard, how long each one is, and when it will end.
- **Falling asleep**: in two chapters, in 25 minutes, shake the phone for more, and a step back when you come back.
- **Another device in the room**: a speaker or a television, with Cast or AirPlay.
- **Chapters corrected by hand**, on the wave of the sound, without changing the file.

**Your own reading**
- **To read, reading, paused, given up, finished**, with the dates and each time you read it again. The page of a book shows your sittings, your pace and your progress.
- **It belongs to you alone.** No administrator can read it. A button stops it and another erases it, in your profile.

**Finding and arranging**
- **Airy or compact**, in shelves, a grid, a list or a table, with what you want under the covers, and the alphabet along the edge.
- **Filters on everything**, that mix. Every genre and every name opens what goes with it.
- **One search for everything**, with `Ctrl K`: books, people, pages, settings and actions.
- **A series at a glance**: one small square for each volume, read, begun, new or missing.
- **Choose several books** and act on all of them, a table to correct them in, and a list to export (CSV, JSON).
- **A side menu** that can stay open, a home page that each person arranges, and libraries that can be hidden from one's own home.
- **Magazines**, by the date of the issue. **One card for all the forms of a book**, if you like. **Fields of your own**: lent to, shelf, signed.

**Taking care of the library**
- **Care**: what is missing from the records and which books would gain the most, doubles to put together with the reading of everybody, names to rename and unite, files that are gone or damaged.
- **The quay**: drop files on the page, or in a folder. The server says what they are and where they go, you check, and they are put away.
- **Rename files after a pattern, or write the records inside them** (EPUB, CBZ, audio). Off until an administrator turns it on, shown before it is done, and undone with a click.
- One source with the last word on each field: the summary from here, the genres from there.

**People and server**
- **What each person may do**, right by right, an **age limit**, and genres that stay hidden. They hold in the other apps too.
- **Invitations by link**, a **forgotten password** by mail, **OpenID Connect** (Authentik, Keycloak, Authelia, Pocket ID), and each device signed out alone.
- **API keys with limits**: look only, some libraries, until a date. A log of who changed what.
- **The Observatory**: traffic, hours read and heard, apps, countries, disks and errors, for a day, a week, a month or a year. Totals only: never who read what.
- **Tasks**: what runs in the background, to pause, start or try again.
- A profile made again, in sections that fold. Accent, corners and background on every theme. Sign-in pages with a scene.

**Apps**
- **The site is an app** when the server is on https: installed from the browser, it keeps books for a day without a connection.
- **Android 1.2**: audiobooks and podcasts in **Android Auto**, two **widgets**, a **bar code** to know whether a book is here, and **a photo of a page of paper** that opens the book at the same place.
- **A plugin for KOReader**: your shelves, your place, your passages, your time and your stars, in both directions.

**New plugins**, in the catalogue
- **Journal**: statistics, a square for each day, goals, more than a hundred badges, a notebook, the story of your year, and what to read tonight.
- **Atlas**: maps of invented worlds, charts of the stars and the people of a story, beside the book. They only show what you have read. You draw them, or bring a picture.
- **Kobo**: the e-reader takes its books from your server, and gives back the page and the passages.
- **Links**: news by ntfy, Telegram, Discord, Pushover, mail or webhook, books sent by mail, Hardcover, Readwise and Obsidian.
- **Import**: books, places, stars and dates from the files or the servers that you used before, tried first without writing anything.
- **Companion**: where were we, who is who, and questions that do not spoil the end. With Ollama at home, or your own key. Off until it is set up.

**Plugins that changed**: Enhanced 1.8 (a dictionary and a translation in the books, words to learn, reviews in detail, quieter badges), Collections 1.3 (a filter that fills a collection, pinned in the menu, shown to
the people you choose), Requests 2.1 (discover, on its way, missing volumes), Discord 1.0.3, Seasons 1.0.3. They need server 4.1: update the server first.

**Good to know**
- Bookmarks, the sleep timer and the time that is left were in Enhanced. The server does it now, and yours went there by themselves.
- Android Auto shows an app that does not come from the Play Store once *Unknown sources* is on, in its developer settings.

**Corrected**
- The limit of age and the libraries of an account hold in the carousel, among the authors, in OPDS, Mihon and KOReader. The file of a comic needs the right to download, as the others.
- A plugin that was made for another version of the server no longer keeps it from starting.
- The site opens faster. The administration, the reader and the windows of correction only come when somebody goes there, each browser receives the words of its own language only, and what the server sends is packed
  tighter: a quarter less script to fetch than in 3.0.4, with six more plugins.

## 3.0.4

- **A light note instead of the book that unfolded.** Stay on a cover for a second, and what it is about appears next to it, with a button to read. The cover does not move, keeps its badges and can be
  clicked at any time. The note comes and goes in a moment, and is gone as soon as the page moves. It can still be turned off in your profile.
- **Enhanced 1.7: mascots for the logo.** Our owl in stained glass, in sixteen worlds of stories: a nomad of the desert, a probe among the stars, a centurion, a wreck in space, a woodland ranger, a king of the
  dwarves, the friend of a dragon, a storm knight, a shadow, a weaver, a midnight count, a lantern, an inventor, an adventurer, a samurai and a visitor. The same worlds are there as simple drawings, which makes
  twenty-two of them, and a tenth mix of colours, gold. It needs server 3.0.4.

## 3.0.3

Cards that say what they are, and corrections in what was new in 3.0.1.

**New**
- **The cards of what you began say more**: the rating, the age, the year, who made it, and what it is about. A long summary opens on the card itself. The same for *Up next*.
- **The summary of a series, a saga, a trilogy or a collection is at the top**, under its name, and no longer under its volumes.
- The preview of a book shows its age, and opens the whole of its summary.
- **Plugins can bring logos**, for the bar, the sign-in page and each profile. Enhanced has the first ones, below.

**Corrected**
- **What you take out of *Continue* stays out**, on the home page and in the libraries, until you read it further. The server remembers it now: a phone or a television that was left open could put it back,
  and the row of the libraries did not know about it. With Enhanced 1.6.
- **A choice made on one device no longer erases those of another.** All of the settings were sent each time; now only the one that changed is.
- **The preview of a book waits until the mouse rests.** One that only passes over a shelf opens nothing, nor does a page that scrolls under it, and an open one goes away as soon as the page moves.
- **Its button and its cover answer each time.** A slow click closed the preview before it arrived, and in a series with several volumes the small covers lay over the button.
- With a finger, the end of a long press no longer opens what came under it.

**Plugins**
- **Seasons 1.0.2**: the snow and all that falls no longer disappear by themselves on a page that is a little slow, or in a browser that saves power.
- **Collections 1.2**: the description of a collection is on its large card, and its small cards have its first words, that open where they are. It works with server 3.0.1 too.
- **Enhanced 1.6**: simple logos, in your profile and for the whole server. Six drawings, an owl of one line, an open book, the letter A, five books, facets and a feather, each in eight mixes of
  colours or in that of your theme. The three in stained glass are still there. And the cross of *Continue*, as above. It needs server 3.0.3.

## 3.0.2

Security, after a complete review of 3.0.1. Update as soon as you can, above all if your server can be reached from outside.

- **The installers carry the .NET of December 2026** (10.0.16). The one inside 3.0.1 and the versions before was a month older, with weaknesses that Microsoft has corrected since then,
  in the part that answers the network too. A build with an older one now stops by itself. The Docker image takes the newest one each time that it is made.
- **Another program on the same machine, or under the same domain, can no longer act for you.** A page of a neighbour could send a request to Athenaeum with the session of somebody who
  was signed in, a plugin included. What changes something now has to come from a page of Athenaeum. Apps, scripts and API keys work as before.
- **A podcast, or a catalogue of the Requests plugin (2.0.1), that is on the internet can no longer send the server on to a device of your home.** Those that are at home are read as before. Update the plugin too.
- **Linux app 1.1.1**: components corrected in the last days of December. The Windows app has the same number, and nothing else new.
- The Android app is part of the list of checksums.

## 3.0.1

A new way to look at a library, and a server that understands folders: authors, collections, series, and books on their own.

**New, in the libraries**
- **Shelves**: books and audiobooks by author, with their face, comics and manga by series. Trilogies, sagas, series and the books that stand alone each have their
  part. Also by artist, studio or collection, and the grid is still there. Everybody chooses their own way.
- **Layout**, for administrators: how each library opens, one to three rows, which parts, in which order, by drag and drop and with a preview. An author, a
  studio or a collection can have shelves of their own.
- **A book on its own opens at once**, with no page in between.
- The page of a series, a saga or a trilogy begins with its books. An administrator can change its type.
- **Stop at a book, and it comes out of its shelf a little**, with who wrote it, how it begins and where you are in it. On a phone, keep a finger on it. It can be turned off in
  your profile.
- The background of a library takes the colours of what you look at. It can be turned off.
- Going back returns to the same place in the page, and on the same shelf.
- **Search** also finds a genre, a keyword, and the folders that are a collection or a studio. A library can be in the order of its authors or of its ratings, and an administrator
  chooses the order in which it opens.
- A library of manga can be one of manga, manhwa or hentai, the last one only for accounts that may see 18+ content.

**New, for the books of text**
- **Twelve papers that are kind to the eyes**, from ivory to lavender or mint, each for the day, the evening and the night, or by the clock. The ink goes with the paper, or is one of
  eleven others, softer or crisper.
- **Invert** turns the page over: pale letters on a dark one. Two colours of your own work too.
- Three more fonts. A novel in PDF can be read on another paper as well.

**New, with your folders**
- **Two folders above a book make an author or a collection, and a series. One makes a series. None, a book on its own.** Your library is arranged like this at the
  first start, and nobody loses a place, a favourite or a correction. No file moves.
- **Libraries › Folders** says what each floor means, one library at a time: drag a role, look at the result, apply it. One folder can be an exception. *Go back*
  undoes it, and *As before version 3* keeps the old way.
- The sagas that the server finds, those of your folders and those that you make are now the same ones. Two pages of one saga can be joined, and parted again.

**New, to put an entry right**
- **Identify and compare**: what a source says next to what you have, field by field.
- **Take a person out**, or put another one in their place, on a book, a series and all of its books, or a collection. The number of books is shown first.
- **Reset** only some fields, or everything.
- **Libraries › Entries**: what no source knew, what looks wrong, what has no author or no cover, with tools for many at once.

**New, for podcasts and audiobooks**
- The episode that is playing stands out in the list, and is at the top of the page of its show.
- **The next episode begins by itself, or not**, as you choose in the player. Its new menu has every episode, and asks whether to resume or to start over.
- **On a phone, the open player shows the chapters**, with buttons for the one before and the one after.

**New, elsewhere**
- **Enhanced 1.5**: twelve more themes of several colours, which makes 95.
- **Collections 1.1**: a folder that is a collection has its page there by itself. The page opens on a large card with its covers, its sagas right below.
- **The Windows and Linux apps can go back and forward**: two buttons at the top, `Alt` and the arrows, or the side buttons of the mouse. The app does not need an update.
- The dashboard shows which library is being scanned, how far it is, and which ones wait.
- What is kept next to your books now has the type and the studios of a series, and the name, the text and the pictures of a collection.
- For plugins: the folders that hold several series, `A.ui.shelf`, and the page of a collection. [The guide](docs/plugins.md#in-the-server).

**Updates without a worry**
- The first start after an update **makes a copy of the database first**, and puts it back if anything goes wrong.
- Whoever comes in the meantime sees a page that says so, and the library opens by itself when it is ready.

**Security**
- The pages only run the scripts of the server and of its plugins. Words that come from a book, a feed or a source can never become one.
- The answers of the server no longer say what it is made of, and each step that builds a release is pinned to an exact version.

**Fixed**
- With large covers, the books on the page of a series touched each other. The columns, and the room between them, now follow the size that you choose.
- On a phone, the open player showed two waveforms.
- A person taken out of a book could come back for a while, and names were slow to appear when a source did not answer.
- Windows keep the keyboard inside them, close one at a time with `Esc`, and say their name to screen readers.
- With Seasons, the snow left an error behind when it stopped on a slow computer.

**Good to know**
- The first start after the update reads the folders of each library again. It takes from a few seconds to a few minutes.
- Update the **Collections** and **Enhanced** plugins too, in *Administration › Plugins*. The old ones work, but Collections does not know the folders.
- For those who make plugins: a script has to come from the plugin itself, not from another site. [What the page runs](docs/plugins.md#in-the-interface).

## 2.8.3

A small update for the readers: look at a page as closely as you like, and move it around.

**New, for comics, manga, manhwa, PDF and EPUB**
- **Zoom**: two fingers on a phone or a tablet; Ctrl and the wheel, or the keys + and -, on a computer. A double click in the middle of a comic
  page works too, and the settings of the reader have the two buttons.
- **Drag the page in any direction**, with a finger or with the mouse, up to its very edges. The bars go out of the way.
- What you look at is asked for again at the right size, so the small print of a comic is sharp.
- The next page keeps the zoom and starts at its first corner. The small button with the percentage goes back to the whole page.

**New, with Requests 2.0**
- **Subscriptions**: follow an OPDS catalogue, an RSS feed or a web comic like a podcast. What comes out goes to the library by itself, and the
  pictures of a web comic become a `.cbz`. You choose the library, how often to look, and the words that a title must have.
- **Free books**: a search also finds Project Gutenberg and LibriVox. They arrive at once.
- **Manga** can be asked for too, next to books, audiobooks and comics.
- **Kapowarr, Mylar3, Suwayomi, Uchiyomi and KamiYomu** can be connected, next to Shelfarr and Readarr. The series is asked for in Athenaeum,
  and the application takes care of it with the sources that you gave it.

**New, for those who make plugins**
- **A blank plugin**, `Athenaeum-plugin-template.zip`: every function there is, empty and explained. Its small tool gives it its name and its id, packs
  it, writes the `manifest.json` with the SHA-256 of the zip, and checks what is published.
- The guide says how to publish a plugin, how to add the one of somebody else, and what to do when it does not show up.
- **A logo maker**, `artwork/logo-maker.html`: choose an owl, or a mascot of your own, the colour of the glass and a sign.
- **[Looking after Athenaeum](docs/maintaining.md)**: the whole project explained, to change it, publish it and repair it. Also [as a PDF](docs/Athenaeum-guide.pdf).

**Fixed**
- A page larger than the window, with the fit *Width* or *Original*, lost its top or its left side: there was no way to reach it.
- The mouse could not move a page, nor a long strip.
- A new page started in the middle when the one before it had been scrolled.

## 2.8.2

A second security update, after reading everything once more. We recommend it to everybody.

**New, in Administration › Users**
- **Security alerts**: wrong passwords, accounts that were locked and tries with names that do not exist, with the device, the address and the
  number of times. An account that needs a look has a mark next to its name, and the dashboard says so.
- **Security**, on each account: the devices that signed in, and who changed a password or a right, for ninety days.
- **A new password for somebody who lost theirs**: the server can suggest one that is easy to read out. The account is unlocked at once, and its
  old sessions end. **Unlock** does only that, when the password was right after all.
- Behind Cloudflare, the address is that of the visitor.

**New, with Enhanced 1.4**
- **Who is here**: a button at the top with the number of people who are connected, and what each one reads or listens to. For somebody who may not
  see it, 18+ is only *personal reading*, *personal listening* or *personal podcast*. Each person chooses what the others see.
- **A bell**: follow a series, a manga or a podcast, and it tells you about the new volumes, chapters and episodes, with the link. It offers what
  you are in the middle of. Administrators find their security alerts and the new versions there.

**Fixed**
- **Accounts**: deleting one left its sessions working for up to thirty days, and its API keys for good. Both stop at once. An API key has the
  rights that its owner has today, no longer those of an administrator whatever happens, and the number of a deleted account is not given again.
- **The data folder on Windows** could be written by any account of the computer, which could then run a program as the system. The installer closes
  it to everybody but the system, the administrators and the person who installs. On Linux it was readable by all: not any more.
- **Pictures and pages made to fill the memory** (a few kilobytes that say they are fifty thousand pixels wide) are refused.
- **Enhanced**: the notes and reviews of a series could be read by somebody who may not open it. Fixed in Enhanced 1.4: update it in
  *Administration › Plugins*.

**Changed**
- Guesses at the current password, when changing it, are counted as at the sign-in.
- Strangers are not told which system the server runs on.
- The service on Linux may do less than before: only what the server needs.
- Every change of the server is now installed, updated and removed on a real Windows and a real Linux before it comes out.

## 2.8.1

A security and technical update. We recommend it to everybody.

**Fixed**
- **Plugins**: a zip with a trap for a name could make the server delete its own data folder, when an administrator installed it. Names are
  checked now, a zip that unpacks to an enormous size is refused, and downloads are checked with SHA-256.
- **EPUB**: the reader came with an old XML library that had 15 known flaws. It is up to date.
- **The log**: a title or a name with a line break in it could write a line of its own there, which looked like one of the server.
- **Folders**: one with a `;` in its name works as a data folder and in the libraries, and an address that climbs out of a folder with `..` is refused.
- **Enhanced and Requests**: the same care, in Enhanced 1.3.1 and Requests 1.1.1. Update them in *Administration › Plugins*.

**Changed**
- **Changing a password signs the other devices out.** The one it was changed on goes on. The other accounts keep their sessions.
- **Passwords** are kept with nearly three times the work for whoever would try to guess them. Yours is renewed at your next sign-in, by itself.
  The time of an answer no longer tells whether a name exists.
- **Browser**: other websites cannot show Athenaeum in a frame, a file is never taken for something else than what it is, and links do not
  tell other sites which page you were on.
- **Reverse proxy**: what it says about a visitor is believed from this machine and from private networks only. A proxy with a public address
  goes in [`TrustedProxies`](docs/server.md#behind-a-reverse-proxy).

## 2.8.0

**Collections, a new plugin**
- **Books, audiobooks, comics and manga of any library on one page**: a universe, an author, a decade. Each saga has its own section, and the books that stand alone have theirs.
- **Its years, from the first to the last**, follow what comes in. A line has a bar for each year, and *By year* shows everything in the order it came out.
- **It can fill itself**: choose words, authors, genres, years or libraries, and what is added later comes in alone.
- **A cover and a banner**, from one of its titles or your own.
- **Podcasts and audio shows have collections of their own**, with the last episodes of all the shows first.
- **⋮ › Add to a collection**, on the page of any book, saga, series, podcast or episode. A row on the home page, a tab at the top, and a button on each library.
- **Nobody sees in a collection what their account may not open**: 18+ content and closed libraries are left out of the page, the numbers, the years and the covers.
  [More about it](plugins/Athenaeum.Collections/README.md).

**83 more themes, with Enhanced**
- 14 soft ones, each in a light and a dark version; 12 light, 12 dark, 15 vivid, and 16 of several colours, whose background, buttons and bars go from one colour to the next.
- They are sorted by kind in *My profile › Theme* and in the menu of the account, and any of them can be the default of the server.
- [Bring your own in a plugin](docs/plugins.md#themes): three colours are enough.

**Also**
- **The age rating in a ComicInfo.xml counts now.** A comic whose file says *Adults Only 18+* or *Mature 17+* is only for those who may see 18+ content. Comics that are here already are
  read again by a full scan.
- *T17 - 24 heures pour survivre* is volume 17, *24 heures pour survivre*, and not volumes 17 to 24.
- For those who write plugins: rows on the home page, lines in the ⋮ menu, themes, and the covers and windows of the interface itself. [The guide](docs/plugins.md#covers-and-windows).

## 2.7.1

**A saga has its page, wherever its files are**
- When the books of a saga were each in a folder of their own, giving them a saga only put its name on them: there was no page for it. Now they stand
  together on one, in their order, with its own text and pictures. Books and audiobooks each have theirs.
- It works for sagas that come from the files, from a source, or from you, and the ones that are here already get their page at the first start. Where everybody was in
  their books does not change, and no file is moved.
- **⋮ › Saga or trilogy** replaces *Sort into sagas*, on the page of any book or series: name the saga, tick its books, by the same author or found by their title, correct
  their numbers, and all is done at once.
- A folder that holds several trilogies stays one page. To have a page for each folder instead: *Administration › Libraries › Edit › One page for each
  saga*. [How it works](docs/server.md#the-page-of-a-saga).

**Also**
- *Dune Chronicles [07] - Hunters of Dune* is called *Hunters of Dune*, seventh of its saga. *Chapterhouse: Dune* keeps its whole title.
- When a source had no time to answer, the page of a saga stayed without its text for good. It is asked for again.
- The address of a series that is not there any more leads to its books, or says so, instead of waiting for ever.

## 2.7.0

**Podcasts: every episode has its picture**
- Many shows give no picture for their episodes in their feed. Athenaeum now looks **on the site of the show**, then **on its YouTube channel**, and in the
  directories. It finds the site and the channel by itself, reads them as search engines do, and respects their `robots.txt`.
- YouTube works without a key for the last videos of a channel. With a free key (*Administration › Metadata › Sources › YouTube*), the whole channel is
  known, which is what old episodes need.
- In the feed itself, the pictures of Podcasting 2.0, those of `media:thumbnail`, and those in the notes are read too.
- The list of what is not downloaded yet has pictures, made small by the server: a feed gives three thousand pixels for each.
- Pictures of filmed episodes are wide, and shown whole.

**Podcasts: search, link, unsubscribe**
- **Add episodes**, on the page of a show: search everything it has ever made, by guest, subject or number, tick what you want and download it all at once.
  What you already have says so.
- **Link to a subscription**: a show that came another way goes on with its feed, in the same folder. The episodes that are there are recognized, and
  are not downloaded again. If the server followed that podcast already in another folder, the two become one.
- What you had written, chosen or rated on the page of the show stays when it is linked: only what is missing is added.
- **Unsubscribe** has its own button, on the page and in the ⋮ menu. Keep the episodes, or erase those that came from the subscription.
- **Another feed for the same show**: *Settings › Choose another*. What was downloaded is found again in the new one. The search shows who publishes each
  feed and how many episodes it has: copies of well-known shows have nearly the same name.
- A feed that arrives cut or damaged is asked again by another line, and tried again after twenty minutes instead of two hours.

**What is known stays with your books**
- Information, numbers at the sources and the pictures that were chosen are now written **in your folders, next to each book**: `The Long Tide.info`,
  `The Long Tide.cover.webp`, `series.info`, `series.backdrop.webp`. Add the library again, on this server or another, and everything is there at once.
- Your own files are never changed nor replaced. In a folder that is read-only, nothing is written and all works as before.
- To turn it off for a library, or erase what was written: *Administration › Libraries › Edit*. [How it works](docs/folders.md#what-athenaeum-writes-there).

**Delete from the page**
- **⋮ › Delete**, for administrators: a book, an episode or a whole series goes **with its files**. The window shows what will go, names what else is in the
  folder, and nothing is erased without a tick.

**Also**
- A PDF called `.cbr`, an EPUB that says it is written in XML 1.1, and an episode with a 🚨 in its title are read now, instead of being left out of the scan.
- The ⋮ menu of a page stays on the screen when it is long.

**Names of books, corrected**
- The trilogy was said twice when the title inside the file holds it with a number: *Tawny Man Trilogy 01 - Fool's Errand* is now
  *Tawny Man Trilogy Volume.1 Fool's Errand*, and *Farseer 2* that is the second of *Farseer* is *Farseer Volume.2*.
- The small word *en* disappeared from the titles of comics and manga (*Tintin en Amérique*), as did *Digital* or *English* when they were a part of
  the title. They are only left out when they say what the file is.
- *Fahrenheit 451* and *20,000 Leagues Under the Sea* were read as volumes 451 and 20.
- *2001: A Space Odyssey*, in a saga called *Space Odyssey*, was cut down to *2001*.
- When the name of a saga is corrected in a file, or in the `metadata.json` next to an audiobook, the server follows. The one that somebody or a source
  gave stays.

## 2.6.0

**A book is called by its trilogy, its volume and its title**
- *The Farseer Trilogy Volume.1 Assassin's Apprentice*, and no longer *Volume 1 · …*: on the page of the book, on the shelves, on the home page, in the
  readers, in the player and in the reading apps. For books, audiobooks, comics and manga.
- **Another order?** *Administration › Metadata › Behaviour* chooses what is read first, second and third, with a preview.
- **⋮ › Edit metadata begins with the saga or trilogy**: choose one that is on the server already in the list, or type a new name. The volume and the
  title are next to it, and the window shows how the book will be called.
- **⋮ › Sort into sagas**, on the page of a series, does a whole folder at once: tick the books of a trilogy in
  the order they are read, give it its name, and they are numbered.
- The sources fill in the saga by themselves, with one spelling for all its books. When a source names both a trilogy and the world it takes place in, a
  folder that is called after the world gets the trilogies.
- A folder with several trilogies shows them one after the other, each from its volume 1. When each volume has a folder of its own, the end of one leads
  to the next, and *Up next* on the home page offers it.
- **Titles that hold the trilogy are put in order when the server is updated**: *The Farseer Trilogy: Royal Assassin* becomes *Royal Assassin*, in
  *The Farseer Trilogy*. Books that are alone in their folder are sorted next to the others of their trilogy.

**What you change is yours, for good**
- As soon as you change a book or a series by hand, or choose which one it is, it is **customized**, and its page says so to administrators. From then on,
  no scan, no search for missing metadata and no *Replace all* of a library changes its texts, its numbers at the sources, its pictures or its place in a
  saga. Only what is blank may still be filled, unless you emptied it.
- It changes when you ask for it on its own page: **Identify**, **Replace all**, or the new **Start again**, which forgets everything, reads the file
  again and identifies the book again. *Edit metadata* also has a switch to hand it back to the server.
- What you had locked before this version is customized from the start.
- **A file that you rename or move is still the same book**, with its page and the place where everybody left it. So is a series whose folder has a new
  name, a book that goes to another library, and a volume that you replace by a better copy.
- A source that does not answer no longer makes a book become another one: its numbers stay, and it is asked again later.

**Also**
- On a phone, the ⋮ menu of a book opened partly outside the screen.
- *Edit metadata* of a book has its tags and its age rating.

## 2.5.0

**You choose where a picture comes from**
- **⋮ › Images** searches again, in every kind of library and for every kind of picture: covers, backdrops, banners and posters. Ask **all sources at
  once, or only one**: each has its button, with the number of pictures it found. The window remembers your choice for each kind of library.
- **Search with other words**: another title, another author, or one click on a volume of the series. For a wide picture, a genre often does better than
  a title.
- **Choose the language**, for pictures and in **⋮ › Identify**: French, English, Spanish and the others. Audible and Apple are then asked in the shop
  of that language, Open Library gives the edition, and Google Books and the others answer in it. An entry taken in another language than that of its
  library keeps its title and its summary: both are locked, and no refresh translates them back.
- *Administration › Metadata › Rights and pictures* has a new card: for each kind of library, the sources from which **the server itself** takes covers and
  backdrops, in your order. Leave it on *Automatic* and nothing changes.

**Books have the covers of books**
- A series of books that only Audible knew showed the square covers of its audiobooks, and could take one by itself. Libraries of books, comics and manga
  no longer see them. A series that had taken one gets the cover of its first book back.
- For a series of books, the covers of its volumes are looked for as well, and not only its name.
- Between the covers that Open Library has for a book, the server prefers one in the language of the book.

**Five more sources of pictures, 44 in all**
- **Penguin Random House** (covers of its books by ISBN), **RanobeDB** (light novels), **Deezer** (audiobooks and podcasts), and **Openverse** (photos and
  illustrations under a free licence, for backdrops, banners and posters), all without a key. **fanart.tv** has backdrops, banners and posters of the films
  and series made from books, with a free key.
- TMDB, TVmaze and Wikimedia Commons can now be searched by words. AniList and Kitsu also answer for light novels in a library of books.

**What you write stays**
- **A summary that you empty stays empty.** The page of the book used to show the summary of its series in its place, so the old text seemed to come
  back. The carousel and the reading apps follow too.
- A book that is alone in its series has two pages, its own and that of the series: what you change on one is changed on the other.
- A rating that you locked is no longer replaced when you identify the book again.

## 2.4.2

**Podcasts and their episodes, rated by Podchaser**
- With the free key of [Podchaser](https://www.podchaser.com/profile/settings/api) in *Administration › Metadata › Sources*, each podcast has the rating
  that its listeners give it there, and **so do its episodes** when at least three people rated them.
- A rating that came from the reviews at Apple gives way to it by itself, about a minute after the key is saved. A rating that you wrote stays.
- The show is recognized by its number at Apple, and not by its name alone.
- It is asked once a month, and only while your free account has points left. Without a key, or when nobody rated a show there, the reviews at Apple
  still answer.

## 2.4.1

**Ratings for everything**
- Books, comics, manga, audiobooks and podcasts that have no rating **get one by themselves**, in the background, and at once for the page that you
  open. A series of books shows the average of its books.
- They come from the readers of Open Library, Apple Books, MangaDex, AniList and the other sources that your libraries use. Leave the pointer on the
  star to see which one. A rating needs at least five votes: a book that hardly anybody rated stays without one.
- **Podcasts**: [Podchaser](https://www.podchaser.com/) has the general opinion, with its free key in *Administration › Metadata*. Without it,
  Athenaeum takes the average of the last reviews *written* on Apple Podcasts. People who write are often harder to please than people who only tap a
  star, so that number can be low.
- *Administration › Metadata › Authors and works › Ratings* shows where it is, starts it again, or turns it off.
- **You can write a rating yourself**, for a series, a book or an episode: **⋮ › Edit metadata**. No source changes it any more.

**What is new is new**
- **The carousel shows the thing itself**: the last episode of a podcast, the last volume of a series, with its own title, text, date and button, and
  not only the page of the show or the series.
- **New releases** goes by the date on which something came out, from this year to the oldest. An old book is no longer on top because its page changed.
- **Recently added** goes by the day on which something arrived. A whole library that arrives on one day follows the dates of release.
- The rows of the home page follow the same rules, and a show with an episode every day does not take every place in the carousel.
- Two orders in the libraries: *Last added* and *Latest release*.
- The full date in a `ComicInfo.xml` is read, and not only its year.

**The episodes of a podcast are a list**
- The picture of the episode on the side, and next to it its title, day, length and rating, what it is about, and who speaks, with their faces. The
  button plays it at once. Thousands of episodes come as you go down, and a long show has a filter (by title, guest or subject) and an order.
- An episode that nobody rated by itself shows the rating of its show, with an empty star.
- **`1169 - Elon Musk` is that episode**, and no longer another visit of the same guest. Those that had the wrong page are put right by themselves after
  the update.

**Also**
- Apple refuses a question now and then. It is asked again a little later, instead of being taken for "unknown": fewer comics and podcasts stay without
  a page.
- A podcast feed that cannot be read is asked again a few seconds later, then at the next pass, and no longer a week later.
- A source that names a picture without its address no longer costs the book its other information.

**The panel on the side** of a book, an audiobook or a series names its author, narrator and artist again. The portraits stay under the summary.

## 2.3.1

- **The people of a book are shown once**: with their portraits, under the summary. The badges next to the title and the names in the panel on the
  side are gone. An administrator adds somebody with the **+** at the end of the row.
- **Summaries are open** when the page opens. *Show less*, under a long one, folds it.
- One person whose name is written both ways in the files of a series, *Robin Hobb* and *Hobb Robin*, is one person.
- Books that Calibre gave no date to no longer say *101*.

## 2.3.0

**The people behind your books**
- **A face next to the title.** The author is now a badge at the top of the page, with their portrait: one tap opens their page. Portraits that are
  found while you look at the page appear by themselves.
- **Artists** have a place of their own: who drew the comic, who illustrated the book. They come from the sources, from `ComicInfo.xml` and from the
  EPUB. Somebody who wrote and drew has one badge that says both.
- **As many people as you want** on one book. **⋮ › Authors and artists**, or the **+** next to the badges: type a name, or choose it in the list of the
  sources, with a portrait, dates and a known work. A name alone is fine, and *who it is* can be chosen later, like *Identify* for a book.
- **A book found without its author gets one.** Some sources have several entries for a book, and some of those name nobody: the other entries with
  the same title now say who wrote it, and an entry that names its author is offered first.
- The badges are there at once after *Identify* or an edit. What you chose is saved at once too: the other sources complete it afterwards, even if
  you close the page.

**Sagas and trilogies**
- **Identify, on a series of books, finds the series itself**: *Realm of the Elderlings*, *Millennium* or *The Lord of the Rings*, and not only their
  books. Its page gets its own summary, authors, genres, year and poster. A button in the window goes back to looking for one book.
- **The books are put in order.** Files that say nothing of their number get the one that the saga gives them. *Every book of the saga*, on the page,
  shows the whole list, with those you have.
- A name works in any language, and with its author in brackets: `Realm of the Elderlings (Robin Hobb)`.
- The series and the number written in an EPUB, an OPF or a `metadata.json` are shown on the page of the book.
- Series of several books are found by themselves at the next scan, when their name and their books agree. A folder that only has the name of an
  author is left alone.

**Podcasts: a page for each episode**
- Each episode has **its own title, notes, date and picture**, from the feed of the show. The names of files are understood: with the name of the show
  or without, `#1169`, `1169 -`, a date, underscores, or the code that a download adds.
- An episode that the feed no longer lists is looked for in Apple Podcasts, and in Podcast Index if you gave it a key.
- **Identify**, on an episode, finds that episode: by its name, its number or its guest.
- **Hosts and guests** have badges and pages. Few feeds name the guests: Athenaeum reads them in the title and in the notes. It can miss some, and you
  can add them by hand.

**Music for the pages**
- Put a `theme.mp3` (or `.ogg`, `.opus`, `.wav`, `.flac`, `.m4a`) in the folder of a series or of an audiobook, or send one with **⋮ › Add a theme
  song**. It plays softly when the page opens.
- It stops as soon as somebody reads or listens to something. A button on the page mutes it, and your profile has the switch and the volume.

**Fixed**
- Badges of authors could stay away for good when a book was identified while the server was reading the names.
- *Identify* on an episode proposed shows, and copied the page of the show on the episode.
- A book whose file had changed forgot its place in its series of books.

**For plugins**
- A source can be searched for people (`IPersonSearch`), for episodes (`IEpisodeProvider`) and for series of books (`IBookSeriesProvider`).

**Good to know before you update**
- Nothing to do: after the update, books that were found without an author and episodes that had the page of their show are repaired by
  themselves, in the background.
- Tried for real with eleven podcasts, among them one of 2,804 episodes, and with Open Library, Inventaire, Apple and the feeds. Wikidata,
  Podcast Index and the series of Hardcover were tested against stand-ins only.

## 2.2.0

**Books and audiobooks get the page that films have**
- **Authors and narrators** have a page: portrait, biography, dates, and everything that they wrote or read on your shelves. In the menu, on the page of
  each book, and in the search.
- **The same book, another way**: the text, the recording and the translation of one book find each other, wherever they are.
- **Series of books**: each volume shows the others in their order, even when they are in other folders or libraries.
- **Known editions**: print, ebook and audiobook, with publisher, year, language, length and ISBN. Yours is marked.

**A metadata engine, free from end to end**
- Eight more sources, 39 in all: BookBrainz, AudiobookDB, Project Gutenberg, Internet Archive, TheBookDB, Libex, Wikimedia Commons, and the
  pictures of the Athenaeum community. No paid source is needed, and none is needed alone.
- *Identify* shows one result for a book that several sources know, and takes the ids of all of them.
- A recording is recognised by its length and its reader, so that the right narrator is named.
- Folders named *Author - Title* or *Series 01 - Title* are understood. The year is that of the first edition, and the publisher that of your ISBN.
- A source that cuts the line is asked once more, and one that takes too long is left alone for ten minutes: it no longer holds the others back.
- An answer is kept, and the same question is not asked twice. A source that asks to wait is left alone.

**Pictures**
- Banners for wide screens, posters for phones, covers of audiobooks and portraits, next to covers and backdrops.
- **Pictures from your own books**, when nothing online fits: the cover of one of them, any page of a comic or a PDF, or a picture inside an EPUB,
  whole or in part, as a cover, a backdrop, a banner or a poster. In **⋮ › Images**, and in the reader: *Use this page as a picture*.
- On a phone, the cover of the book can be its poster when no source has one: **Administration › Metadata › Rights and pictures**.
- An EPUB that names no cover takes the picture on its first page.
- **Cinema**, another drawing for books without a banner: the cover in a dark room. What Athenaeum draws is always marked as such.
- **Sources and credits** on every page: where each picture and text comes from, its author and its licence.
- [Make pictures for everybody](artwork/README.md): banners, backdrops and posters under a free licence reach every Athenaeum server.

**Terms, in plain words**
- Each source says what it allows. Tell the server whether it is for you or for a business, and whether to take only free pictures: it leaves
  the others aside.
- A page *Sources*, for everybody, thanks those who keep these databases.

**New plugin: Seasons 1.0.0**
- Snow that settles on the covers at Christmas, a string of lights under the bar, an owl and its tree in the corner. And pumpkins, lanterns, petals,
  marigolds, eggs, confetti: thirty-seven holidays and seasons from around the world, each with its own drawings.
- Turn each one on or off, choose the days before and after it, add your own dates, or put one up right now.
- No sound, nothing in the readers, no work for the server. In **Administration › Plugins › Catalog**.
  [More about it](https://github.com/Synthmania89/athenaeum-server/tree/main/plugins/Athenaeum.Seasons).

**For administrators**
- *Metadata* has four tabs instead of one very long page.
- *Books held twice*: a list, with the paths. Nothing is deleted.
- Send your own banner, poster or cover, with its author and its licence.

**For plugins**
- A source of metadata can give editions, people, the place in a series, and its own terms.

**Good to know before you update**
- Your sources stay in the order that you chose. New servers start with the open databases, without Audible: **Suggested order**, in *Administration ›
  Metadata*, does the same for yours.
- People and works are found in the background after the update: a large library may take a few hours.
- Open Library, AudioSilo, BookBrainz, Inventaire, MusicBrainz, LibriVox, Internet Archive, Libex, Audible, Audnexus and Apple were tried for real.
  Wikidata, Wikipedia, Commons, Project Gutenberg, AudiobookDB, TheBookDB and TMDB were tested against stand-ins only. If one of them behaves
  strangely, please [tell us](https://github.com/Synthmania89/athenaeum-server/issues).

## 2.1.2

- **Administration › Plugins**: a **Configure** button on the plugins that have a page of their own for it, and what is still missing before they
  work. The Discord plugin had its page in the account menu only, where nobody looked for it.
- **My profile › Linked accounts**: where each person links their Discord account, once an administrator has prepared the plugin.
- Discord 1.0.1 uses both.

## 2.1.1

**New plugin: Discord 1.0.0**
- What you read and listen to, on your Discord profile, with the cover, the page or the chapter, and the time. The server does it: nothing to
  install, and it also works from a phone, KOReader and Mihon.
- Seven styles, or your own texts, in nine languages, with a preview. Each person links their own account and chooses what stays private.
- In **Administration › Plugins › Catalog**. [How to set it up](https://github.com/Synthmania89/athenaeum-server/tree/main/plugins/Athenaeum.Discord).

**Changed**
- The banners of stained glass are softened, so that they stay a background. **Administration › Metadata › Banners** has a slider, from sharp to
  only colours. Those that are there already are drawn again, little by little.
- Another sound for the pages.

## 2.1.0

**Reading is quicker, above all from far away**
- An EPUB opens at your chapter without downloading the whole book first. A book of 96 MB over a line of 2 MB/s: from 55 seconds to 1.4.
- The page that you are looking at comes first, at the size of your screen, and the next ones one after the other. They used to come five
  at a time, in full size on a large screen, and the one you were waiting for came last.
- The server prepares the next pages in advance, and draws them twice as fast. The pages of a CBR or a CB7 no longer wait for the
  whole archive.
- Scans, pictures and podcast downloads stand aside while somebody reads.

**Books that would not open**
- A missing table of contents or chapter, or HTML with mistakes: the reader stayed on *Opening the book* for ever. The book now opens, and what
  is missing is said in its place.
- A book that really cannot be opened says why: damaged, moved, unreadable for the server, or protected by DRM.
- A page that does not come is asked for again, then shows a *Try again* button. It used to stay black.

**Manga, manhwa and manhua**
- Each one opens the right way by itself: right to left, downwards in one long strip, or left to right. The choice can be changed for a
  series, for all of its kind, or for a library.
- The long strip was made again: no gap, a width to choose, your exact place inside a very long picture, and the next chapter at the end.
- Buttons to show only the manga, the manhwa or the manhua of a library, and the type on the page of the series.

**Banners for everything**
- A series without a banner gets one: a real one when a source has it, or the picture of the film or the series made from the book, or else a
  stained-glass window in the colours of its cover.
- Put your own, from a file or an address, in ⋮ › Images.

**8 more sources, 31 in all**
- Wikidata, Inventaire, AudioSilo, MusicBrainz, LibriVox and Podchaser for books, audiobooks and podcasts; TVmaze and TMDB for banners.
- Books now know their ids at Goodreads, LibraryThing, Open Library, Babelio, the BnF and others, with a link to each page.

**The banner of the home page**
- It takes from each library in turn. It could show nothing but manga.
- Each person chooses the libraries it takes from, in *My profile*.

**Also**
- The sound of a page is that of real paper, and it comes from the side of the page.
- A scan writes what it finds as it goes: a large library can be opened before the end, and a scan that is stopped does not start again
  from nothing.
- A series takes the summary that all its volumes share.
- The limit of the page cache now counts all the pages.
- Books ask nothing of other sites when they are read.

**For plugins**
- `IReadingHost` tells where people are in their books, and `ILibraryHost` gives everything about one book, with its cover.

**Good to know before you update**
- Banners and new ids are looked for slowly, in the background: a large library may take a day. **Administration › Metadata › Banners** shows
  where it is.
- The plugins and the apps have not changed.

## 2.0.0

**A new look**
- The whole interface was drawn again, with the same themes and the same owl: a floating header with real tabs, larger
  covers and banners, a "Continue" row in the colours of each book, new pages for series, books, profile, administration,
  sign-in and player.
- The badges are now pieces of coloured glass.

**In nine languages**
- Spanish, Italian, Portuguese (Brazil), German, Russian, Japanese and Arabic join English and French: the interface, the
  plugins, the apps, the installers and the owl next to the clock. Arabic is written from right to left, everywhere.
- Arabic and Hebrew EPUBs turn their pages the right way.
- The summaries can be asked for in any of these languages.

**Podcasts that arrive by themselves**
- Subscribe to a show, by its name or by the address of its feed. New episodes are downloaded as they come out: all of them,
  the latest ones, or only those you pick. Keep them all, or the most recent.
- Bring your subscriptions from another app, with an OPML file.

**Your library in other apps**
- **OPDS**: browse and download from KOReader, Moon+ Reader, Librera, Panels and others.
- **KOReader** picks up at the page where you stopped here, and the other way round.
- **Mihon** reads your comics and manga, and marks the chapters as read here.
- The addresses are in My profile › Other apps. The administrator can close this access.
  [The guide](https://github.com/Synthmania89/athenaeum-server/blob/main/docs/other-apps.md).

**Android: without a connection**
- *Keep on this device*, on the page of a book or a series: comics, books and audiobooks to read and listen to on a plane or
  in the metro. Your places are sent to the server when it is back.

**Metadata**
- When a source gives a cover and nothing else, the next ones are asked for the summary, the genres, the rating and the rest,
  until the page is complete. Books already in the library are completed at the next search.

**Fixed**
- The volume really goes above 100 %, up to 150 %.
- The × of "Continue" takes the book out of the row, whatever the time zone of the server.
- Windows installer: the end of the last page was cut off, and so was a box of the settings page.
- Linux installer: it could believe that the ICU library was missing, and sort names without the rules of the language. The
  update puts this right by itself.
- The names of the metadata sources were cut off in narrow windows.

**Good to know before you update**
- Your own CSS may need a touch: the names of some parts of the pages have changed.
- Update Enhanced, Requests and Book of the Day too, in Administration › Plugins.
- Google now wants a free key for Google Books. Without one, the other sources do the work.
- KOReader sync needs you to sign in once with your password, on the web, after this update.

**Enhanced 1.2.0**
- Badges in three styles, stained glass, smoked crystal and enamel, in the size you like, with a gleam when a cover is
  pointed at. In nine languages.

**Requests 1.1.0**, **Book of the Day 1.1.0**
- In nine languages, and in the new look.

**Apps 1.1.0**
- Android keeps books on the device. All of them speak the nine languages.

## 1.7.0

**New**
- **Quick sign-in**: a short code in the account menu, or a QR code, signs a new device in without a password. A device can
  also show a code that you approve.
- **Windows: an owl next to the clock**, to open Athenaeum and to start, stop and restart the server.
- The dashboard says when a newer version of the server is out, with what is new and the right file.
- A guide: [how to name and arrange your files](https://github.com/Synthmania89/athenaeum-server/blob/main/docs/folders.md).
- When a plugin repository or GitHub does not answer, the message says why.

**Fixed**
- Audiobooks named with a year before 1900 took it for a volume number.
- The account menu was cut off on low screens.

## 1.6.2

First public version.

**New**
- Apps for Android, Windows and Linux.
- The size of the posters is chosen by each person, in My profile, and kept on the server.
- The administrator decides, person by person, who sees 18+ content. It never shows in the home page's banner unless the
  administrator also turns that on for the person.
- A book without a cover shows its title on a plain binding.
- Podcasts: episodes are numbered as episodes, dated from their file name or their feed, with the chapters of their MP3.
- The Plugins page: a logo, a version and a description for each plugin, and an **Update** button when a newer version is out.
  Plugins are recognized by their id, and those of this project are in the catalog from the start.
- Add the plugins of others by link: a `manifest.json`, a GitHub project, or a `.zip`.
- Installing the .zip of a newer plugin replaces the old one at the next start.
- [Make your own plugin](https://github.com/Synthmania89/athenaeum-server/blob/main/docs/plugins.md): a guide, and an example to copy.
- A [Docker image](https://github.com/Synthmania89/athenaeum-server/blob/main/docs/install.md#docker) of the server, for Intel, AMD and ARM.
- The chapters of M4B audiobooks are read without any other program. For books that are already in the library: **Full scan**.
- An owl for everyone who has no picture, and 26 of them to choose from, eleven for kids, in 10 plumages and on 10 backgrounds.
- Four more fonts, among them one for dyslexia and one that is very easy to read, in the interface and in the EPUB reader.
- The rainbow owl is the logo of everyone who has not picked another one.

**Enhanced 1.1.1**
- A logo, sizes in MB in English, and the picture of the people who write a review.
- Genre badges on series of books; their name slides out when the card is pointed at.
- The right format on audiobooks kept in folders.

**Requests 1.0.1**
- A logo, and updates from the Plugins page.

**Book of the Day 1.0.0**
- One book from your shelves, picked each day.

**Apps 1.0.1**
- The cover of the show on the lock screen when an episode plays.

**Fixed**
- The font chosen in the EPUB reader now replaces the one of the book, at once.
- A choice made just before a page is reloaded (font, theme, language) is no longer lost.
- The first poster of a row touched the edge of the screen in Safari and in the Linux app.
- The menu stays readable over a bright banner and in the light themes.
- In the light themes, fields and buttons are no longer grey.
- The open page is marked in the menu.
