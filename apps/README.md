# The apps

Three apps and a plugin for e-readers, one idea: they show the pages of your own server, and add what a browser cannot do. A new version of the
server brings its new pages to the apps by itself.

| Folder | |
|---|---|
| `shared/connect/` | the first page, "which server?", the same in all three |
| `shared/page.js` | runs in the pages of the server and tells the app what is playing |
| `android/` | Android 8 and later: Kotlin and WebView |
| `koreader/` | the plugin for [KOReader](../docs/other-apps.md#with-our-plugin), in Lua. The server gives it to people, with their profile: nothing to build |
| `desktop/` | Windows and Linux: [Tauri](https://tauri.app), with the web view of the system |

## Android

JDK 17 or later and the Android SDK (platform 36). In `apps/android`:

```sh
./gradlew installDebug          # on a phone connected by USB
./gradlew assembleRelease       # app/build/outputs/apk/release/
```

To sign a release, put `keystore.properties` next to `gradlew` (it is in `.gitignore`):

```
storeFile=athenaeum.jks
storePassword=…
keyAlias=athenaeum
keyPassword=…
```

## Windows and Linux

```sh
apps/desktop/build.sh           # both, from Linux, into dist/apps/
cd apps/desktop && npm ci && npx tauri dev
```

## What a page can say to the app

`window.AthenaeumApp` exists in the apps: `{ platform, version, changeServer(), settings() }`.
