# Contributing

Thank you for looking under the hood. French or English, both are fine, in issues and in code reviews.

**Before a big change**, open an issue so we can agree on it first.

**The whole picture**: [Looking after Athenaeum](docs/maintaining.md) says where everything is, how a version comes out, and what to do when something breaks.
Working with an AI? Give it [AGENTS.md](AGENTS.md) first.

**Set up**: .NET 10 SDK and Node.js 22, then

```sh
cd web && npm ci && npm run build && cd ..
dotnet run --project src/AthenaeumServer          # http://localhost:8100
```

For the interface alone: `cd web && npm run dev` (it passes `/api` and `/img` to a server on port 8100).

**A few habits of this code**
- Texts of the interface are written in French in the code, `t('…')`, with their English in `web/src/i18n/en.ts` and one file
  for each other language next to it. A new text needs the English; a language that does not have it yet shows the English
  one. `node deploy/tools/i18n/collect.mjs` lists what is missing. `npx tsc --noEmit -p web` must be clean.
- A change to a database entity needs a migration: `dotnet ef migrations add Name -o Data/Migrations` in
  `src/AthenaeumServer`.
- Anything that lists or serves books goes through the rights of the account: `UserService.CanOpen`, and `.For(adult)` on
  queries of series and items.
- Never delete or modify a file of a library.
- `dotnet test tests/AthenaeumServer.Tests` starts a real server with small books and looks at what it makes of them. It must pass.

**A better translation, or a new language**

Nobody here speaks all nine languages at home. If a sentence sounds odd in yours, please say so, or fix it:

| | |
|---|---|
| The interface | `web/src/i18n/<language>.ts`: the French text, then yours. A new language: copy `en.ts`, and add a line to `LANGUAGES` in `index.ts`. |
| The plugins | `plugins/*/web/words/<language>.json`, and the table at the top of `book-of-the-day.js`. `node deploy/tools/i18n/plugins.mjs` lists what is missing |
| The plugin for KOReader | `apps/koreader/athenaeum.koplugin/words.lua` |
| The letters of the server | `src/AthenaeumServer/Hosting/Letters.cs` |
| The first page of the apps | `apps/shared/connect/texts.js` |
| Android | `apps/android/app/src/main/res/values-<language>/strings.xml` |
| Windows and Linux app | `apps/desktop/src/texts.rs`, `apps/desktop/windows/installer.nsi` |
| Installers of the server | `deploy/windows/languages`, `deploy/windows/msi/strings.json`, `deploy/linux/texts.sh`, `src/AthenaeumServer/Hosting/SetupTexts.cs` |
| The owl next to the clock | `deploy/windows/tray/texts.h` |

**Security problems**: please do not open a public issue. Use "Report a vulnerability" in the Security tab.
