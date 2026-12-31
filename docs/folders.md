# How to name and arrange your files

Athenaeum reads the folders that you have, and never changes your files. What it knows of a book, it writes [next to it](#what-athenaeum-writes-there). If you can find your way around, it usually can too.
These are the arrangements that it understands best.

**Three rules cover almost everything**

1. **One library for each kind**: comics, manga, books, audiobooks, podcasts. Each points to its own folder, or to several.
2. **The folder that holds the files is the series.** The folder above it is the author, or the collection. A file in no folder is a book on
   its own.
3. **A number in the file name gives the order**: `T01`, `Vol. 1`, `#1`, `Chapter 1` or just `01`.

Then **Scan** the library, from the dashboard. New files are found by themselves afterwards.

[What the folders mean](#what-the-folders-mean) &nbsp;|&nbsp; [Comics](#comics) &nbsp;|&nbsp; [Manga and manhwa](#manga-manhwa-and-manhua) &nbsp;|&nbsp; [Books](#books) &nbsp;|&nbsp; [Magazines](#magazines-and-newspapers) &nbsp;|&nbsp;
[Audiobooks](#audiobooks) &nbsp;|&nbsp; [Podcasts](#podcasts) &nbsp;|&nbsp; [What names mean](#what-names-mean) &nbsp;|&nbsp;
[Covers and information](#covers-and-information) &nbsp;|&nbsp; [What Athenaeum writes there](#what-athenaeum-writes-there) &nbsp;|&nbsp; [When something is in the wrong place](#when-something-is-in-the-wrong-place)

## What the folders mean

Count the folders between the library and the books:

```mermaid
flowchart TB
  L["The library: Books, or Comics"]
  L --> A["<b>Author, collection or studio</b><br>Alexandre Dumas, Lantern Bay Collection"]
  L --> S2["<b>Series, saga or trilogy</b><br>Orbit Nine"]
  L --> B3["<b>A book on its own</b><br>opens on its own page"]
  A --> S1["<b>Series, saga or trilogy</b><br>The d'Artagnan Romances"]
  A --> B2["<b>A book on its own</b><br>The Black Tulip"]
  S1 --> B1["Its books"]
  S2 --> B4["Its books"]
```

| Folders above the book | It makes | For example |
|---|---|---|
| **two** | an author, a collection or a studio, then a series | `Books/Alexandre Dumas/The d'Artagnan Romances/01 - The Three Musketeers.epub` |
| **one** | a series, a saga or a trilogy | `Comics/Orbit Nine/Orbit Nine v01.cbz` |
| **none** | a book on its own: a click opens its page, with nothing in between | `Books/Frankenstein.epub` |

- **In a library of books or audiobooks, the folder at the top is an author**, when the books inside say the same name. When they are by several people, it is a
  collection. **In comics and manga, it is a collection**, or a studio if its name says so (*Studio Haneul*).
- **A book that lies next to the series of its author**, and not in one, is a book on its own, on the page of that author.
- **Series, saga or trilogy**: the name of the folder says it (*Psammead Trilogy*). **⋮ › Edit metadata › This page is** changes it at any time.
- *Volumes*, *Specials*, *Tome 01* or *CD1* are parts of the series above them, never series of their own.
- **A saga is one page**, whether the folder says it, the files, a source, or you.

### Your folders are different?

<img src="images/folders.webp" alt="The folders of a library: on one side the floors, with a role for each, and on the other every folder with what it is">

**Administration › Libraries › Folders** says what each floor stands for, one library at a time:

1. Choose one of the usual arrangements, or drag a role, *Author*, *Collection*, *Studio*, *Artist*, *Series* or *Nothing*, onto a floor.
2. The **preview** shows at once what each folder becomes, what is new, what changes and what goes. Nothing is done yet.
3. One folder is an exception? Drag a role onto it in the preview, or click what it is. *Nothing* is for a folder that only stores things, such as a publisher.
4. **Apply.** Your files do not move. Places, favourites, reviews and what you corrected by hand are kept.
5. Not what you wanted? **Go back**, on the same page, puts the pages back as they were. The last five arrangements are kept.

The folders that the server is not sure of are under **To check**. Names can say it all for good: `* Collection` is always a collection, `_old` is nothing.
*As before version 3* reads the folders like the older versions did: each folder that holds books is a series, and nothing is above it.

An updated server reads its folders once, by itself, at its first start.

## Comics

`.cbz` `.cbr` `.cb7` `.zip` `.rar` `.7z` `.pdf` `.epub` `.djvu`

```text
Comics/
├── Clockwork Harbour/                                  the series
│   ├── cover.jpg                                       its cover
│   ├── Clockwork Harbour T01 - The Fog.cbz             volume 1, "The Fog"
│   ├── Clockwork Harbour T02 - The Brass Key.cbz       volume 2, "The Brass Key"
│   └── Specials/
│       └── Clockwork Harbour - Artbook.cbz             a special, after the volumes
├── Lantern Bay Collection/                             a collection
│   ├── Lantern Bay/                                    a series of the collection
│   │   ├── Lantern Bay #001 (2019) (Digital).cbz       issue 1, 2019
│   │   └── Lantern Bay #002 (2020) (Digital).cbz       issue 2, 2020
│   ├── Fog Signals/                                    another one
│   │   └── Fog Signals #001 (2021).cbz                 issue 1, 2021
│   └── The Keeper's Dog.cbz                            a comic on its own, in the collection
├── Paper Moon T01.cbz                                  no folder: grouped by name,
├── Paper Moon T02.cbz                                  the series "Paper Moon"
└── The Lighthouse.pdf                                  a book on its own
```

## Manga, manhwa and manhua

The same files as comics. A number alone is a chapter here. They can share one library, or have one each.

```text
Manga/
├── Moon Baker/                                         the series
│   ├── Moon Baker v01.cbz                              volume 1
│   ├── Moon Baker v02.cbz                              volume 2
│   ├── Moon Baker Chapter 12.cbz                       chapter 12
│   └── Moon Baker Chapter 12.5.cbz                     chapter 12.5
└── Rooftop Garden/                                     a manhwa, as folders of pictures
    ├── Chapter 001/                                    chapter 1
    │   ├── 001.jpg
    │   └── 002.jpg
    └── Chapter 002/                                    chapter 2
        ├── 001.jpg
        └── 002.jpg
```

A folder of pictures counts as a chapter from **10 pictures** on, unless *Image folders = one book* is unticked in the library.

**The direction of reading** is found by itself, series by series. A manga goes from right to left, a manhwa downwards in one strip, a
manhua and a comic from left to right. In this order, what decides is:

1. what you chose in the reader, for the series or for all of its kind;
2. the direction given to the series (**⋮ › Edit**), then to the library (**Administration › Libraries › Edit**);
3. the type of the series: what the metadata source says, or the genres *Manhwa*, *Manhua*, *Webtoon* in `ComicInfo.xml`;
4. the shape of the pages: several times taller than wide, they are pieces of a strip.

## Books

`.epub` `.kepub` `.pdf` `.mobi` `.azw` `.azw3` `.prc` `.fb2` `.fbz` `.txt` `.djvu`. An EPUB, a MOBI or an FB2 brings its own title, author, summary and cover. In the
folders that Calibre makes, each book stands on its own. Books that are locked by a shop cannot be opened.

```text
Books/
├── Jane Austen/                                        an author
│   ├── Emma.epub                                       a book on its own
│   └── Pride and Prejudice/                            a folder for one book is fine too
│       └── Pride and Prejudice.epub                    a book on its own, by the same author
├── Jules Verne/                                        an author
│   └── Captain Nemo/                                   a series
│       ├── 01 - Twenty Thousand Leagues.epub           volume 1
│       └── 02 - The Mysterious Island.epub             volume 2
└── Frankenstein.epub                                   a book on its own
```

### The same series in several languages

Give each language its folder, with its mark at the end of the name. The two are **one page**, and one card in the library:

```text
Books/
└── Iris Vale/
    ├── The Salt Kingdoms (EN)/                         the series, in English
    │   ├── 01 - The Long Road.epub
    │   └── 02 - The Glass Sea.epub
    └── The Salt Kingdoms (FR)/                         the same one, in French
        ├── 01 - La longue route.epub
        └── 02 - La mer de verre.epub
```

- On its page, choose the language to **read** in and the one to **listen** to: an audiobook of the same name, in another library, joins them. The choice is kept, for each person.
- *Next* stays in your language, and so do the volumes that are listed.
- **Marks that are understood**: `(FR)`, `[EN]`, `VF`, `(English)`, `(Español)`, `(Deutsch)` and the like, on a folder or on a file, for comics and manga as well. Volumes of two languages in one folder
  are told apart by the mark in their names.
- **No mark?** The server reads a few pages: it knows nearly thirty languages by their words or by their letters.
- Two series that should be together, or apart: **⋮ › Other languages** on their page.

## Magazines and newspapers

A library of **Magazines** (*Administration › Libraries › Edit*, below the kind) reads the date of an issue in its name, in nine languages, puts the newest first, and has a shelf for each year.

```text
Magazines/
└── The Lantern Review/                                 the magazine
    ├── The Lantern Review - June 2024.pdf              the issue of June 2024
    ├── The Lantern Review 2024-07.pdf                  the issue of July 2024
    └── The Lantern Review No 214 - 2024-08-15.pdf      issue 214, of 15 August 2024
```

## Audiobooks

`.m4b` `.m4a` `.mp3` `.flac` `.ogg` `.opus` `.aac` `.wav` `.wma` `.mka`

```text
Audiobooks/
├── Jules Verne/                                        an author
│   ├── 1864 - Journey to the Centre (Ann Reader)/      the book, 1864, read by Ann Reader
│   │   ├── cover.jpg                                   its cover
│   │   ├── 01 - The Old Parchment.mp3                  a part, and a chapter
│   │   └── 02 - The Descent.mp3                        a part, and a chapter
│   └── Around the World in Eighty Days/                another book
│       ├── CD1/
│       │   └── 01.mp3                                  the discs become one book
│       └── CD2/
│           └── 01.mp3
├── Baker Street Files/                                 a series
│   ├── 01 - A Study in Scarlet/                        volume 1
│   │   └── A Study in Scarlet.m4b
│   └── 02 - The Sign of the Four/                      volume 2
│       └── The Sign of the Four.m4b
└── Dracula.m4b                                         a book on its own
```

**Give each audiobook its own folder.** Two books in one folder are taken for the parts of a single one. The only exception is
the top folder of the library, where each file is a book. A library where every recording is a book by itself can say so:
**Administration › Libraries › Folders › Several audio files together**.

## Sagas in several folders

The books of a saga do not have to share a folder. These three stand on one page, *Tidewater*, once they are known to be of that saga:

```text
Books/
└── Robin Marsh/
    ├── 1. The Long Tide/
    │   └── 1. The Long Tide by Robin Marsh.epub
    ├── 2. Salt and Iron/
    │   └── 2. Salt and Iron by Robin Marsh.epub
    └── The Lantern Coast/
        └── The Lantern Coast - Robin Marsh.epub
```

The saga comes from the file, from a source, or from you: **⋮ › Saga or trilogy**. [More about it](server.md#the-page-of-a-saga).

## Podcasts

One folder for each show. Sub-folders, for seasons, are fine.

```text
Podcasts/
└── The Night Shelf/                                    the show
    ├── cover.jpg                                       its cover
    ├── 2026-06-04 - Maps That Lie.mp3                  an episode of 4 June 2026
    ├── 2026-06-11 - The Brass Key.mp3                  an episode of 11 June 2026
    └── Season 2/
        └── 2026-09-03 - Back Again.mp3                 an episode of 3 September 2026
```

The newest episode comes first. Without a date in the name, the date of the file is used. The number of the episode, or its title, is enough to find
its own page in the feed of the show: `#12 - Maps That Lie.mp3`, `The Night Shelf 12.mp3`. Files that are not in the folder of a
show are left out.

## What names mean

| In a name | Read as |
|---|---|
| `T01`, `Tome 1`, `Vol. 1`, `v01`, `Volume 1`, `Book 1`, `Livre 1` | volume 1 |
| `Chapter 12`, `Ch. 12`, `c012`, `Chapitre 12` | chapter 12 |
| `#12` | issue 12 |
| `01 - Title`, `Name - 01 - Title`, `Name 01` | number 1: a chapter in manga, a volume elsewhere |
| `12.5` | between 12 and 13 |
| `(2019)` | the year |
| `(FR)`, `[EN]`, `VF`, `(English)`… | [the language](#the-same-series-in-several-languages) |
| `[Group]`, `(Digital)`, `(HD)` | nothing: left out |
| `Special`, `Extra`, `Bonus`, `Artbook`, `One-shot`, `HS` | a special, listed after the rest. With a number, `Special 2`, they stand in their order |

Capital letters do not matter. Folders whose name starts with a dot are left out.

## Covers and information

- **Cover of a series, a show or an audiobook**: `cover.jpg`, `folder.jpg` or `poster.jpg` in its folder (`.png` and `.webp`
  too). Without one: the first page, the cover inside the EPUB, or the picture inside the audio file.
- **Comics and manga**: `ComicInfo.xml` inside the archive.
- **Audiobooks**: `metadata.json` or `metadata.opf` in the folder of the book, then the tags of the audio.
- **Music for a page**: `theme.mp3` in the folder of a series, a show or an audiobook (`.ogg`, `.opus`, `.wav`, `.flac` and `.m4a` too). It is not
  taken for a chapter or an episode.
- **Chapters**: those inside the M4B or the podcast's MP3. Otherwise each file is a chapter.
- **Chapters that are wrong** are put right in *Administration › Care › Chapters*, on the wave of the sound. They stay on the server: the file is not changed.
- Whatever is missing is looked for online, if you let it. What you correct by hand is never replaced.

### Maps and pictures of a world

With the [Atlas](../plugins/Athenaeum.Atlas) plugin, a series, an author or a collection can have two more folders. They are never taken for books:

```text
Books/
└── The Salt Kingdoms/
    ├── Maps/                                           its maps, on its page and next to the text
    │   ├── The Salt Kingdoms.atlas                     a map of the Atlas
    │   └── The harbour.jpg                             or any picture of a map
    ├── Arts/                                           pictures about it: a gallery on its page
    │   ├── The old lighthouse - Ada Brook.jpg          its title, and who made it
    │   └── Characters/                                 a category
    │       └── Mara Quill - Ada Brook.png
    ├── 01 - The Long Road.epub
    └── 02 - The Glass Sea.epub
```

Drop a file there, and it is on the page. What you make in the Atlas is written there too, so that it goes wherever the books go.

**What you remove from a page** (*⋮* on the map or on the pictures) is moved to a folder `.removed` inside `Maps` or `Arts`, and stays there 30 days: *Atlas › Bin* puts it back where it was. After that it is deleted.
A file that you delete yourself, on the disk, does not go through the bin.

## What Athenaeum writes there

What was found, chosen or corrected is kept in the folders too, next to the books, and not only in the database of the server:

```text
Books/
└── Robin Marsh/
    ├── series.info                                     the series: summary, genres, its numbers at the sources
    ├── series.cover.webp                               the cover that was chosen for it
    ├── series.backdrop.webp                            and its wide picture (.banner and .poster too)
    ├── The Long Tide.epub                              your book
    ├── The Long Tide.info                              what is known of it
    └── The Long Tide.cover.webp                        its cover, when it is not the one inside the file
```

- **A collection, or the folder of an author**, has a `folder.info` when you gave it another name, a text or a picture.
- **An audiobook** has `book.info` in its folder. A book at the top of the library, or a folder of pictures, has its files beside it.
- An `.info` file is plain text (JSON): title, saga, volume, summary, people, genres, rating, numbers at the sources, and what you locked.
- **Add the library again**, on this server or on another one, and everything is there at once, without asking any source. Who read what is not in
  these files: that stays on the server.
- Only what is known besides the file is written. A cover that is inside the EPUB or the CBZ is there already.
- Files of yours that have the same name are never replaced. When a book is moved or renamed, its files follow.
- To turn it off, **Administration › Libraries › Edit › Keep information and pictures in the folders**. The same place erases what was written. In a
  folder where the server may not write, everything works as before, with its database alone.

## When something is in the wrong place

- **Everything is in one series**: the library points one folder too high or too low. It should point to the folder that
  *contains* the series or the authors, such as `Comics`, not `Comics/Orbit Nine`.
- **A folder is taken for something else**: **Administration › Libraries › Folders**, then drag what it is onto it.
- **Two pages are the same saga**: **⋮ › Join with another page**. *Go back*, in the folders of the library, parts them again.
- **An audiobook has the parts of another one**: they share a folder. Give each its own.
- **A volume has no number, or the wrong one**: write it as `T01` or `Vol. 1`, or correct it on its page.
- **A library stays empty**: see [the install guide](install.md#when-something-does-not-work).

After moving files, **Scan** is enough. **Full scan** reads every file again, also those that did not change.
