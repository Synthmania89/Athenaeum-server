import type { Kept } from './offline'

/**
 * Books kept in a browser: the same talk as the Android app has with the page (offline.ts), with a service worker (public/sw.js) that gives them
 * back. Nothing of it runs before a first book is kept, or notices are asked for.
 */
interface File { key: string; url: string; size?: number; text?: string; type?: string; blocks?: number; total?: number; missing?: boolean; done?: boolean }
interface Entry { id: string; n: number; version: string; at: number; info: Kept['info']; files: File[]; error?: string }
interface Index { kept: Entry[]; coming: Entry[] }
type Say = Record<string, unknown>

const BLOCK = 8 * 1024 * 1024, WHO = 'ath.kept.who', FLAG = 'ath.kept', WIFI = 'ath.kept.wifi'
const store = { get: (k: string) => { try { return localStorage.getItem(k) } catch { return null } }, set: (k: string, v: string | null) => { try { if (v == null) localStorage.removeItem(k); else localStorage.setItem(k, v) } catch { /* private window */ } } }
const link = () => (navigator as unknown as { connection?: { type?: string; saveData?: boolean } }).connection
/** Only some browsers say how they are connected. */
export const knowsWifi = () => !!link()?.type
const base = () => new URL('./', document.baseURI).pathname

/** The worker of this site, started when it is needed for the first time. */
export async function worker() {
  if (!('serviceWorker' in navigator) || !isSecureContext) throw new Error('no worker')
  await navigator.serviceWorker.register(`${base()}sw.js`, { scope: base(), updateViaCache: 'none' })
  return navigator.serviceWorker.ready
}

