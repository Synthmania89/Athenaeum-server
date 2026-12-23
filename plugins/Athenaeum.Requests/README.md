<img src="logo.webp" width="120" align="right" alt="">

# Athenaeum Requests

Ask for a book, an audiobook or a comic that is missing.
[Shelfarr](https://github.com/Pedro-Revez-Silva/shelfarr) or Readarr looks for it.

- A **Requests** page, in the menu: search, your requests, and for administrators everyone's requests and the connections. When
  a search in the library finds nothing, the books that can be asked for show up by themselves.
- Requests of members wait for an administrator, unless you turn that off.
- Athenaeum follows the download. When the book arrives, the library updates itself and the person who asked is told, with a
  button to open it.
- **Shelfarr can use Athenaeum as its library**: it then knows what you already have. It can
  read and ask for a scan, never delete.

**Setting it up**: Administration › Plugins › Athenaeum Requests › Settings. Give the address and key of Shelfarr, of Readarr,
or of both. If they run in Docker, tell the plugin which folder of theirs is which folder here.

It was tested with a real Shelfarr. Readarr has only been tried against a stand-in that imitates it: tell us how yours behaves.
