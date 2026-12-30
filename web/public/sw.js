/*
 * Athenaeum in a browser: the books that somebody keeps on the device open without the server, and the notices that they asked for are shown.
 * It is only there when one of the two is used. What is kept is written by the page (web/src/shelf.ts); here it is only given back.
 *
 * Cache "ath-meta": "who" (the person whose shelf it is) and "index/<person>" (what is kept, file by file). Cache "ath-kept": the files, in blocks of 8 MB.
 */
const BASE = new URL('./', self.location).pathname, BLOCK = 8 * 1024 * 1024
let shelf = null, down = 0

self.addEventListener('install', () => self.skipWaiting())
self.addEventListener('activate', e => e.waitUntil(self.clients.claim()))
self.addEventListener('message', e => { if (e.data === 'shelf') shelf = null; if (e.data === 'up') down = 0 })

/** The part of an address that says what it is: no version, no width of picture. */
const keyOf = path => { const p = path.slice(BASE.length); return /^(img\/[^/]+)\/\d+$/.exec(p)?.[1] ?? p }
/** Heavy, and never changes for a copy: from the device even when the server is there. */
const heavy = key => /^api\/items\/\d+\/(pages\/|tracks\/|file$)/.test(key)

async function read() {
  if (shelf) return shelf
  const meta = await caches.open('ath-meta'), who = await (await meta.match('/who'))?.text(), all = who ? await (await meta.match(`/index/${who}`))?.json() : null, map = new Map()
  for (const e of all?.kept ?? []) e.files.forEach((f, i) => map.set(f.key, { ...f, at: `/kept/${who}/${e.n}/${i}` }))
  return (shelf = map)
}

async function given(f, request) {
  const kept = await caches.open('ath-kept'), type = f.type || 'application/octet-stream', headers = { 'Content-Type': type, 'Accept-Ranges': 'bytes', 'Cache-Control': 'no-store', 'X-Kept': '1' }
  if (f.missing) return new Response(null, { status: 404 })
  const range = /^bytes=(\d+)-(\d*)$/.exec(request.headers.get('range') ?? '')
  if (!f.blocks) {
    const r = await kept.match(f.at); if (!r) return null; if (!range) return new Response(r.body, { headers })
    const all = await r.blob(), from = +range[1], to = Math.min(range[2] ? +range[2] : Infinity, all.size - 1)
    return from > to ? new Response(null, { status: 416, headers: { 'Content-Range': `bytes */${all.size}` } }) : new Response(all.slice(from, to + 1), { status: 206, headers: { ...headers, 'Content-Range': `bytes ${from}-${to}/${all.size}`, 'Content-Length': String(to - from + 1) } })
  }
  if (!range) {
    // The whole of a big file, one block after the other.
    let n = 0; return new Response(new ReadableStream({ async pull(c) { if (n >= f.blocks) return c.close(); const r = await kept.match(`${f.at}/${n++}`); if (!r) return c.error(new Error('gone')); c.enqueue(new Uint8Array(await r.arrayBuffer())) } }), { headers: { ...headers, 'Content-Length': String(f.total) } })
  }
  const from = +range[1]; if (from >= f.total) return new Response(null, { status: 416, headers: { 'Content-Range': `bytes */${f.total}` } })
  // No more than the end of the next block: who listens asks again for the rest.
  const first = Math.floor(from / BLOCK), last = Math.min(first + 1, f.blocks - 1), to = Math.min(range[2] ? +range[2] : Infinity, f.total - 1, (last + 1) * BLOCK - 1), parts = []
  for (let n = first; n <= last && n * BLOCK <= to; n++) { const r = await kept.match(`${f.at}/${n}`); if (!r) return null; const b = await r.blob(); parts.push(b.slice(Math.max(0, from - n * BLOCK), Math.min(b.size, to - n * BLOCK + 1))) }
  return new Response(new Blob(parts), { status: 206, headers: { ...headers, 'Content-Range': `bytes ${from}-${to}/${f.total}`, 'Content-Length': String(to - from + 1) } })
}
/** What the server would say if it were there: nothing. The page knows this answer. */
const nothing = () => new Response('{"error":"offline"}', { status: 503, headers: { 'Content-Type': 'application/json', 'Cache-Control': 'no-store', 'X-Offline': '1' } })

async function answer(request, key, navigate) {
  const map = await read(), f = map.get(navigate ? '' : key)
  if (f && heavy(key)) { const r = await given(f, request); if (r) return r }
  if (f && (Date.now() < down || !navigator.onLine)) { const r = await given(f, request); if (r) return r }
  try {
    // A server that does not answer is not waited for when there is something to show.
    const stop = f ? AbortSignal.timeout(navigate ? 9000 : 7000) : undefined
    const r = await fetch(request, stop && !navigate ? { signal: stop } : undefined)
    if (f && [502, 503, 504, 521, 522, 523, 530].includes(r.status) && !r.headers.has('x-athenaeum-updating')) throw new Error('gone')
    down = 0; return r
  } catch (e) {
    if (map.size) down = Date.now() + 10_000
    const r = f && await given(f, request); if (r) return r
    if (map.size && !navigate) return nothing()
    throw e
  }
}

self.addEventListener('fetch', e => {
  const r = e.request, url = new URL(r.url); if (r.method !== 'GET' || url.origin !== self.location.origin || !url.pathname.startsWith(BASE)) return
  const navigate = r.mode === 'navigate', key = keyOf(url.pathname)
  // The page asks whether the server is there: only the server may say.
  if (r.headers.has('x-ping') || /text\/event-stream/.test(r.headers.get('accept') ?? '')) return
  // An address of the server that a browser opens by itself (a download, a feed) is no page of the interface.
  if (navigate && /^(api|opds|koreader|img|dav)(\/|$)/.test(key)) return
  if (navigate || /^(api|img|assets|logo|avatars|fonts)\//.test(key)) e.respondWith(answer(r, key, navigate))
})

// ------------------------------------------------------------------ notices

self.addEventListener('push', e => {
  let x = {}; try { x = e.data.json() } catch { x = { title: 'Athenaeum', body: e.data?.text() } }
  e.waitUntil(self.registration.showNotification(x.title || 'Athenaeum', { body: x.body || '', icon: x.icon || `${BASE}icon-192.png`, badge: `${BASE}icon-192.png`, data: { link: x.link }, tag: x.link || undefined }))
})
self.addEventListener('notificationclick', e => {
  e.notification.close(); const to = new URL(e.notification.data?.link || BASE, self.location.origin)
  // Never to another site: a notice opens a page of this one.
  const href = to.origin === self.location.origin ? to.href : self.location.origin + BASE
  e.waitUntil((async () => { const open = (await self.clients.matchAll({ type: 'window', includeUncontrolled: true })).find(c => new URL(c.url).origin === self.location.origin); if (open) { await open.focus(); if ('navigate' in open) return open.navigate(href).catch(() => self.clients.openWindow(href)) } else return self.clients.openWindow(href) })())
})
