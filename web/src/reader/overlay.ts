import type { Book } from 'epubjs'
import { spineOf } from './epubParts'

/** A piece of the voice that some books bring with them (EPUB 3, "media overlays"): which element of the page is said, and where in the recording. */
export interface Clip { id: string; src: string; from: number; to: number }
type Item = { href: string; overlay?: string }
const manifest = (b: Book) => (b as unknown as { packaging?: { manifest?: Record<string, Item> } }).packaging?.manifest ?? {}
export const narrated = (b: Book) => Object.values(manifest(b)).some(i => !!i.overlay)

/** "0:01:02.5", "62.5s", "1.2min", "300ms". */
export function seconds(v: string | null): number {
  const s = (v ?? '').trim().replace(/^npt=/, ''); if (!s) return NaN
  if (s.includes(':')) return s.split(':').reduce((a, x) => a * 60 + Number(x), 0)
  const m = /^([\d.]+)\s*(ms|s|min|h)?$/.exec(s); return m ? Number(m[1]) * ({ ms: .001, s: 1, min: 60, h: 3600 }[m[2] ?? 's'] ?? 1) : NaN
}

/** What is said in one file of the book, in order. Null: nothing there is said. */
export async function clipsOf(b: Book, part: number): Promise<Clip[] | null> {
  const all = manifest(b), sec = spineOf(b)[part] as unknown as { idref?: string } | undefined, of = sec?.idref ? all[sec.idref]?.overlay : undefined, smil = of ? all[of]?.href : undefined
  if (!smil) return null
  try {
    const doc = await (b.load as unknown as (p: string) => Promise<Document>).call(b, smil), near = (src: string) => decodeURIComponent(new URL(src, `http://book/${smil}`).pathname.slice(1)), out: Clip[] = []
    for (const par of doc.getElementsByTagNameNS('*', 'par')) {
      const text = par.getElementsByTagNameNS('*', 'text')[0]?.getAttribute('src'), audio = par.getElementsByTagNameNS('*', 'audio')[0], src = audio?.getAttribute('src'), id = text?.split('#')[1]
      const from = seconds(audio?.getAttribute('clipBegin') ?? '0'), to = seconds(audio?.getAttribute('clipEnd') ?? null)
      if (id && src) out.push({ id: decodeURIComponent(id), src: near(src), from: from || 0, to: Number.isNaN(to) ? Infinity : to })
    }
    return out.length ? out : null
  } catch { return null }
}

// ------------------------------------------------------------------ its recording

const el = typeof Audio === 'undefined' ? null : new Audio()
let turn = 0, now = '', url = ''
export function hushClip() { turn++; el?.pause() }
/** Plays one piece; two that follow each other in the recording are heard without a gap. */
export async function playClip(b: Book, c: Clip, rate: number, done: (ok: boolean) => void) {
  if (!el) { done(false); return }
  const mine = ++turn, end = (ok: boolean) => { if (mine === turn) done(ok) }
  try {
    if (now !== c.src) {
      const inner = b as unknown as { archived: boolean; archive: { getBlob: (u: string) => Promise<Blob> }; resolve: (p: string) => string }, at = inner.resolve(c.src)
      const blob = inner.archived ? await inner.archive.getBlob(at) : await fetch(at, { credentials: 'same-origin' }).then(r => { if (!r.ok) throw new Error(String(r.status)); return r.blob() })
      if (mine !== turn) return
      if (url) URL.revokeObjectURL(url)
      url = URL.createObjectURL(blob); el.src = url; now = c.src
    }
    el.playbackRate = rate
    if (Math.abs(el.currentTime - c.from) > .25) el.currentTime = c.from
    await el.play()
    const look = () => { if (mine !== turn) return; if (el.ended || el.currentTime >= c.to - .02) { end(true); return } window.setTimeout(look, Math.min(120, Math.max(15, (c.to - el.currentTime) * 700 / rate))) }
    look()
  } catch { now = ''; end(false) }
}
