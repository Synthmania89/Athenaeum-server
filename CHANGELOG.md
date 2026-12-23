# Changes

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
