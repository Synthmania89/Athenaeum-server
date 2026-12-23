<img src="logo.webp" width="120" align="right" alt="">

# Athenaeum Discord

What you read and listen to, on your Discord profile: the cover, the page, the chapter, the time.

- **Nothing to install, nothing to leave open.** The server does it, not a program on a computer. So it also shows what you read on your
  phone, in KOReader or in Mihon.
- **Each person links their own account**, with a code and one click on Discord. Nobody is shown before that.
- **It follows you.** The card comes when you open a book, changes with the page or the chapter, says *Paused*, says *Just finished*, and goes
  when you close the book or fall asleep on it.
- **Seven styles**: classic, detailed, minimal, playful (*Just one more chapter…*, after midnight), achievements, mysterious, and your own, with
  some twenty words to use: `{name}`, `{place}`, `{chapter}`, `{left}`, `{month}`… In nine languages.
- **The cover, whole.** Discord cuts pictures into squares: here the cover is laid on its own blur, framed in gold, full frame, or gives its
  place to an owl.
- **A bar for audiobooks**, where the voice really is, whatever the speed. A clock for pages, or a bar if you like.
- **Two buttons**, to choose from: the page of the book on a public site, the book on this server, or a link of yours.
- **What stays private**: kinds, libraries, one series (*Hide from Discord*, on its page), 18+ (never shown, or as a secret card), and a switch
  for everything.

You see the card change as you choose.

## Setting it up

An administrator does this once: **Administration › Plugins**, then **Configure** on the card of the plugin (or, in the menu under your
picture, **Discord**).

1. On [discord.com/developers](https://discord.com/developers/applications), **New Application**. Its name is what friends see.
2. Page **OAuth2**: turn on **Public Client**, and save.
3. Page **Discord Social SDK › Getting Started**: fill in the short form.
4. Page **General Information**: copy the **Application ID** into the plugin.

The Application ID is public. The plugin never asks for a *Client Secret*, a *Bot Token*, or anybody's password: do not give them to it, or
to anyone.

Then each person: **My profile › Linked accounts** › *Link my Discord account*.

## Where the covers come from

Discord fetches pictures by itself, so they must be on the Internet:

- **your server**, when it has a public https address. The address of a cover is signed: nobody can go through your library with it. But
  curious people can read the address of your server in the picture, and in the *Open in this server* button;
- **Open Library**, for a book with an ISBN, when your server is not public;
- otherwise, **an owl**.

*Covers and access*, in the same page, chooses one of them.

## Good to know

- Discord made this way of showing a card for the games that use its Social SDK. It works for any application, but Discord does not describe it
  in its public documentation and could change it. If the cards stop one day, that is where to look.
- It was tested against a stand-in that imitates Discord and refuses what Discord refuses. Tell us how the real one behaves for you.
- What leaves your server: the texts and pictures of the card, to Discord, for the people who linked their account. Nothing else, to nobody else.
- Discord has no word for *reading*: a book is *watched*, an audiobook is *listened to*. You can choose another verb.
