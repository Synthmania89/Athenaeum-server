# Contributing

Thank you for looking under the hood. French or English, both are fine, in issues and in code reviews.

**Before a big change**, open an issue so we can agree on it first.

**Set up**: .NET 10 SDK and Node.js 22, then

```sh
cd web && npm ci && npm run build && cd ..
dotnet run --project src/AthenaeumServer          # http://localhost:8100
```

For the interface alone: `cd web && npm run dev` (it passes `/api` and `/img` to a server on port 8100).

**A few habits of this code**
- Texts of the interface are written in French in the code, `t('…')`, with their English in `web/src/i18n/en.ts`. A new
  text needs both. `npx tsc --noEmit -p web` must be clean.
- A change to a database entity needs a migration: `dotnet ef migrations add Name -o Data/Migrations` in
  `src/AthenaeumServer`.
- Anything that lists or serves books goes through the rights of the account: `UserService.CanOpen`, and `.For(adult)` on
  queries of series and items.
- Never delete or modify a file of a library.

**Security problems**: please do not open a public issue. Use "Report a vulnerability" in the Security tab.
