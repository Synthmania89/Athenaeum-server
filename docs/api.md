# API

Sign in with the cookie `ath_token`, with `Authorization: Bearer`, or with an API key made in **Administration › API keys**,
sent as `X-Api-Key` or `?api_key=`.

## Reading

| | |
|---|---|
| `GET /api/me` | the account and its settings |
| `GET /api/home?spotlight=` | the home page. `spotlight` is the carousel: `updated` (new releases), `recent`, `random`, `topRated`, `unread`, `continue`, `off`; without it, what the server is set to. A slide with an `item` is about that volume or that episode. `releases`, in each library: what came out last |
| `GET /api/libraries` | the libraries this account can see |
| `GET /api/libraries/{id}/series?sort=&q=&letter=&offset=&limit=` | the series of a library. `sort`: `name`, `added`, `released`, `updated`, `year`, `count`, `rating`, `author` or `random`, with `dir=asc\|desc` |
| `GET /api/libraries/{id}/shelves?by=author\|artist\|studio\|collection\|series&sort=&q=&letter=&offset=&limit=` | the library as shelves: `blocks`, each with its `parts` and their cards. Without `by`, the way of the library (server 3.0.1) |
| `GET /api/groups/{id}` | the page of a folder that is a collection: its series, its books on their own, its years and its people |
| `GET /api/people/{id}/shelves` | the shelves of a person, in each library |
| `GET /api/series/{id}`, `GET /api/items/{id}` | a series, a book. `alone`: the series is only the cover of one book, open that one. `form`: `series`, `saga` or `trilogy` |
| `GET /api/series/{id}/episodes?q=&order=newest\|oldest&show=all\|new\|started\|done&offset=&limit=` | the episodes of a podcast, 100 at most at a time: `item`, the first words of its `summary`, `publishedAt`, `rating`, `people` |
| `PUT /api/items/{id}/aside`, `DELETE /api/items/{id}/aside`, `GET /api/me/aside` | takes a book out of *Continue* and puts it back, and lists those that are out. Its place in the book does not change, and it comes back by itself when it is read further (server 3.0.3) |
| `PUT /api/me/preferences/changes` | only the settings that change, `{ "theme": "ocean", "reader": { "key": "value" } }`; a `null` in `reader` takes that one away (server 3.0.3) |
| `GET /api/logos` | the logos that plugins bring, without an account, like `GET /api/themes` (server 3.0.3) |
| `GET /api/peek/item/{id}`, `GET /api/peek/series/{id}` | about a book or a series, for a preview: the summary, or for a book without one that of its series (`about`), the age, the people, the year, the volumes, and `next`, the one to open (server 3.0.1) |
| `GET /api/items/{id}/following?way=newer\|older` | the episode after this one |
| `GET /api/search?q=` | search: `series`, `items` and `people`, the folders that are a collection or a studio in `groups`, and in `themes` what only its genres or keywords say (the last two since server 3.0.1) |
| `GET /api/items/{id}/about`, `GET /api/series/{id}/about` | its people, its series of books, the same book in other forms, and the credits of its pictures and texts (server 2.2) |
| `GET /api/items/{id}/editions` | the editions that the sources know |
| `GET /api/people?role=author\|artist\|narrator\|guest&sort=name\|books&q=&offset=&limit=`, `GET /api/people/{id}` | the people, and one of them with their books |
| `GET /api/series/{id}/theme`, `GET /api/items/{id}/theme` | the music of the page. The address is in `theme`, in the series or the book |
| `GET /api/sources` | the sources that this server asks, with their terms |
| `GET /img/{key}/{width}` | a cover |
| `GET /api/items/{id}/pages/{n}?w=` | a page of a comic |
| `GET /api/items/{id}/file` | the file |
| `GET /api/items/{id}/epub` | why an EPUB cannot be opened, or `null` when it can |
| `GET /api/items/{id}/epub/{version}/{path}` | one file of an EPUB |
| `GET /api/items/{id}/tracks/{i}` | a track of an audiobook |
| `GET`, `PUT`, `DELETE /api/items/{id}/progress` | where the person is. `ago`: the seconds since then, for a place that was kept without a connection |
| `GET /api/me/progress?ids=1,2,3` | the places in several books at once |
| `GET /api/series/{id}/volumes` | every book of a saga in its order: `number`, `title`, `year`, and `itemId` for those that are here |

