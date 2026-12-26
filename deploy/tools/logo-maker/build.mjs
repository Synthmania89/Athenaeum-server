// Makes artwork/logo-maker.html, the page that draws the logo of a plugin: one file, with the owls, the icons and the font inside.
//   node deploy/tools/logo-maker/build.mjs        after "npm ci" in web/. To add an icon: its name on lucide.dev, in ICONS below.
import { readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
const here = dirname(fileURLToPath(import.meta.url)), root = join(here, '../../..'), web = join(root, 'web')
const uri = (f, t) => `data:${t};base64,${readFileSync(f).toString('base64')}`

const ICONS = ['puzzle', 'sparkles', 'star', 'heart', 'bell', 'search', 'book-open', 'library', 'headphones', 'mic', 'music', 'image', 'palette', 'calendar', 'clock', 'moon', 'sun', 'snowflake',
  'cloud', 'download', 'send', 'message-circle', 'users', 'user', 'map-pin', 'globe', 'link', 'rss', 'mail', 'tag', 'trophy', 'gift', 'gamepad-2', 'chart-column', 'shield-check', 'key-round',
  'wrench', 'settings', 'zap', 'flame', 'leaf', 'coffee', 'glasses', 'languages', 'volume-2', 'printer', 'camera', 'plus']
const icons = {}
for (const n of ICONS) {
  const file = x => join(web, `node_modules/lucide-react/dist/esm/icons/${x}.mjs`)
  let m = await import(pathToFileURL(file(n)).href)
  // An icon that was renamed points to its new name.
  if (!m.__iconData) m = await import(pathToFileURL(file(/from '\.\/([\w-]+)\.mjs'/.exec(readFileSync(file(n), 'utf8'))[1])).href)
  icons[n] = m.__iconData.node.map(([tag, a]) => `<${tag} ${Object.entries(a).filter(([k]) => k !== 'key').map(([k, v]) => `${k}="${v}"`).join(' ')}/>`).join('')
}
const owls = {}
for (const p of ['welcome', 'bravo', 'listening', 'searching', 'asleep', 'oops']) owls[p] = uri(join(web, `public/logo/owl-${p}.webp`), 'image/webp')
for (const f of readdirSync(join(web, 'public/avatars')).filter(f => f.endsWith('-rainbow.webp'))) owls[f.slice(0, -13)] = uri(join(web, 'public/avatars', f), 'image/webp')

const page = readFileSync(join(here, 'page.html'), 'utf8')
  .replace('/*FONT*/', () => `@font-face{font-family:Outfit;font-weight:100 900;src:url(${uri(join(web, 'node_modules/@fontsource-variable/outfit/files/outfit-latin-wght-normal.woff2'), 'font/woff2')})}`)
  .replace('/*OWLS*/', () => `const OWLS = ${JSON.stringify(owls)}`)
  .replace('/*ICONS*/', () => `const ICONS = ${JSON.stringify(icons)}`)
writeFileSync(join(root, 'artwork/logo-maker.html'), page)
console.log(`artwork/logo-maker.html, ${Math.round(page.length / 1024)} KB`)
