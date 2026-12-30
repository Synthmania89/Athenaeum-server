<img src="logo.webp" width="120" align="right" alt="">

# Athenaeum Kobo

A Kobo e-reader takes its books from Athenaeum as it does from its own shop, and brings back the page, the time and the passages.

<img src="../../docs/images/kobo.webp" alt="The page of a Kobo: its shelves, what it does with passages, and what it receives">

- **Shelves that fill themselves**: what you want to read, what you are reading, what arrived this month, or any filter of *Explore*. Each one becomes a collection on the device.
- **One book, one press**: *Send to my Kobo*, in the ⋮ of a book.
- **Both ways**: the page, the minutes, the highlights and the notes. Go on in the browser, and the Kobo opens there.
- **The Kobo shop** goes on working beside it, or is left out.
- Each person connects their own, up to a few of them. A device that is lost is removed with one press: its address opens nothing any more.

**To connect one**

1. *My profile › My account › Linked accounts › My Kobo*, then **Add a Kobo**. Keep the page open: the address is shown once.
2. Plug the Kobo into a computer. In its hidden folder `.kobo/Kobo`, open `Kobo eReader.conf` with a text editor. Keep a copy of it.
3. Under `[OneStoreServices]`, replace the line that begins with `api_endpoint=` by the one that Athenaeum gives.
4. Unplug it, and synchronise. To go back, put the old line again.

EPUB books, and those that Athenaeum turns into EPUB (MOBI, AZW3, FB2, TXT). The device must be able to reach the server: at home by its address, or from anywhere with https. The address in that line opens
your books without a password: do not give it to anybody.

It needs Athenaeum Server 4.1 or later, and comes from the catalogue: **Administration › Plugins**.
