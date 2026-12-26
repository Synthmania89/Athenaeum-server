<img src="logo.webp" width="120" align="right" alt="">

# Athenaeum Requests

Ask for a book, an audiobook, a comic or a manga that is missing, and follow catalogues and web comics like podcasts.

- A **Requests** page, in the menu: search, your requests, and for administrators everyone's requests, the subscriptions and the
  connections. When a search in the library finds nothing, what can be asked for shows up by itself.
- Requests of members wait for an administrator, unless you turn that off.
- Athenaeum follows the download. When it arrives, the library updates itself and the person who asked is told, with a
  button to open it.

Needs Athenaeum Server 2.8.0.

## Subscriptions

<img src="../../docs/images/requests-subscriptions.webp" alt="The Subscriptions page: two that are followed with what they brought, and three to begin with">

*Requests › Subscriptions*, for administrators. Give the address of an **OPDS catalogue**, or of an **RSS or Atom feed**: browse it,
take one book, or follow the list. For each subscription you choose the library, how often to look, how many to begin with, and the
words that a title must have.

- EPUB, PDF, CBZ, CBR, CB7 and audiobooks are put in the folder of the library that you chose.
- The pictures of a web comic become a `.cbz` that the reader opens like any other, with its title, its number and its date.
- To begin with: [Pepper&Carrot](https://www.peppercarrot.com), [xkcd](https://xkcd.com), [Standard Ebooks](https://standardebooks.org)
  (its catalogue is for its patrons) and [Project Gutenberg](https://www.gutenberg.org).

## Free books

With *Requests › Connections › Books in the public domain*, a search also finds the books of **Project Gutenberg** and the audiobooks of
**LibriVox**. They are free, and arrive at once. They are in the public domain in the United States: elsewhere the term may be longer, and
it is up to you to check.

## The applications that you already use

| | Looks for | What it needs |
|---|---|---|
| [Shelfarr](https://github.com/Pedro-Revez-Silva/shelfarr) | Books, audiobooks, comics | Its address and key |
| Readarr | Books, audiobooks | Its address and key |
| [Kapowarr](https://github.com/Casvt/Kapowarr) | Comics | Its address and key. It wants a ComicVine key in its own settings. |
| [Mylar3](https://github.com/mylar3/mylar3) | Comics | Its address and key. Have it want every issue of a new series. |
| [Suwayomi](https://github.com/Suwayomi/Suwayomi-Server) | Manga | Its address, its name and password if it has some |
| [Uchiyomi](https://github.com/AngeloSha/uchiyomi) | Manga | Its address and a token with the *write* right |
| [KamiYomu](https://github.com/KamiYomu/KamiYomu) | Manga | Its address, its name and password if it has some |

The series is asked for here, and the application takes care of it, with the sources that **you** gave it. This plugin contains none:
use them for what you own or have the right to copy.

- **Shelfarr and Readarr**: Administration › Plugins › Athenaeum Requests › Settings. If they run in Docker, tell the plugin
  which folder of theirs is which folder here.
- **The others**: Requests › Connections › Connect.
- **The folder where the application writes must be the folder of a library** of Athenaeum, or be inside one. That is how what arrives
  shows up.
- **Shelfarr can use Athenaeum as its library**: it then knows what you already have. It can read and ask for a scan, never delete.

## Tested, and not

Shelfarr, Kapowarr and Mylar3 were tested for real. Readarr, Suwayomi, Uchiyomi and KamiYomu have only been tried against stand-ins
written from their code, and so have Project Gutenberg, LibriVox, Pepper&Carrot, xkcd and Standard Ebooks, which our test machine
cannot reach. Tell us how yours behaves.
