<!--
title: Looking after Athenaeum
subtitle: How to change it, publish it, repair it and help it grow
for: For Synthmania, and for everybody who gives a hand
paper: a4
contents: Contents
chapter: Chapter
alerts: Note, Good to know, Important, Careful, Danger
-->

# Looking after Athenaeum

This guide is for the person who keeps the project, and for those who help. It says where everything is, what can be changed, how a
version is published, how a plugin is made and drawn, and what to do when something breaks. No need to know how to program for most of it.

The same guide, made to be printed: [Athenaeum-guide.pdf](Athenaeum-guide.pdf).

<!-- owl: welcome, hue: 268 -->
## Everything on one page

| I want to… | Do this | Chapter |
|---|---|---|
| Correct a sentence on the project's page | on GitHub, open `README.md`, the pencil, **Commit changes** | [Change something](#change-something) |
| Publish a new version of the server | `publish.cs version 2.8.4`, write the changelog, **Run workflow**, read the draft, **Publish** | [Publish the server](#publish-the-server) |
| Publish only a plugin | `publish.cs plugin Athenaeum.Requests`, drop four files in the release | [Publish a plugin](#publish-only-a-plugin) |
| Make `SHA256SUMS.txt` again | `publish.cs sums` | [The two lists](#the-two-lists) |
| Know whether what is published is right | `make.cs check https://github.com/Synthmania89/Athenaeum-server` | [The two lists](#the-two-lists) |
| Start a plugin | unzip `Athenaeum-plugin-template.zip`, `make.cs name "Its name" "Your name"` | [Make a plugin](#make-a-plugin) |
| Draw its logo | open `artwork/logo-maker.html` | [Logos and mascots](#logos-and-mascots) |
| Undo something | **Revert** | [When something breaks](#when-something-breaks) |
| Take back a bad version | tick **Set as a pre-release** on its page | [When something breaks](#when-something-breaks) |

### Seven rules that avoid most trouble

1. **Get the latest version before you start**, and publish your change the same day. Two old copies are where conflicts come from.
2. **Wait for the green tick.** Each change is built by GitHub. Green: it works. Red: repair it before anything else.
3. **A number is used once.** What is published under 2.8.3 is 2.8.3 for good. Something new in the server is 2.8.4.
4. **The zip, its version and `manifest.json` go together.** One of the three alone is an update that nobody sees, or that is refused.
5. **Never put a secret in the project**: a key, a password, a token. What was public for one minute is public for ever.
6. **Read the draft before you publish.** Until then, nobody sees it, and it can be made again.
7. **Back up what GitHub does not have**: the signing key of the Android app, above all.

<!-- owl: scholar, hue: 220 -->
## How it all fits together

The project lives in three places. You change it on your computer, GitHub keeps it and builds it, and people's servers come to read what is new.

```mermaid
flowchart LR
  A["Your computer<br>commit, push"] --> B["GitHub<br>branch main"]
  B --> C["Build<br>at each push"]
  B --> D["Release<br>Run workflow"]
  D --> E["The release<br>you publish"]
  E --> F["Servers<br>Update"]
  E --> G["Docker<br>by itself"]
```

### The folders

| Folder | What is in it | In |
|---|---|---|
| `src/AthenaeumServer` | the server: accounts, libraries, scanner, pictures, reading, sources of metadata | C# |
| `src/Athenaeum.Plugins` | what a plugin may use. One file, with comments | C# |
| `web` | everything that people see in a browser | TypeScript, React |
| `web/src/i18n` | the nine languages | text |
| `plugins` | our plugins, a folder for each | C#, JavaScript |
| `templates/BlankPlugin` | the plugin to start from | C#, JavaScript |
| `apps/android`, `apps/desktop` | the Android app; the Windows and Linux app | Kotlin; Rust |
| `tests/AthenaeumServer.Tests` | checks that start a real server with small books, and look at what it makes of them | C# |
| `deploy` | how installers are made, and the tools of this guide | scripts |
| `docs`, `README.md` | the guides and the project's page | text |
| `artwork` | pictures given by people, and the logo maker | pictures |
| `.github/workflows` | what GitHub does by itself | YAML |
| `CHANGELOG.md` | what is new, version by version. It becomes the notes of each release | text |

### What GitHub does by itself

In the tab **Actions**:

| Name | When | What it does | Lasts |
|---|---|---|---|
| **Build** | at every change | builds everything, then installs it on a real Windows and a real Linux, new and over the version before | 7 min |
| **Release** | when you press *Run workflow* | makes every installer, app and plugin, `manifest.json`, `SHA256SUMS.txt`, and a draft release | 8 min |
| **Docker** | when you publish a release | makes the Docker image, tries it, puts it online | 2 min |
| **CodeQL** | at every change | looks for security mistakes in the code | 6 min |
| **Dependabot** | from time to time | proposes newer versions of the libraries that we use | |

<!-- owl: bee, hue: 200 -->
## Get your computer ready

To correct a text, a browser is enough: skip this chapter. To build, publish a plugin or change the code, install these once. On Windows, in
**PowerShell**:

```powershell
winget install Git.Git
winget install GitHub.GitHubDesktop
winget install Microsoft.DotNet.SDK.10
winget install OpenJS.NodeJS.22
winget install Microsoft.VisualStudioCode
```

| Tool | Needed for |
|---|---|
| Git and GitHub Desktop | getting the project and sending your changes |
| .NET 10 SDK | the server, the plugins, and the tools `publish.cs` and `make.cs` |
| Node.js 22 | the interface, `web` |
| Visual Studio Code | opening the files. Any editor will do |

Close PowerShell, open it again, and check:

```powershell
dotnet --version
node --version
```

The first says 10 and something, the second v22 and something.

> [!NOTE]
> Windows may refuse `npm` with *running scripts is disabled on this system*. Once and for all:
> `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned`, then answer yes.

**Get the project.** In GitHub Desktop: **File › Clone repository**, `Synthmania89/Athenaeum-server`, and a folder such as `C:\Athenaeum-server`.
Or in PowerShell:

```powershell
git clone https://github.com/Synthmania89/Athenaeum-server C:\Athenaeum-server
```

**See it run.** Make a folder `C:\Athenaeum-try` with a file `athenaeum.json` in it:

```json
{ "Urls": "http://localhost:8200", "Athenaeum": { "DataDir": "C:\\Athenaeum-try\\data" } }
```

Then, in the folder of the project:

```powershell
cd web
npm ci
npm run build
cd ..
dotnet run --project src/AthenaeumServer -- --config C:\Athenaeum-try\athenaeum.json
```

Open **http://localhost:8200**. Stop it with Ctrl+C.

> [!WARNING]
> Always give `--config` when you try something. Without it, on a computer where Athenaeum is installed, the copy that you try would open the real library.

<!-- owl: reader, hue: 34 -->
## Change something

### In the browser, for a text

Open the file on GitHub, press the **pencil**, change it, press **Commit changes**, say in a few words what you did. That is all. To add a picture:
open the folder, **Add file › Upload files**.

### On your computer, for the rest

1. **Get what is new.** GitHub Desktop: **Fetch origin**, then **Pull origin**. Or `git pull`.
2. **Change** the files.
3. **Try**, as in the chapter before. `dotnet test tests/AthenaeumServer.Tests` checks folders, sagas, corrections and rights in half a minute; GitHub does it again
   by itself. A plugin: build it and install its zip on a server that is not the one of the family.
4. **Commit.** In GitHub Desktop, look at each file on the left: red is what goes away, green is what comes. Nothing there surprises you? Write one line,
   *Commit to main*.
5. **Push origin.**
6. **Look at the tick**, next to the name of your change, on the page of the project. A yellow dot: it is being built. A green tick: good. A red
   cross: [here is what to do](#the-build-is-red).

The same with commands:

```powershell
git pull
git add -A
git commit -m "The search finds authors without their accents"
git push
```

**A good line** says what changes for people: *Podcasts: the search finds the hosts too*. Not *fix*, nor *update*.

### Something big: on a branch

A branch is a copy of the project where nothing you do can hurt. In GitHub Desktop: **Branch › New branch**. Work on it as usual, push it, then
**Create Pull Request**. GitHub builds it. Once green, **Merge**.

A branch whose name starts with `try/` also gives you all the installers, to try them, without a release: *Actions › Release*, open the run, and
the files are at the bottom of its page.

<!-- owl: coffee, hue: 12 -->
## What you may change

Three colours, as at a crossroads.

### Green: go ahead

| To change | Open |
|---|---|
| The project's page | `README.md` |
| The guides | `docs/*.md` |
| A sentence of the interface, in a language | `web/src/i18n/<language>.ts`: on the left the French of the code, on the right yours |
| A sentence of a plugin | `web/words/<language>.json`, in its folder. `node deploy/tools/i18n/plugins.mjs` says what is missing |
| The pictures of the guides | `docs/images`: same name, same shape |
| The logo of a plugin | `logo.webp`, in its folder, 320 by 320 |
| The name, text and changelog of a plugin | `plugin.json`, in its folder. `texts` holds the other languages |
| The notes of the next version | `CHANGELOG.md` |

### Orange: try it before you send it

| To change | Open | Mind |
|---|---|---|
| The colours of a theme | `web/src/themes.ts` | the `id` never changes: people chose it |
| A French sentence of the interface | the file of `web/src` where it is, `t('…')` | the French is also the key of the other languages: change it there too. `node deploy/tools/i18n/collect.mjs` says what is missing |
| A plugin | its folder | raise `<Version>`, or no server sees it |
| The numbers of the installers | `publish.cs version …` | not by hand |
| The pictures of the logo and of the owls | `deploy/tools/logo` | [see how](#owls-made-by-the-code) |
| The steps of the workflows | `.github/workflows` | a branch `try/…` first |

### Red: only if you know why

| | Why |
|---|---|
| The `guid` of a plugin | it is how servers know it. Another one makes another plugin |
| `Data/Migrations`, in the server | they change people's databases. One that was published is never touched again; a new one is added |
| `Auth`, in the server, and all that checks rights | a mistake there opens the library of a family to everybody |
| The names of the addresses `/api/…` and of the settings | the apps, the plugins and other programs use them |
| `Contracts.cs`: taking something away | plugins that use it stop. Adding is fine |
| The signing key of the Android app | with another one, no phone can update the app |
| `LICENSE` | the work of others is in there, under that licence |

<!-- owl: astronaut, hue: 246 -->
## Publish the server

When something changed in the server, the interface, an installer or an app. If only a plugin changed: [next chapter](#publish-only-a-plugin).

### Which number

| Change | From 2.8.3 to |
|---|---|
| Repairs, small things | 2.8.4 |
| Something new | 2.9.0 |
| Things that stop working as before | 3.0.0 |

### Step by step

**1. Everything is sent**, and the last tick is green.

**2. Write the number everywhere.** In the folder of the project:

```powershell
dotnet run --file deploy/publish.cs version 2.8.4
```

It changes every file that holds the number, and opens a part `## 2.8.4` at the top of `CHANGELOG.md`.

**3. Write the changelog.** First a sentence, then *New*, then *Fixed*. Write for people who read books, not for those who write code: what they will
see, where, and what was wrong. This text becomes the notes of the release.

**4. Commit and push**: `2.8.4: what it is about`. Wait for the green tick.

**5. Make the files.** On GitHub: **Actions › Release › Run workflow › Run workflow**. Eight minutes later, a **draft** is in **Releases**.

**6. Read the draft.** The number, the notes, and about thirty files: one `setup.exe`, nine `.msi`, one `.deb`, one `.run`, the apps, the zips of the
plugins, `manifest.json`, `SHA256SUMS.txt`.

**7. The Android app.** `Athenaeum-…-android.apk` is there by itself if [the key is in the secrets](#let-github-sign-it). If not, press the
pencil and drop your `.apk` in.

**8. Try the installer** on a computer, over the version before.

**9. Publish release.** Servers see it within twelve hours, or at once with the button of their dashboard. The Docker image is made by itself.

**10. Check.**

```powershell
dotnet run --file templates/BlankPlugin/make.cs check https://github.com/Synthmania89/Athenaeum-server
```

Did you add the `.apk` by hand? It is not in the list of checksums: [make the list again](#sha256sumstxt).

> [!TIP]
> Something wrong in the draft? Correct it, push, and run the workflow again: the draft is thrown away and made anew. A release that is **published** is
> another matter: running the workflow replaces its files, but not its notes. For the server, prefer the next number.

<!-- owl: listener, hue: 178 -->
## Publish only a plugin

A plugin has its own number. It can come out as often as you like, in the release of the server that is there already.

**First**, in the folder of the plugin: raise `<Version>` in its `.csproj`, and write what is new in `changelog`, in `plugin.json`, and in the languages of `texts` (one without its `changelog` shows the English one). Commit, push, green tick.

### The short way: one command, four files

```powershell
dotnet run --file deploy/publish.cs plugin Athenaeum.Requests
```

It builds the plugin, takes the lists that are published, changes only the lines of that plugin, and puts everything in `dist\upload`. It ends with what to do,
with the address of the page:

1. open the release, the pencil **Edit**;
2. take away the old zip, `manifest.json` and `SHA256SUMS.txt`, with the cross next to each;
3. drop in everything that is in `dist\upload`;
4. **Update release**.

Several plugins? Name them all in the same command.

### Without installing anything: GitHub does it

**Actions › Release › Run workflow.** It builds everything again and replaces every file of the release that has the number of the project. Simple, but the
installers are made again too, and the `.apk` is no longer in the list of checksums.

A third way, by hand, for the day when nothing else works: [next chapter](#the-two-lists).

### Check, always

```powershell
dotnet run --file templates/BlankPlugin/make.cs check https://github.com/Synthmania89/Athenaeum-server
```

`OK` in front of each plugin? In your server: **Administration › Plugins › Check for updates**. Without that button, it remembers the old list for an hour.

<!-- owl: detective, hue: 48 -->
## The two lists

`manifest.json` and `SHA256SUMS.txt` look alike, and serve different readers.

| | `manifest.json` | `SHA256SUMS.txt` |
|---|---|---|
| Who reads it | **the servers**, to find plugins and their updates | **people**, to check a file that they downloaded |
| If it is wrong | the update is not seen, or it is refused | somebody worries for nothing |
| Made by | *Release*, `publish.cs plugin`, `make.cs pack` | *Release*, `publish.cs plugin`, `publish.cs sums` |

**A SHA-256** is the fingerprint of a file: 64 letters and digits. Change one comma in the file, and the whole fingerprint changes. Same fingerprint, same file.

### manifest.json

A list, so it starts with `[`. For each plugin:

```json
{
  "guid": "b2c7e0d4-53fa-4c1e-8f26-7d9a41c6e35b",
  "name": "Athenaeum Requests",
  "versions": [{
    "version": "2.0.0",
    "targetAbi": "2.8.0",
    "changelog": "What is new, in a sentence.",
    "sourceUrl": "https://github.com/…/releases/download/v2.8.3/Athenaeum.Requests-2.0.0.zip",
    "sha256": "98e99196ad4d57466b193ee4e47ecd3295b785e7e3608008bfd8d3c6ed71faa1",
    "timestamp": "2026-12-26T05:18:05Z"
  }]
}
```

By hand, for a new version of a plugin, five things change: `version`, `changelog`, `sourceUrl`, `sha256`, `timestamp`. If there is a line `checksum`, the older
fingerprint, change it as well or take it away. Everything else stays. Every field is explained in [Make your own plugin](plugins.md#by-hand).

The fingerprint of a file:

```powershell
(Get-FileHash .\Athenaeum.Requests-2.0.0.zip).Hash
```

GitHub gives it too: on the page of the release, next to each file, `sha256:…`, with a button to copy it.

> [!IMPORTANT]
> Take the fingerprint of the file that you **publish**. A zip built again is another file, even when nothing changed in the code.

### SHA256SUMS.txt

One line for each file: the fingerprint, **two spaces**, the name.

**Of the release that is published**, whatever is in it, the Android app included. Nothing to download, GitHub knows the fingerprints:

```powershell
dotnet run --file deploy/publish.cs sums
```

**Of the files of a folder**:

```powershell
dotnet run --file deploy/publish.cs sums C:\my-files
```

**Without our tools**, in the folder of the files. On Windows:

```powershell
$lines = Get-ChildItem -File | Where-Object Name -ne 'SHA256SUMS.txt' |
  Sort-Object Name | ForEach-Object { "$((Get-FileHash $_.FullName).Hash.ToLower())  $($_.Name)" }
[IO.File]::WriteAllText("$PWD\SHA256SUMS.txt", ($lines -join "`n") + "`n")
```

On Linux, without an old list in the folder: `sha256sum * > ../list && mv ../list SHA256SUMS.txt`. To check: `sha256sum -c SHA256SUMS.txt`.

### In which order

1. The zips.
2. `manifest.json`, which holds their fingerprints.
3. `SHA256SUMS.txt`, last, as it holds the fingerprint of `manifest.json` too.

<!-- owl: wizard, hue: 290 -->
## Make a plugin

[Make your own plugin](plugins.md) is the complete guide. Here is the path, for ours and for those of friends.

```mermaid
flowchart LR
  A["Blank plugin<br>unzip, name"] --> B["One function<br>fill it in"]
  B --> C["pack<br>install, look"]
  C --> B
  C --> D["Logo<br>logo maker"]
  D --> E["Publish<br>check"]
```

```powershell
dotnet run --file make.cs name "Moon Phase" "Your name"
dotnet run --file make.cs pack
```

**Begin with one function.** A badge, a button. Install, look, then the next.

### One of ours, in this project

1. Unzip `Athenaeum-plugin-template.zip`, `make.cs name "Athenaeum Moon" "Synthmania"`, and write the plugin.
2. Copy its folder into `plugins`. **The folder and the `.csproj` must have the same name**, for example `plugins/Athenaeum.Moon` with `Athenaeum.Moon.csproj` in it.
3. Delete the folder `lib` and `make.cs`: here, the plugin finds what it needs in the project.
4. In `plugin.json`, write our repository:
   `https://github.com/Synthmania89/athenaeum-server/releases/latest/download/manifest.json`
5. Add a `README.md` and a `logo.webp` in its folder, a line in the table *Plugins* of the big `README.md`, and one in `docs/server.md`.
6. Commit, push, and publish it: `publish.cs plugin Athenaeum.Moon`. The next releases take it along by themselves.

### The one of a friend

It stays in their own project, with their own `manifest.json`. You have nothing to do: people add their address in *Catalog › Add by link*. Before you
recommend it:

- `make.cs check <address>`: is it well published?
- Is its source there, for everybody to read? A plugin runs inside the server, with all its rights: without its source, never.
- Does it say what it sends over the Internet? Is its `guid` its own?

<!-- owl: queen, hue: 330 -->
## Logos and mascots

Every plugin has the same frame: glass, an owl, gold, and a small sign that says what it does. That is how people know that it is one of the family.

![The logos of our twelve plugins, side by side](images/guide-logos.webp)

### The logo maker

Open **`artwork/logo-maker.html`** with a double click. It is a page of the project; it works without the Internet, and nothing leaves it.

![The logo maker: a large preview, the owls, the colours of the glass and the signs](images/guide-maker.webp)

1. **The owl**: one of the thirty-two, or a mascot of yours.
2. **The glass**: a colour that no other plugin has. *Cut the glass otherwise* changes the pattern.
3. **The sign**: what the plugin does. Another one: on [lucide.dev](https://lucide.dev), **Copy SVG**, and paste it.
4. **Look at the small ones**, on the left. Is the sign still clear? If not, take a simpler one.
5. **Download logo.webp**, and put it in the folder of the plugin.

### Our colours

![The colours: eight panes of glass, the lead between them, the gold, the cream, the amber of the eyes, and the night](images/guide-colours.svg)

- **Lead** `#0a0612` between all the panes, thick and even. It is what makes the glass.
- **The eyes** are always amber, on a cream disc. They are what one sees first.
- **The beak** is orange, small, and points down.
- Flat colours, a light grain. No shadows inside the bird, no thin lines, no text.

### A new mascot, with an AI that makes pictures

Ours is an owl. A friend may prefer a fox: the glass makes it one of the family. Give this to the AI, and change what is between the brackets:

```text
A mascot in the style of a stained-glass window: [an owl that holds a small calendar].
Front view, centred, symmetrical, friendly. Head and shoulders, large in the picture.
Flat panes of bright colour, separated by thick, even, near-black lead lines (#0a0612).
Big round amber eyes (#ffae17) on cream discs (#fff3cf). Small orange beak (#ff7a1f).
Violet head (#6b35d9), blue body (#2368e0), wings going from red to orange, yellow,
green, teal and blue. A very light grain of old glass.
No text, no letters, no frame, no background, no shadow, no gradient, no photo look.
Square, 2048 x 2048, PNG with a transparent background.
```

Then:

- **Not transparent?** Ask for *a plain white background*, and take it away: Paint in Windows 11 has a button for it.
- **Too many details?** *Fewer and larger panes. It must be readable at 40 pixels.*
- **Another expression?** *The same mascot, the same colours, asleep.* Do it in the same conversation, or it will be another bird.
- In the logo maker: **Use a mascot of mine**, then *Size* and *Height*. It gets our glass, our gold and its sign.

> [!CAUTION]
> Never ask for a known character, the mascot of a brand, a logo, or *in the style of* a living artist. Do not start from somebody else's picture. And read what the
> tool says about its pictures: the project is public, so you must be allowed to give them away.

### By hand

[Inkscape](https://inkscape.org) is free. Draw large shapes, all with the same outline: `#0a0612`, about 2 % of the width of the picture, round corners. Take a pose
of the owl from `web/public/logo` as a model for the proportions. Export a PNG of 1024 by 1024 with a transparent background, and finish in the logo maker.

### Owls made by the code

Those that people choose as their picture are drawn by a program, `deploy/tools/logo/avatars.js`. Each look is a few lines. To add one, yourself or with an AI
that writes code: give it that file, and ask *add a look "gardener", with a straw hat, made like the others*. Then:

```powershell
cd deploy/tools/logo
npm install
npx playwright install chromium
node avatars.js look sheet
node avatars.js out
python export.py out --avatars
```

The first `node` makes `look/sheet.png`, a page to see them all. The two last lines draw every plumage and put them in place. The new look needs its name in `web/src/owls.ts`, in French, and its translations. Python needs one library: `pip install pillow`.

The mascots for the logo are made the same way, by `mascots.js` in the same folder: each one is a scene and an owl. `node mascots.js out`, then `python export.py out --mascots`. Their names, and the simple
drawings, are in `plugins/Athenaeum.Enhanced/web/logos.json`. Draw a kind of story, never the character or the emblem of somebody else.

<!-- owl: knight, hue: 96 -->
## The apps and the signing key

The apps show the pages of the server: a new version of the server is in the apps without touching them. They have their own number, 1.1.0 today.

| App | Its number is in |
|---|---|
| Android | `versionName` **and** `versionCode`, in `apps/android/app/build.gradle.kts`. The second is a whole number that only goes up |
| Windows and Linux | `version`, in `apps/desktop/tauri.conf.json`, `Cargo.toml` and `package.json` |

### The key

An Android app is signed. A phone accepts an update only if it has the same signature as the app that it has. **Lose the key, and nobody can ever update the app again**: they
would have to remove it and install another one.

- Three copies, in three places: a USB stick in a drawer, a password manager, another computer.
- The key and its password, not in the same place.
- Never in the project, in an issue, in a message, nor in the hands of an AI.

### Let GitHub sign it

Then the `.apk` is in each draft by itself. A secret cannot be read again once it is saved, not even by you: it is not one of the three copies. In **Settings › Secrets and variables › Actions › New repository secret**:

| Name | Value |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | the key as text, see below |
| `ANDROID_KEYSTORE_PASSWORD` | its password |
| `ANDROID_KEY_ALIAS` | `athenaeum` |
| `ANDROID_KEY_PASSWORD` | the password of the key itself |

This puts the key in the clipboard as text, ready to paste. Do it on your own computer:

```powershell
$key = [IO.File]::ReadAllBytes("C:\safe\athenaeum.jks")
[Convert]::ToBase64String($key) | Set-Clipboard
```

<!-- owl: party, hue: 150 -->
## Welcome those who help

### An issue

Somebody says that something is wrong, or has an idea. Answer within a few days, even with *thank you, I will look at it this weekend*. Ask for the **version**, the
**system**, and **how to see it**. Then a label: `bug`, `enhancement`, `question`, `good first issue` for something easy that a newcomer could do.

Done? In the line of your change, write `Fixes #12`: the issue closes by itself.

### A pull request

A pull request is a change that somebody proposes. Nothing enters without you.

| Look at | How |
|---|---|
| Is it green? | the tick at the bottom. For a newcomer, GitHub asks you first to let it build: look at the files, then *Approve and run* |
| What does it change? | **Files changed**. You understand each file, or you ask |
| Does it do one thing? | two things: ask for two pull requests |
| Does it keep to the rules? | rights checked, no file of a library changed, texts in English at least, no secret, nothing copied from elsewhere |
| Does it touch `.github`, `deploy` or `Auth`? | read twice: those run on GitHub, on people's computers, or guard the door |
| Does it work? | GitHub Desktop: **Branch › Pull requests**, choose it, and try it |

Then **Squash and merge**: one line in the history for each contribution. Say thank you, and put their name in the changelog.

**Saying no** is part of the work. *Thank you, it is well done. I would rather not have it in the server, because…; as a plugin, it would be great.* A plugin is
often the best answer: it is theirs, it lives without you.

### Who may do what

Nobody needs a right to help: they work on their own copy, a *fork*, and send a pull request. Give access (**Settings › Collaborators**) only to somebody whom
you know well: a collaborator can write directly in the project.

**Protect the branch `main`**, as soon as you are two. **Settings › Rules › Rulesets › New branch ruleset**: *Active*; target, the default branch; tick *Restrict deletions*,
*Require a pull request before merging*, *Require status checks to pass* with `Server, interface and plugins`, and *Block force pushes*. Put yourself, *Repository admin*, in the *Bypass list* so that
you can still repair something in a hurry.

### Security

- **Somebody reports a hole**: tab **Security › Advisories**. Answer the same day, repair it in private, publish, then only tell how it worked.
- **Dependabot proposes a newer library**: green tick, *Merge*. Red: leave it open, and look when you have time.
- **CodeQL** finds something: open it, it shows the line. A real one is repaired; a false one is dismissed, with the reason.

<!-- owl: oops, hue: 0 -->
## When something breaks

Breathe. Everything that was committed can be found again.

### The build is red

Open the red cross, then **Details**: the step that failed is open, and its last lines say why.

| What it says | What to do |
|---|---|
| `error CS…` | the C# does not compile: the line gives the file and the number. Correct, commit, push |
| `error TS…` | the same, in `web` |
| a download failed, a time-out, `503` | not you: **Re-run failed jobs** |
| `npm ci` … *package.json and package-lock.json are not in sync* | in `web`: `npm install`, and commit `package-lock.json` |
| *The blank plugin* | `Contracts.cs` or the template changed, and they no longer agree |
| *Windows, update* | the new version does not install over the old one. Do not publish before it is green |

You do not find it within an hour? **Undo**, and think calmly.

### Undo

| Where | How |
|---|---|
| Not committed yet | GitHub Desktop: right click on the file, **Discard changes** |
| Committed, and pushed | GitHub Desktop: **History**, right click on the change, **Revert changes in commit**, then **Push** |
| A pull request that was merged | its page, **Revert** |
| A file as it was last week | on GitHub, open the file, **History**, choose the day, copy |
| Your copy is a mess | rename its folder, and clone the project again |

*Revert* makes a new change that does the contrary. Nothing is erased, so it cannot make things worse. Never use *force push*.

**A conflict**, when two people changed the same line: open the file, look for `<<<<<<<`. Above `=======` is yours, below is the other's. Keep what is right, delete the three
marks, save, commit.

### A bad version is published

1. On its page, **Edit**, tick **Set as a pre-release**, **Update release**. The version before is the *latest* again, at once: servers no longer offer the bad one, and plugins come from the
   one before.
2. Repair, publish the next number. The bad number is not used again.

For Docker, `latest` stays on the bad one until the next version is published.

### A secret was published

Deleting the file is not enough: it stays in the history, and robots read it within a minute.

1. **Make it useless first**: change the password, delete the key where it was made, make another.
2. Then take it out of the file, commit.
3. For `token-secret.txt` of a server: stop the server, delete the file, start again. Everybody signs in anew.

### The plugins

| What you see | What to do |
|---|---|
| The update is not offered | `manifest.json` is the old one: publish the new. Then **Check for updates** |
| *Wrong checksum* | the zip is not the one of the list: `publish.cs plugin` again, and all four files |
| *Nothing at this address (404)* | the file has another name than in `sourceUrl`, or it was taken away |
| A plugin stops the server | in the data folder, `plugins`, its folder: make an empty file named `.disabled`, and start the server |

More of them in [Make your own plugin](plugins.md#it-does-not-show-up-or-it-is-refused).

### A server that does not start

The program is a Windows service, `AthenaeumServer`; on Linux, `athenaeum`.

| | Windows | Linux |
|---|---|---|
| Is it running? | `Get-Service AthenaeumServer` | `systemctl status athenaeum` |
| Start it again | `Restart-Service AthenaeumServer` | `sudo systemctl restart athenaeum` |
| Why did it stop? | `C:\ProgramData\Athenaeum Server\startup-error.txt` | `journalctl -u athenaeum` |
| Its log, fourteen days | `logs`, in the data folder | the same |

- **The port is taken** by another program: in the folder of the program, `.\AthenaeumServer.exe setup --port 8200`, in PowerShell as administrator.
- **Come back to the version before**: put back the copy of the data folder made before the update, then install the older version. An older server does not always read a newer database.

**Back up**: stop the server, copy the data folder, start it. To **restore**, the contrary. Do it before each update: it is the only repair that always works.

### Nobody can sign in as administrator any more

Another administrator can give a new password: **Administration › Users › Password**. That is why it is wise to have two.

There is none? You need an account that still opens, even a simple one:

1. Stop the server, and copy `athenaeum.db` somewhere, just in case.
2. Open `athenaeum.db` with [DB Browser for SQLite](https://sqlitebrowser.org), started as administrator. In the tab **Execute SQL**, with the name of that account:

```sql
UPDATE Users SET Role = 'admin' WHERE Username = 'leo';
```

3. **Write Changes**, close, start the server. Sign in with that account, and give the other one its new password.

<!-- owl: robot, hue: 210 -->
## Work with an AI

Any of them can help, on one condition: tell it where it is, and check what it does.

**`AGENTS.md`**, at the root of the project, is written for them: the folders, the rules, the commands. Most tools read it by themselves. In a chat window, paste it first.

### A request that works

```text
I maintain Athenaeum, a self-hosted server for books, comics, manga, audiobooks and podcasts:
https://github.com/Synthmania89/Athenaeum-server
Read AGENTS.md first, then docs/plugins.md.

What I want: [one thing, as somebody who uses it would say it].
Where: [the page, the plugin, the file, a picture of the screen].
How we will know that it works: [what I must see].

Before you write anything, tell me which files you will change, and why.
Change as little as possible. Do not touch anything else.
Give me complete files, and the commands to try it.
```

### What to keep in mind

- **One thing at a time.** Ten small requests, ten green ticks.
- **It can be wrong with great assurance.** The green tick decides, and what you see on the screen. Not its word.
- **Read the difference** before you commit. A file that changes without a reason, a check that disappears, a password in the middle: ask why.
- **When it goes round in circles**, undo, start a new conversation, and describe the problem, not its last idea.
- **Ask it to explain.** *What does this function do, in simple words?* You will need it less and less.

> [!CAUTION]
> Never give an AI the signing key, a password, an API key, `token-secret.txt`, `athenaeum.db`, nor the log of a family's server without reading it first. What it proposes to run as administrator, read it, or do not run it.

<!-- owl: sleeper, hue: 235 -->
## Little by little

| When | What |
|---|---|
| **Every week** | issues and pull requests; is the last build green? |
| **Every month** | tab **Security**: Dependabot and CodeQL. The proposals that are green, merge them. A backup of your own server |
| **After the second Tuesday** | .NET is corrected on that day, and the installers carry it. A small new version of the server brings it to everybody: raise the number, then **Release › Run workflow**. A build with an older one stops by itself |
| **With each version** | the changelog, the pictures that no longer look like the screen, the numbers in `README.md` |
| **Every three months** | are the three copies of the key still there? Does the installer still work on a clean computer? |
| **Every year** | in November, a new .NET comes out. Version 10 is maintained until November 2028: move to the next long-lived one before that |
| **Before a holiday** | nothing published the day before. Really |

**If you stop one day**, say it on the project's page. The licence lets others go on, and that is a fine thing too.

<!-- owl: owlet, hue: 318 -->
## Words and addresses

| Word | In short |
|---|---|
| **Repository** | the project: its files and all their history |
| **Clone**, **fork** | a copy on your computer; a copy on GitHub, under another account |
| **Commit** | a change that is kept, with a line that says what it does |
| **Push**, **pull** | send your commits to GitHub; take those that are there |
| **Branch**, **main** | a line of work apart; the one that counts |
| **Pull request**, **merge** | a proposed change; accepting it |
| **Workflow** | a list of things that GitHub does by itself |
| **Release**, **draft**, **tag** | a published version; the same, not public yet; the name of that moment, `v2.8.3` |
| **Artifact** | a file made by a workflow, kept for a few days |
| **SHA-256** | the fingerprint of a file |
| **guid** | the number that names a plugin, for life |
| **SDK** | the tools to build, and not only to run |

### Every command

```powershell
# Everyday
git pull
git add -A
git commit -m "What changes for people"
git push

# Try the server
dotnet run --project src/AthenaeumServer -- --config C:\Athenaeum-try\athenaeum.json
dotnet test tests/AthenaeumServer.Tests

# Publish
dotnet run --file deploy/publish.cs version 2.8.4
dotnet run --file deploy/publish.cs plugin Athenaeum.Requests
dotnet run --file deploy/publish.cs sums
dotnet run --file templates/BlankPlugin/make.cs check https://github.com/Synthmania89/Athenaeum-server

# A plugin, in its own folder
dotnet run --file make.cs name "Moon Phase" "Your name"
dotnet run --file make.cs pack https://github.com/you/moon-phase

# This guide, as a PDF
cd deploy/tools/guide
npm install
npx playwright install chromium
node build.mjs
```

### Addresses

| | |
|---|---|
| The project | https://github.com/Synthmania89/Athenaeum-server |
| Its releases | https://github.com/Synthmania89/Athenaeum-server/releases |
| Its workflows | https://github.com/Synthmania89/Athenaeum-server/actions |
| The list of our plugins | https://github.com/Synthmania89/athenaeum-server/releases/latest/download/manifest.json |
| Icons | https://lucide.dev |
| Help of GitHub | https://docs.github.com |

**Built by [Synthmania](https://github.com/Synthmania89) and Nyx.**