## Your reading

Always about the person who asks. There is no route that gives the reading of somebody else, not even to an administrator (server 4.1).

| | |
|---|---|
| `PUT /api/items/{id}/state` `{state}` | `want`, `reading`, `paused`, `dropped`, `finished` or `unread` |
| `GET /api/items/{id}/journal` | the readings, the sittings and the stars of a book |
| `GET /api/me/wanted` | the books to read |
| `GET`, `POST /api/me/reads`, `PUT`, `DELETE /api/me/reads/{id}` | the history: one line for each time that a book was read. An old one can be added |
| `GET`, `POST /api/me/sessions`, `PUT`, `DELETE /api/me/sessions/{id}` | the sittings: when, how long, from where to where |
| `GET`, `PUT`, `DELETE /api/me/journal`, `GET /api/me/journal/export` | whether it is kept, stop it, erase it all, take it away |
| `GET`, `POST /api/items/{id}/marks` | passages, notes and bookmarks of a book |
| `GET /api/me/marks`, `PUT`, `DELETE /api/me/marks/{id}`, `POST …/many`, `GET …/export`, `POST …/import` | all of them, in one place |

## Find

`GET /api/find` answers to any mix of filters, in the libraries that the account can see (server 4.1): `lib`, `kind`, `genre`, `tag`, `author`, `artist`, `narrator`, `publisher`, `language`, `origin`, `status`, `age`, `format`, `state`,
`missing`, `from` and `to` (years), `minPages`, `maxPages`, `minHours`, `maxHours`, `rating`, `days`, `holes`, `own`. `|` means *or*: `genre=Fantasy|Horror&state=unread&minPages=300`.

| | |
|---|---|
| `GET /api/find/choices`, `GET /api/find/genres` | what there is to choose from, with how many of each |
| `GET /api/find/table?sort=`, `GET /api/find/export?file=csv\|json` | the books as lines, for the table or for a file |
| `POST /api/find/act` `{do, series, items}` | marks several books at once: `read`, `unread`, `want` or `unwant` |
| `GET /api/find/zip?series=&items=` | several books in one file, for those who may download |
| `GET /api/items/{id}/like`, `GET /api/series/{id}/like` | what looks like it |
| `GET /api/isbn/{isbn}` | is this book here? For the camera |
| `GET /api/items/{id}/text/{page}`, `…/find?q=`, `…/outline` | the words of a PDF or a DjVu |

## Metadata

The same routes exist under `/api/admin/series/{id}` and `/api/admin/items/{id}`.

