# Changes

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