export function browserShelf() {
  if (!('serviceWorker' in navigator) || !('caches' in window) || !isSecureContext || !navigator.locks) return undefined
  let hear: (s: Say) => void = () => {}, who = store.get(WHO), index: Index = { kept: [], coming: [] }, offline = false, waiting: string | null = null, running: Entry | null = null, busy = false
  const partial = new Map<string, number>(), channel = new BroadcastChannel('ath-kept'), meta = () => caches.open('ath-meta'), kept = () => caches.open('ath-kept')
  const wifiOnly = () => store.get(WIFI) !== 'no'
  const keyOf = (address: string) => { const p = new URL(address, document.baseURI).pathname.slice(base().length); return /^(img\/[^/]+)\/\d+$/.exec(p)?.[1] ?? p }
  const heavy = (key: string) => /^api\/items\/\d+\/(pages\/|tracks\/|file$)/.test(key)
  const place = (e: Entry, i: number) => `/kept/${who}/${e.n}/${i}`

  // ---------------------------------------------------------------- what is kept, written down

  const load = async () => {
    index = (who && await (await (await meta()).match(`/index/${who}`))?.json() as Index) || { kept: [], coming: [] }
    // What this tab is downloading goes on being the same thing, whatever another tab wrote meanwhile.
    index.coming = index.coming.map(e => (e.n === running?.n ? running : e))
  }
  /** One change at a time, of what is written now: several tabs may have the same shelf open. */
  const change = (f?: (x: Index) => void) => navigator.locks.request('ath-index', async () => { await load(); f?.(index); await write() })
  const write = async () => {
    const m = await meta(); if (!who) return
    await m.put(`/index/${who}`, new Response(JSON.stringify(index))); await m.put('/who', new Response(who)); store.set(FLAG, index.kept.length + index.coming.length ? '1' : null)
    navigator.serviceWorker.controller?.postMessage('shelf'); channel.postMessage('changed')
  }
  const drop = async (e: Entry) => { const c = await kept(); for (const [i, f] of e.files.entries()) if (f.blocks) for (let b = 0; b < f.blocks; b++) await c.delete(`${place(e, i)}/${b}`); else await c.delete(place(e, i)) }

  const bytes = (e: Entry) => e.files.reduce((n, f) => n + (f.done ? f.total ?? 0 : 0), 0) + (e === running ? [...partial.values()].reduce((a, b) => a + b, 0) : 0)
  const share = (e: Entry) => { const all = e.files.reduce((n, f) => n + Math.max(1, f.size ?? 1), 0); return e.files.every(f => f.done) ? 1 : Math.min(.999, e.files.reduce((n, f, i) => n + (f.done ? Math.max(1, f.size ?? 1) : Math.min(partial.get(`${e.n}/${i}`) ?? 0, f.size ?? 1)), 0) / all) }
  const said = (e: Entry, whole: boolean): Say => ({ id: e.id, state: e.files.every(f => f.done) ? 'done' : e.error ? 'error' : e === running ? 'running' : 'waiting', share: share(e), bytes: bytes(e), ...(e.error ? { error: e.error } : {}), ...(whole ? { version: e.version, at: e.at, info: e.info } : {}) })
  const state = async () => {
    const room = await navigator.storage?.estimate?.().catch(() => null), all = [...index.kept.filter(k => !index.coming.some(c => c.id === k.id)), ...index.coming].filter(e => e.id !== 'shell')
    hear({ offline, wifiOnly: wifiOnly(), waiting, free: Math.max(0, (room?.quota ?? 0) - (room?.usage ?? 0)), shell: index.kept.find(e => e.id === 'shell')?.version ?? '', items: all.map(e => said(e, true)) })
  }
  const step = (e: Entry) => { if (e.id !== 'shell') hear({ one: said(e, false), waiting }) }

  // ---------------------------------------------------------------- downloading

  class Refused extends Error { constructor(public code: string) { super(code) } }
  const network = () => (!navigator.onLine ? 'network' : wifiOnly() && link()?.type === 'cellular' ? 'wifi' : null)

  async function one(e: Entry, i: number, moved: () => void) {
    const f = e.files[i], c = await kept(), at = place(e, i), id = `${e.n}/${i}`
    const got = async (r: Response) => {
      let n = 0; const count = new TransformStream<Uint8Array, Uint8Array>({ transform(b, to) { n += b.length; partial.set(id, had + n); moved(); to.enqueue(b) } }), had = partial.get(id) ?? 0
      return { body: r.body!.pipeThrough(count), size: () => n }
    }
    if (f.text !== undefined) { await c.put(at, new Response(f.text)); Object.assign(f, { type: 'application/json; charset=utf-8', total: f.text.length, done: true, text: undefined }); return }
    // Files whose name changes with their content: the copy of the last version will do.
    if (f.key.startsWith('assets/')) { const old = index.kept.find(k => k.id === e.id), j = old?.files.findIndex(x => x.key === f.key) ?? -1, r = old && j >= 0 ? await c.match(place(old, j)) : null; if (r) { await c.put(at, r); Object.assign(f, { type: old!.files[j].type, total: old!.files[j].total, done: true }); return } }
    const parts = (f.size ?? 0) > BLOCK * 1.5
    for (let b = f.blocks ?? 0; ; b++) {
      const r = await fetch(f.url || './', { credentials: 'same-origin', cache: 'no-store', headers: { 'x-ping': '1', ...(parts ? { Range: `bytes=${b * BLOCK}-${(b + 1) * BLOCK - 1}` } : {}) } })
      if (r.status === 401 || r.status === 403) throw new Refused('signin')
      // A picture that does not exist is no reason to lose the book.
      if (r.status === 404 && !heavy(f.key) && f.key) { Object.assign(f, { missing: true, done: true, total: 0 }); return }
      if (r.status === 404) throw new Refused('missing')
      if (r.status !== 200 && r.status !== 206) throw new Error(`HTTP ${r.status}`)
      const type = r.headers.get('content-type') ?? '', total = +(/\/(\d+)$/.exec(r.headers.get('content-range') ?? '')?.[1] ?? 0), g = await got(r)
      if (r.status === 206 && total) {
        await c.put(`${at}/${b}`, new Response(g.body)); if (g.size() < Math.min(BLOCK, total - b * BLOCK)) throw new Error('cut'); Object.assign(f, { type, total, blocks: b + 1 }); if ((b + 1) * BLOCK >= total) { f.done = true; partial.delete(id); return }
        // Where it is, for a tab that closes in the middle.
        await change(); if (!index.coming.includes(e)) return
      } else { await c.put(at, new Response(g.body)); Object.assign(f, { type, total: g.size(), blocks: undefined, done: true }); partial.delete(id); return }
    }
  }

  async function work() {
    let failures = 0
    for (;;) {
      // The interface first: without it, no book opens.
      const e = index.coming.find(x => x.id === 'shell' && !x.error) ?? index.coming.find(x => !x.error); if (!e) return
      waiting = network(); if (waiting) return
      running = e; partial.clear(); step(e); let last = 0; const moved = () => { if (Date.now() - last > 500) { last = Date.now(); step(e) } }
      try {
        const room = await navigator.storage?.estimate?.().catch(() => null), left = e.files.reduce((n, f) => n + (f.done ? 0 : f.size ?? 0), 0); if (room?.quota && left > room.quota - (room.usage ?? 0)) throw new Refused('space')
        const todo = e.files.flatMap((f, i) => (f.done ? [] : [i])); let n = 0, saved = Date.now()
        await Promise.all([0, 1, 2].map(async () => { while (n < todo.length && index.coming.includes(e)) { await one(e, todo[n++], moved); if (Date.now() - saved > 4000) { saved = Date.now(); await change() } } }))
        if (!index.coming.includes(e)) { await drop(e); continue }
        let old: Entry | undefined; await change(x => { old = x.kept.find(k => k.id === e.id); x.coming = x.coming.filter(c => c !== e); x.kept = [...x.kept.filter(k => k !== old), e] }); running = null; if (old) await drop(old); failures = 0; await state()
      } catch (x) {
        if (x instanceof Refused) e.error = x.code
        else if ((x as Error).name === 'QuotaExceededError') e.error = 'space'
        else { waiting = network() ?? (++failures > 4 ? 'network' : null); if (waiting) return; await new Promise(r => setTimeout(r, 2000 * failures * failures)); continue }
        await change(); await state()
      }
    }
  }
  /** One tab downloads at a time. */
  const go = () => {
    if (busy || !who || !index.coming.some(e => !e.error)) return; busy = true
    void navigator.locks.request('ath-kept', { ifAvailable: true }, async lock => { if (lock) await work() }).catch(() => {}).finally(() => { busy = false; running = null; partial.clear(); void state() })
  }

  // ---------------------------------------------------------------- with or without the server

  let looking = false, timer = 0
  const look = async () => {
    if (looking || !who || !index.kept.length) return; looking = true
    const there = await fetch('api/auth/state', { cache: 'no-store', headers: { 'x-ping': '1' }, signal: AbortSignal.timeout(7000) }).then(r => r.ok || r.status < 500 || r.headers.has('x-athenaeum-updating'), () => false); looking = false
    if (there) navigator.serviceWorker.controller?.postMessage('up')
    if (offline !== !there) { offline = !there; await state() }
    window.clearTimeout(timer); if (offline) timer = window.setTimeout(() => void look(), 15_000); else go()
  }
  window.addEventListener('online', () => { waiting = null; void look(); go() }); window.addEventListener('offline', () => void look())
  channel.onmessage = () => { if (!busy) void load().then(state) }

  const does: Record<string, (x: Say) => Promise<unknown> | void> = {
    hello: async x => { who = String(x.user); store.set(WHO, who); await load(); if (index.kept.length + index.coming.length) { await change(); void worker().catch(() => {}) } await state(); go() },
    /** Somebody signs out: their shelf does not open any more without them. */
    bye: async () => { who = null; store.set(WHO, null); store.set(FLAG, null); index = { kept: [], coming: [] }; await (await meta()).delete('/who'); navigator.serviceWorker.controller?.postMessage('shelf') },
    save: async x => {
      if (!who) return; if (!index.kept.length && !index.coming.length) { await worker(); void navigator.storage?.persist?.() }
      const files = (x.files as File[]).map(f => ({ ...f, key: f.url ? keyOf(f.url) : '' })); let old: Entry | undefined
      await change(ix => { old = ix.coming.find(e => e.id === x.id); ix.coming = [...ix.coming.filter(e => e !== old), { id: String(x.id), n: Date.now() * 1000 + Math.floor(Math.random() * 1000), version: String(x.version), at: Date.now(), info: x.info as Kept['info'], files }] })
      if (old && old !== running) await drop(old); await state(); go()
    },
    remove: async x => { let gone: Entry[] = []; await change(ix => { gone = [...ix.kept, ...ix.coming].filter(e => e.id === x.id); ix.kept = ix.kept.filter(e => e.id !== x.id); ix.coming = ix.coming.filter(e => e.id !== x.id) }); for (const e of gone) if (e !== running) await drop(e); await state() },
    retry: async () => { await change(ix => ix.coming.forEach(e => { delete e.error })); waiting = null; await state(); go() },
    wifiOnly: x => { store.set(WIFI, x.on ? null : 'no'); waiting = null; go() },
    lost: () => look(),
  }
  let line: Promise<unknown> = Promise.resolve()
  return {
    listen(f: (s: Say) => void) {
      hear = f
      // Without the server, the shelf is the one of whoever used it last.
      if (store.get(FLAG)) { offline = !navigator.onLine; line = load().then(state).then(look) }
    },
    send(method: string, x: unknown) { return (line = line.then(() => does[method]?.((x ?? {}) as Say)).catch(() => {})) },
  }
}