| Action | |
|---|---|
| Identify | `POST …/identify` `{name, year, author, ids: {isbn, audible, anilist…}, provider, language}`. On a series of books, `saga: true` looks for the series itself |
| Take a result | `POST …/metadata/apply` `{provider, externalId, also: [{provider, externalId}], language}`, with `saga: true` for a result of that search |
| Refresh | `POST …/metadata/refresh?mode=missing\|replaceAll&images=true` |
| External ids | `PUT …/ids` `{"anilist": "105778", "isbn": ""}` (empty removes it) |
| Who has pictures | `GET …/images/sources` : the words to begin with, other titles, and the sources with the kinds of pictures they have |
| Look for pictures | `GET …/images/search?source=openlibrary&kind=cover\|backdrop\|banner\|poster&title=&author=&lang=fr`. One source at a time. `busy: true` when it did not answer |
| Take a picture | `POST …/images/remote` `{url, kind, provider, externalId, author, license, licenseUrl, page}`. With `externalId`, the full size is taken from that entry. `GET …/images/remote` lists what the known numbers have |
| A picture from a book | `GET /api/admin/items/{id}/pictures` lists what is inside, `POST …/images/book` `{itemId, page or path, kind, crop: [left, top, width, height]}` takes it. Without `page` or `path`: the cover of that book. `crop` goes from 0 to 1 |
| Send a picture | `POST …/art/{cover\|backdrop\|banner\|poster}`, a form with `file`, and `author`, `license`, `licenseUrl`, `page` if you wish |
| Who made it | `PUT …/people` `{authors: [{name, ids}], artists: […], narrators: […], guests: […]}`. A part that is not sent is left as it is. `ids` comes from the search below |
| Authors that the title suggests | `GET …/people/suggest` |
| Music of the page | `POST …/theme`, a form with `file`; `DELETE …/theme`, with `?folder=true` to take the one of the folder again |
| Compare | `POST …/metadata/compare` `{provider, externalId}`: field by field, what is here and what the source says. `metadata/apply` then takes `fields`, only those |
| Forget everything | `DELETE …/metadata`: everything that was written, found or chosen is forgotten, the file is read and identified again. On a series, `?books=true` for its books too |
| Forget some fields | `POST …/metadata/forget` `{fields, books, hand, look, sure}`. Without `sure: true`, only the count of what would change. `hand`: also what was written by hand. `look`: look for them again |
| Somebody out, or another name | `POST …/people/change` `{do: "remove" or "replace", name, fields, by, books, sure}`, and `/api/admin/groups/{id}/people/change` for a collection. Without `sure: true`, only the count |
| Join two pages | `POST /api/admin/series/{id}/merge` `{into}` |
| The entries to look at | `GET /api/admin/libraries/{id}/metadata/review?what=&offset=`, `POST /api/admin/metadata/bulk` for several at once |
| Edit | `PUT …` with the fields to change. For a book: `title`, `saga`, `sagaNumber`, `number`, `summary`, `lockedFields`… The entry is then `custom`, and nothing automatic changes it; `custom: false` hands it back |
| Sagas on the server | `GET /api/admin/sagas?kind=book\|audiobook\|comic\|manga`: `name`, `books`, `volumes`, `authors` |
| Make or change a saga | `GET /api/admin/sagas/books?series=&q=`: the books that could be in it. `POST /api/admin/sagas/books` `{name, books: [{id, number}]}`; an empty name takes them out. Answers `{series, pages}`: the page where the first one is now, and how many pages were made |

| People | |
|---|---|
| Correct | `PUT /api/admin/people/{id}` `{name, summary, born, died, ids: {wikidata, openlibrary}}` |
| Search | `GET /api/admin/people/search?q=` : those who are here, and those the sources know |
| Say who it is | `POST /api/admin/people/{id}/identify` `{name, ids}` |
| Look again | `POST /api/admin/people/{id}/refresh` |
| Portrait | `POST` (a form with `file`) or `DELETE /api/admin/people/{id}/portrait` |
| Books held twice | `GET /api/admin/metadata/doubles` |
| Picture sources of the server | `GET /api/admin/metadata/images/sources`, `PUT /api/admin/metadata/images/order` `{kind, providers}`. An empty list: automatic |
| Ratings | `POST /api/admin/metadata/ratings/search` looks again for everything that has none. `GET /api/admin/metadata/engine` says where it is, in `ratings` |

## Podcasts

| Action | |
|---|---|
| Subscriptions | `GET /api/podcasts?library=`, `GET /api/podcasts/{id}` with the episodes of the feed |
| Everything a feed has | `GET /api/podcasts/{id}/episodes?q=&show=all\|missing\|here\|waiting&order=newest\|oldest&offset=&limit=`, 200 at most at a time, with `counts` |
| Pictures | `GET /img/episode/{id}/{width}`, `GET /img/feed/{id}/{width}`: 200 or 400 pixels wide |
| Read the feed now | `POST /api/podcasts/{id}/check` |
| Download, cancel or delete episodes | `POST /api/podcasts/{id}/episodes` `{ids, action}`, with `download`, `cancel` or `delete` |
| Subscribe | `POST /api/podcasts` `{url, libraryId, mode, latest, keep}`, and `seriesId` for a show that is there already |
| Move a subscription to a show of the library | `POST /api/podcasts/{id}/attach` `{seriesId}` |
| Unsubscribe | `DELETE /api/podcasts/{id}`; `?files=true` erases the episodes that it downloaded |

