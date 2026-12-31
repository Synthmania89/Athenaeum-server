// Takes the pictures of the cards of the ready maps, as the Atlas itself draws them:   node plugins/tools/atlas/cards.cjs <address of a test server> <cookie file> [ids…]
// The server has the Atlas and an administrator is signed in (a Netscape cookie file, as curl writes it). A map that has its picture already keeps it: take ready/<id>.webp away
// and build the plugin again to have a new one. Needs Playwright and, for the size, Pillow.
const { chromium } = require('playwright'), fs = require('fs'), path = require('path'), { execFileSync } = require('child_process')
const [, , home, cookies, ...only] = process.argv, ready = path.join(__dirname, '../../Athenaeum.Atlas/ready'), at = new URL(home), pause = ms => new Promise(r => setTimeout(r, ms))
const ids = (only.length ? only : [...fs.readdirSync(ready).filter(f => f.endsWith('.atlas')).map(f => f.slice(0, -6)), 'bobiverse', 'dune', 'expanse']).filter(id => !fs.existsSync(path.join(ready, id + '.webp')))
const jar = fs.readFileSync(cookies, 'utf8').split('\n').filter(l => l && (!l.startsWith('#') || l.startsWith('#HttpOnly_'))).map(l => l.replace('#HttpOnly_', '').split('\t'))
const api = (m, u, d) => fetch(`${home}/api/plugins/atlas${u}`, { method: m, headers: { Cookie: jar.map(p => `${p[5]}=${p[6]}`).join('; '), ...(d ? { 'Content-Type': 'application/json' } : {}) }, body: d && JSON.stringify(d) })
async function one(id) {
  const made = await (await api('POST', '/catalogue/' + id, { personal: false, lang: 'en' })).json(); if (!made.id) return console.log(id, made.error)
  const b = await chromium.launch(); try {
    const c = await b.newContext({ viewport: { width: 1240, height: 900 }, deviceScaleFactor: 1 }); await c.addCookies(jar.map(p => ({ name: p[5], value: p[6], domain: at.hostname, path: '/' })))
    const p = await c.newPage(); await p.goto(`${home}/p/atlas/worlds/${made.id}`, { waitUntil: 'commit' }); let name = null; for (let i = 0; i < 45 && !name; i++) { await pause(1000); name = (await (await api('GET', '/' + made.id)).json()).world.thumb }
    if (!name) return console.log(id, 'no picture'); const f = path.join(ready, id + '.webp'); fs.writeFileSync(f, Buffer.from(await (await api('GET', `/${made.id}/picture/${name}`)).arrayBuffer()))
    execFileSync('python3', ['-c', 'import sys;from PIL import Image;f=sys.argv[1];i=Image.open(f).convert("RGB");i=i.resize((720,450),Image.LANCZOS);i.save(f,quality=80,method=6)', f]); console.log(id, (fs.statSync(f).size / 1024).toFixed(0) + ' KB')
  } finally { b.close().catch(() => {}); await api('DELETE', '/' + made.id) }
}
;(async () => { for (const id of ids) await Promise.race([one(id).catch(e => console.log(id, e.message)), pause(70000)]); process.exit() })()
