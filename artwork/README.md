# Pictures made by the people who use Athenaeum

Few books have a wide picture. This folder is where we make them: banners, backdrops, posters and covers, drawn or put together by anybody,
under a free licence. Every Athenaeum server looks here (at most twice a day) and uses the pictures of the books that it has, with the
name of their author.

The list is new and nearly empty. Yours could be the first.

## What fits

| Kind | Shape | Size | Where it shows |
|---|---|---|---|
| `backdrop` | 16:9 | 1920 × 1080 or more | behind the page, and in the carousel |
| `banner` | 16:5 | 1920 × 600 or more | the same, on large wide screens |
| `poster` | 2:3 | 1000 × 1500 or more | the same, on a phone |
| `cover` | 2:3 | 1000 × 1500 or more | on the shelves |
| `audiobookCover` | 1:1 | 1500 × 1500 or more | on the shelves, for an audiobook |

- WebP, JPEG or PNG, 3 MB at most.
- No text in a backdrop, a banner or a poster: the title is written over it, in the language of the reader.
- Fit for everybody: it is shown on home pages, to children too.

## What may be sent

- **Your own work**, or pictures whose licence allows it: public domain, CC0, CC BY or CC BY-SA. Not "NC", not "ND".
- **Not** the cover or the illustrations of a publisher, a still from a film, a logo, or a known character, even redrawn.
- Not the photograph of a person, unless its licence is free and it is about them as an author.
- If a program made the picture, say so in `note`.

By sending a picture you say that you may, and that you give it under the licence you write next to it.

## How to send one

1. Put the file in `artwork/art`, with a clear name: `dracula-backdrop.webp`.
2. Add it to `artwork/index.json`:

```json
{
  "kind": "backdrop",
  "url": "art/dracula-backdrop.webp",
  "width": 1920, "height": 1080,
  "match": { "wikidata": "Q41542", "title": "Dracula", "author": "Bram Stoker" },
  "author": "Your name",
  "license": "CC BY 4.0",
  "licenseUrl": "https://creativecommons.org/licenses/by/4.0/",
  "page": "https://example.com/where-people-can-see-your-work"
}
```

3. Run `python3 artwork/check.py`, then open a pull request.

**`match`** says for which book it is. One of these is enough, and several are better:

| | |
|---|---|
| `isbn` | a list: `["9780141439846"]` |
| `wikidata`, `openlibrary`, `audiosilo`, `bookbrainz`, `anilist`, `mangadex`, `comicvine` | the number of the book, or of the series, at that source |
| `title` with `author` | both must be the same as those of the book |

`page` and `note` may be left out. No program? [Open an issue](../../../issues) with the picture, the book, your name and the licence, and we will add it.

## Use another list

A server can look at your own list instead: set `ATHENAEUM_COMMUNITY_ART` to the address of an `index.json` made in the same way. Addresses of
pictures without `https://` are read from the folder of that file.