## Folders and shelves

| Action | |
|---|---|
| What the folders mean | `GET /api/admin/libraries/{id}/layout`, `PUT` the same: `{levels: ["author", "series"], folders: {"Old": "pass"}, names, smart, collections, people, loose: "alone" or "series", audio: "auto", "folder" or "file", classic}` |
| Try it | `POST /api/admin/libraries/{id}/layout/try`, the same body: the folders with their role, and what would be `made`, `changed` and `gone`. Nothing is done |
| One folder | `PUT /api/admin/libraries/{id}/layout/folder` `{path, role}` |
| Go back | `POST /api/admin/libraries/{id}/layout/back/{id of one in "before"}` |
| How it is shown | `GET`, `PUT /api/admin/libraries/{id}/view`, `POST …/view/try`, and `PUT …/view/maker` for one author, studio or collection |
| A collection | `PUT /api/admin/groups/{id}` `{name, summary}`, `POST` or `DELETE /api/admin/groups/{id}/cover` and `…/backdrop` |

## Deleting

| Action | |
|---|---|
| What would go | `GET /api/admin/items/{id}/files`, `GET /api/admin/series/{id}/files` |
| Delete with the files | `DELETE /api/admin/items/{id}?expect=`, `DELETE /api/admin/series/{id}?expect=`. `expect` is the number of `files` of the answer above: 409 when it is not the same any more. `&others=true` also erases what else is in the folder, `&unsubscribe=false` keeps the subscription |

## Other apps

`/opds` is an OPDS 1.2 catalog, with page streaming (PSE). `/koreader` speaks the progress sync of KOReader. `/api/v1` and
`/api/v2` answer like a Komga server, for the extension of Mihon. The first and the last take a name and a password (Basic).
[How to use them](other-apps.md).

## People

| Action | |
|---|---|
| My picture | `POST /api/me/avatar` (a file), `PUT /api/me/avatar` `{"owl": "owl:wizard-blue-night"}`, `DELETE /api/me/avatar` (back to the usual owl) |
| Someone's picture, as an image | `GET /api/users/{id}/avatar` |

## Quick sign-in

| Action | |
|---|---|
| A new device shows a code | `POST /api/auth/quick` → `{code, secret, seconds}`, then `POST /api/auth/quick/check` `{secret}` every 2 seconds: `{waiting: true}`, then the same answer as a sign-in |
| ...and someone approves it | `GET /api/me/quick/device/{code}` → `{device}`, `POST /api/me/quick/approve` `{code}` |
| The code of my account | `POST /api/me/quick/code` → `{code, seconds}` |
| ...typed on a new device | `POST /api/auth/quick/use` `{code}`: the same answer as a sign-in |

A code works once, for 5 minutes (an account) or 10 (a device).

## Administration

An API key that can only look is refused (403) for everything that writes, and a key without the administration for all of this.

Under `/api/admin`: libraries, scans, settings, people and their rights, API keys, plugins (`/plugins/installed`, `/updates`, `/upload`, `/link`,
`/catalog`, `/install`, `/repositories`) and the system (`/system/info`, `/paths`, `/restart`).

Since server 4.1: `/invites`, `/changes` (who changed what), `/tasks` (the work in the background), `/observatory` (`?range=day|week|month|year`), `/care` (state, doubles, names, chapters),
`/files` (the tools that change files: `look` before `do`, and `undo`), `/quay`, and `/accounts/{id}/devices`. Books are sent to the quay with `PUT /api/quay/file`, by those who may add some.
