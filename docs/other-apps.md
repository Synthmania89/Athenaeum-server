# Your library in other apps

You have a favourite reader already? Keep it. Athenaeum opens its shelves to it, with the same name and the same password as
in the browser.

| App | What it does here | Address |
|---|---|---|
| [Mihon](#mihon) (Android) | Manga and comics, page by page. Read chapters come back here. | `http://your-server:8100` |
| [KOReader](#koreader) (e-readers, Android, Linux) | Books and comics, and the same page on every device. | `http://your-server:8100/opds` and `…/koreader` |
| [Moon+ Reader, Librera, Panels and others](#any-opds-reader) | Browse, download, and for some of them read comics page by page. | `http://your-server:8100/opds` |

Your own addresses are in **My profile › Other apps**, ready to copy. If your server is under a path, such as
`https://example.com/books`, the path is part of them.

Each person sees their own libraries, and 18+ content only if they may. The administrator can close this access for
everybody in **Administration › Settings › Open the library to other apps**.

> **From outside your home, use https.** These apps send your name and password with every request. Behind a
> [reverse proxy](server.md#behind-a-reverse-proxy) with https, they are safe; in plain http on the Internet, they are not.

## Mihon

1. In Mihon, *Browse › Extensions*, install **Komga**. It comes from a repository of extensions, which you add in Mihon's
   settings.
2. Open its settings: the address of your server, your name, your password.
3. The libraries of comics and manga appear in *Browse › Sources*.

To have what you read marked here, add a series to your Mihon library, open its *Tracking*, and turn on **Komga**. It signs in
by itself.

## KOReader

**The books.** *Search* (the magnifying glass) *› OPDS catalog › +*. Give the address that ends with `/opds`, your name and
your password. Open a folder, tap a book, *Download*. Comics can also be read from there without downloading them.

**The same page everywhere.**

1. Once, in a browser: **My profile › Other apps**. If a password is asked for there, type yours. KOReader sends it in
   a form of its own, and the server must have prepared it.
2. In KOReader, open a book: *Tools › Progress sync › Custom sync server*, and give the address that ends with `/koreader`.
3. *Register / Login › Login*, with your name and your password. Do not register: your account exists already.
4. *Push progress* sends your page, *Pull progress* asks for it. *Automatically keep documents in sync* does both.

The book is recognized by what is inside the file (*Document matching method: Binary*, the usual setting) or by its name. A
file that you downloaded from Athenaeum always matches. After a page or two in the browser, KOReader opens at the same
paragraph, and the browser at the page where KOReader stopped.

## Any OPDS reader

Look for *Catalog*, *Network library* or *OPDS* in the app, and add the address that ends with `/opds`. If your app has no
box for the name and the password, it will ask when it opens.

The catalog has what you are reading, what is new, each library, and a search. Audiobooks and podcasts are not in it: OPDS
was made for reading.

## When it does not work

| | |
|---|---|
| "Unauthorized", or the password again and again | Your name as on the sign-in page, and your password from here. If you come in through a portal and have no password here, ask your administrator to give you one. |
| After several wrong passwords, everything is refused | The account rests for a quarter of an hour. Correct the password in the app first. |
| "Not found" | The administrator closed this access, or `/opds` is missing at the end of the address. |
| KOReader says that there is no progress | The book has to be the same file, or have the same name. |
