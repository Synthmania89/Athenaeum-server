# How to name and arrange your files

Athenaeum reads the folders that you have, and never changes your files. What it knows of a book, it writes [next to it](#what-athenaeum-writes-there). If you can find your way around, it usually can too.
These are the arrangements that it understands best.

**Three rules cover almost everything**

1. **One library for each kind**: comics, manga, books, audiobooks, podcasts. Each points to its own folder, or to several.
2. **The folder that holds the files is the series.** Its name becomes the title. The folders above it can be whatever you like:
   a publisher, a genre, an author.
3. **A number in the file name gives the order**: `T01`, `Vol. 1`, `#1`, `Chapter 1` or just `01`.

Then **Scan** the library, from the dashboard. New files are found by themselves afterwards.

[Comics](#comics) &nbsp;|&nbsp; [Manga and manhwa](#manga-manhwa-and-manhua) &nbsp;|&nbsp; [Books](#books) &nbsp;|&nbsp;
[Audiobooks](#audiobooks) &nbsp;|&nbsp; [Podcasts](#podcasts) &nbsp;|&nbsp; [What names mean](#what-names-mean) &nbsp;|&nbsp;
[Covers and information](#covers-and-information) &nbsp;|&nbsp; [What Athenaeum writes there](#what-athenaeum-writes-there) &nbsp;|&nbsp; [When something is in the wrong place](#when-something-is-in-the-wrong-place)

## Comics

`.cbz` `.cbr` `.cb7` `.zip` `.rar` `.7z` `.pdf` `.epub`

```text
Comics/
├── Clockwork Harbour/                                  the series
│   ├── cover.jpg                                       its cover
│   ├── Clockwork Harbour T01 - The Fog.cbz             volume 1, "The Fog"
│   ├── Clockwork Harbour T02 - The Brass Key.cbz       volume 2, "The Brass Key"
│   └── Specials/
│       └── Clockwork Harbour - Artbook.cbz             a special, after the volumes
├── Moonlight Press/                                    a publisher: only there for you
│   └── Orbit Nine/                                     the series
│       ├── Orbit Nine #001 (2019) (Digital).cbz        issue 1, 2019
│       ├── Orbit Nine #002 (2019) (Digital).cbz        issue 2, 2019
│       └── Orbit Nine #003 (2020) (Digital).cbz        issue 3, 2020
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

`.epub` and `.pdf`. An EPUB brings its own title, author, summary and cover. In the folders that Calibre makes, each book
stands on its own.

```text
Books/
├── Jane Austen/                                        an author: one shelf
│   ├── Emma.epub                                       a book
│   └── Pride and Prejudice/                            a folder for one book is fine too
│       └── Pride and Prejudice.epub                    a book, on the same shelf
├── Jules Verne/
│   └── Captain Nemo/                                   a series: its own shelf
│       ├── 01 - Twenty Thousand Leagues.epub           volume 1
│       └── 02 - The Mysterious Island.epub             volume 2
└── Frankenstein.epub                                   a book on its own
```

## Audiobooks

`.m4b` `.m4a` `.mp3` `.flac` `.ogg` `.opus` `.aac` `.wav` `.wma` `.mka`

```text
Audiobooks/
├── Jules Verne/                                        an author: one shelf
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
the top folder of the library, where each file is a book.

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
| `[Group]`, `(Digital)`, `(HD)` | nothing: left out |
| `Special`, `Extra`, `Bonus`, `Artbook`, `One-shot`, `HS` | a special, listed after the rest |

Capital letters do not matter. Folders whose name starts with a dot are left out.

## Covers and information

- **Cover of a series, a show or an audiobook**: `cover.jpg`, `folder.jpg` or `poster.jpg` in its folder (`.png` and `.webp`
  too). Without one: the first page, the cover inside the EPUB, or the picture inside the audio file.
- **Comics and manga**: `ComicInfo.xml` inside the archive.
- **Audiobooks**: `metadata.json` or `metadata.opf` in the folder of the book, then the tags of the audio.
- **Music for a page**: `theme.mp3` in the folder of a series, a show or an audiobook (`.ogg`, `.opus`, `.wav`, `.flac` and `.m4a` too). It is not
  taken for a chapter or an episode.
- **Chapters**: those inside the M4B or the podcast's MP3. Otherwise each file is a chapter.
- Whatever is missing is looked for online, if you let it. What you correct by hand is never replaced.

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
  *contains* the series, such as `Comics`, not `Comics/Orbit Nine`.
- **An audiobook has the parts of another one**: they share a folder. Give each its own.
- **A volume has no number, or the wrong one**: write it as `T01` or `Vol. 1`, or correct it on its page.
- **A library stays empty**: see [the install guide](install.md#when-something-does-not-work).

After moving files, **Scan** is enough. **Full scan** reads every file again, also those that did not change.
