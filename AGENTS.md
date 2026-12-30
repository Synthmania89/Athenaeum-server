# For the programs that help to write this project

Athenaeum is a home server for books, comics, manga, audiobooks and podcasts. People keep their own files and run it themselves. Read this
before you change anything. People: [docs/maintaining.md](docs/maintaining.md) is for you.

## Where things are

| Folder | |
|---|---|
| `src/AthenaeumServer` | the server: .NET 10, minimal APIs, EF Core with SQLite. `Api`, `Auth`, `Data`, `Media`, `Metadata`, `Podcasts`, `Scanning` |
| `src/Athenaeum.Plugins/Contracts.cs` | everything that a plugin may use |
| `web` | the interface: React 19, TypeScript, Vite, Tailwind 4. `src/ext.ts` is the API of plugins in the browser |
| `plugins/*` | our plugins: C#, and plain JavaScript in `web/` inside each. `templates/BlankPlugin` is the one to start from |
| `apps/android`, `apps/desktop` | Kotlin; Rust with Tauri |
| `tests/AthenaeumServer.Tests` | a real server on small books made on the spot: folders, sagas, collections, corrections, rights |
| `deploy` | installers, `publish.cs`, tools |
| `docs` | guides. `plugins.md` for plugins, `server.md` for the rest |

## Build and try

```sh
cd web && npm ci && npx tsc --noEmit -p . && npm run build && cd ..
dotnet build src/AthenaeumServer -c Release
dotnet test tests/AthenaeumServer.Tests                                                  # half a minute. After each change to the server
dotnet run --project src/AthenaeumServer -- --config /somewhere/apart/athenaeum.json     # never without --config
dotnet build plugins/Athenaeum.Requests -c Release
node deploy/tools/i18n/collect.mjs                                                       # texts without an English one
```

## Rules

- **Rights.** Whatever lists or serves a book goes through the rights of the account: `UserService.CanOpen`, and `.For(adult)` on queries of series and items.
- **Files of people.** Never delete, move or change a file of a library by yourself. Only the tools of *Care › Files* do, when an administrator turned them on, after a preview, and with a way back.
- **Database.** A change to an entity needs a migration. One that was published is never edited.
- **Texts.** The texts of the interface are in French in the code, `t('…')`, with their translations in `web/src/i18n`: English at least. Those of a plugin are in its `web/words/<language>.json`, one file for each language (`node deploy/tools/i18n/plugins.mjs`). Guides, comments and
  commit messages are in English, short and plain.
- **Contracts.** Add to `Contracts.cs` and to `/api`, never take away or rename: plugins and apps in people's homes use them.
- **Versions.** Do not change a number by hand: `dotnet run --file deploy/publish.cs version 2.8.4`. A plugin that changes needs a higher `<Version>`. A `guid` never changes.
- **What comes from outside** (titles, feeds, pages) is text: `textContent`, never `innerHTML`.
- **Secrets.** No key, password, token, personal address or private server name anywhere, not even in an example. Use `192.168.0.10` and `example.com`.
- **Pictures.** No known character, brand, publisher's cover or photo of a person. Ours are drawn: [Logos and mascots](docs/maintaining.md#logos-and-mascots).
- **Libraries.** Prefer what is there already. A new one must have a licence that goes with the GPL-3.0, and a line in `THIRD-PARTY.md`.

## How to work

- Say first which files you will change, and why. Change as little as possible, in the style of the code around.
- One subject for each commit, with a line that says what changes for people.
- Do not weaken a check to make something pass. If something cannot be tested here, say so.
- Do not publish, push or delete anything that you were not asked to.
