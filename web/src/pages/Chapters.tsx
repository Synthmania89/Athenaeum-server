// The chapters of a recording, put right by hand: the wave of the sound around each beginning, moved with a finger, heard at once.
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useParams } from '@tanstack/react-router'
import { ArrowLeft, AudioLines, BookOpen, ChevronLeft, ChevronRight, Files, ListOrdered, Magnet, Pause, Play, Plus, Redo2, RotateCcw, Save, Trash2, Undo2 } from 'lucide-react'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { api, ApiError } from '../api'
import { useFlash } from '../admin/ui'
import { DotsMenu } from '../components/Menu'
import { Confirm, Spinner } from '../components/Modal'
import { t, tn } from '../i18n'

interface Chapter { title: string; start: number; end?: number }
interface Data { id: number; duration: number; own: boolean; doubt: string | null; chapters: Chapter[]; tracks: { start: number; duration: number; name: string }[]; texts: { id: number; title: string; names: string[] }[] }
const HALF = 20

const clock = (s: number, tenth = false) => { const v = Math.max(0, s), h = Math.floor(v / 3600), m = Math.floor(v / 60) % 60, x = v % 60; return `${h ? `${h}:` : ''}${h ? String(m).padStart(2, '0') : m}:${tenth ? x.toFixed(1).padStart(4, '0') : String(Math.floor(x)).padStart(2, '0')}` }
/** "1:02:33.4", "62:33" or "3753". */
const seconds = (text: string) => { const p = text.trim().replace(',', '.').split(':').map(Number); return p.some(x => !isFinite(x)) || !p.length ? null : p.reduce((a, x) => a * 60 + x, 0) }

export function ChaptersPage() {
  const id = Number(useParams({ strict: false }).id), qc = useQueryClient(), { flash, node } = useFlash(), { data, refetch } = useQuery({ queryKey: ['chapters', id], queryFn: () => api.get<Data>(`api/admin/items/${id}/chapters`), staleTime: Infinity }), book = useQuery({ queryKey: ['item', id], queryFn: () => api.get<{ card: { title: string | null; fileName: string }; seriesName: string }>(`api/items/${id}`) }).data
  const [past, setPast] = useState<Chapter[][]>([]), [next, setNext] = useState<Chapter[][]>([]), [now, setNow] = useState<Chapter[] | null>(null), [on, setOn] = useState(0), [busy, setBusy] = useState(false), [back, setBack] = useState(false)
  const all = useMemo(() => now ?? data?.chapters ?? [], [now, data]), at = Math.min(on, Math.max(0, all.length - 1))
  useEffect(() => { setNow(null); setPast([]); setNext([]) }, [data])
  const change = useCallback((list: Chapter[], keep?: number) => { setPast(p => [...p.slice(-60), all]); setNext([]); const sorted = [...list].sort((a, b) => a.start - b.start); if (keep !== undefined) setOn(sorted.indexOf(list[keep])); setNow(sorted) }, [all])
  const undo = () => { if (!past.length) return; setNext(n => [all, ...n]); setNow(past.at(-1)!); setPast(p => p.slice(0, -1)) }, redo = () => { if (!next.length) return; setPast(p => [...p, all]); setNow(next[0]); setNext(n => n.slice(1)) }
  useEffect(() => { const key = (e: KeyboardEvent) => { if (!(e.ctrlKey || e.metaKey) || (e.target as HTMLElement).tagName === 'INPUT') return; if (e.key === 'z') { e.preventDefault(); (e.shiftKey ? redo : undo)() } }; window.addEventListener('keydown', key); return () => window.removeEventListener('keydown', key) })
  useEffect(() => { if (!past.length) return; const stay = (e: BeforeUnloadEvent) => e.preventDefault(); window.addEventListener('beforeunload', stay); return () => window.removeEventListener('beforeunload', stay) }, [past.length])
  if (!data) return <Spinner />
  const name = book ? book.card.title ?? book.seriesName : '', after = () => Promise.all([refetch(), qc.invalidateQueries({ queryKey: ['item', id] }), qc.invalidateQueries({ queryKey: ['care'] })])
  const save = async () => { setBusy(true); try { await api.put(`api/admin/items/${id}/chapters`, { chapters: all.map(c => ({ title: c.title, start: c.start })) }); await after(); flash(t('Chapitres enregistrés.')) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } finally { setBusy(false) } }
  const restore = async () => { setBack(false); await api.del(`api/admin/items/${id}/chapters`); await after(); flash(t('Ce sont de nouveau ceux du fichier.')) }
  const names = (list: string[], from = 0) => change(all.map((c, i) => i >= from && list[i - from] ? { ...c, title: list[i - from] } : c))
  const add = () => { const c = all[at], end = all[at + 1]?.start ?? data.duration, start = c ? (c.start + end) / 2 : 0, list = [...all, { title: t('Chapitre {n}', { n: at + 2 }), start }]; change(list, list.length - 1) }
  const text = data.texts[0]
  return (
    <div className="page max-w-[84rem]">
      <Link to="/item/$id" params={{ id: String(id) }} className="mb-3 inline-flex items-center gap-1.5 text-sm text-dim hover:text-fg"><ArrowLeft size={16} />{name}</Link>
      <div className="mb-6 flex flex-wrap items-end justify-between gap-4"><div><h1 className="page-title">{t('Chapitres')}</h1><p className="mt-1.5 text-dim">{tn('{n} chapitre', '{n} chapitres', all.length)}, {clock(data.duration)}{data.own && `, ${t('corrigés à la main')}`}</p></div>
        <div className="flex flex-wrap gap-2"><button className="btn btn-ghost btn-icon" disabled={!past.length} title={t('Annuler')} aria-label={t('Annuler')} onClick={undo}><Undo2 size={18} /></button><button className="btn btn-ghost btn-icon" disabled={!next.length} title={t('Refaire')} aria-label={t('Refaire')} onClick={redo}><Redo2 size={18} /></button>
          <DotsMenu className="btn btn-ghost btn-icon" label={t('Noms et autres outils')} groups={[[...data.texts.map(x => ({ label: t('Prendre les noms dans « {title} »', { title: x.title }), Icon: BookOpen, hint: `${x.names.length}`, run: () => names(x.names, x.names.length < all.length ? at : 0) })), data.tracks.length > 1 && data.tracks.length === all.length ? { label: t('Prendre les noms des fichiers'), Icon: Files, run: () => names(data.tracks.map(x => x.name.replace(/^\d+[\s._-]+/, ''))) } : null, { label: t('Numéroter : Chapitre 1, 2, 3'), Icon: ListOrdered, run: () => change(all.map((c, i) => ({ ...c, title: t('Chapitre {n}', { n: i + 1 }) }))) }],
            [data.tracks.length > 1 ? { label: t('Un chapitre par fichier'), Icon: Files, run: () => { change(data.tracks.map((x, i) => ({ title: x.name.replace(/^\d+[\s._-]+/, '') || t('Chapitre {n}', { n: i + 1 }), start: x.start }))); setOn(0) } } : null, data.own ? { label: t('Revenir à ceux du fichier'), Icon: RotateCcw, run: () => setBack(true) } : null]]} />
          <button className="btn btn-primary" disabled={busy || !past.length || !all.length} onClick={() => void save()}><Save size={17} />{t('Enregistrer')}</button></div></div>
      {text && text.names.length === all.length && all.some((c, i) => c.title !== text.names[i]) && <button className="surface mb-5 flex w-full items-center gap-3 px-4 py-3 text-start hover:border-[var(--accent)]" onClick={() => names(text.names)}><BookOpen size={19} className="shrink-0 text-accent" /><span className="text-sm">{t('Le livre « {title} » a le même nombre de chapitres. Prendre leurs noms : {names}…', { title: text.title, names: text.names.slice(0, 3).join(', ') })}</span></button>}
      <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.15fr)]">
        <div className="surface lg:order-2 lg:sticky lg:top-24">{all.length ? <Wave key={id} item={id} start={all[at].start} low={all[at - 1]?.start ?? 0} high={all[at + 1]?.start ?? data.duration} duration={data.duration} title={all[at].title} onMove={start => change(all.map((c, i) => i === at ? { ...c, start } : c), at)} onStep={d => setOn(Math.max(0, Math.min(all.length - 1, at + d)))} /> : <div className="p-8 text-center text-dim"><AudioLines size={28} className="mx-auto mb-3 text-accent" />{t('Ce livre n\'a aucun chapitre.')}</div>}</div>
        <div className="surface p-2"><ol className="max-h-[70vh] overflow-y-auto">{all.map((c, i) => <Line key={`${i}-${c.start}`} c={c} n={i + 1} on={i === at} length={(all[i + 1]?.start ?? data.duration) - c.start} onPick={() => setOn(i)} onTitle={title => title !== c.title && change(all.map((x, k) => k === i ? { ...x, title } : x))} onStart={start => change(all.map((x, k) => k === i ? { ...x, start: Math.min(start, data.duration - 1) } : x), i)} onDrop={() => { change(all.filter((_, k) => k !== i)); setOn(Math.max(0, i - 1)) }} />)}</ol>
          <button className="btn btn-ghost m-2" onClick={() => { if (!all.length) { change([{ title: t('Chapitre {n}', { n: 1 }), start: 0 }]); return } add() }}><Plus size={16} />{t('Ajouter un chapitre')}</button></div>
      </div>
      {back && <Confirm title={t('Revenir aux chapitres du fichier ?')} text={t('Vos corrections sont oubliées.')} yes={t('Revenir')} onYes={() => void restore()} onClose={() => setBack(false)} />}
      {node}
    </div>
  )
}

function Line({ c, n, on, length, onPick, onTitle, onStart, onDrop }: { c: Chapter; n: number; on: boolean; length: number; onPick: () => void; onTitle: (s: string) => void; onStart: (n: number) => void; onDrop: () => void }) {
  const row = useRef<HTMLLIElement>(null); useEffect(() => { if (on) row.current?.scrollIntoView({ block: 'nearest' }) }, [on])
  return (
    <li ref={row} className={`flex items-center gap-2 rounded-lg px-2 py-1 ${on ? 'bg-accent-soft' : 'hover:bg-fg/5'}`} onFocus={onPick} onClick={onPick}><span className="w-7 shrink-0 text-end text-sm tabular-nums text-dim">{n}</span>
      <input className="min-w-0 flex-1 bg-transparent py-1.5 font-medium outline-none" aria-label={t('Titre')} defaultValue={c.title} onBlur={e => onTitle(e.target.value.trim())} onKeyDown={e => { if (e.key === 'Enter') e.currentTarget.blur() }} />
      <input className="w-[5.4rem] shrink-0 rounded bg-transparent py-1.5 text-end text-sm tabular-nums outline-none focus:bg-well" dir="ltr" aria-label={t('Début')} defaultValue={clock(c.start, true)} onBlur={e => { const v = seconds(e.target.value); if (v !== null && Math.abs(v - c.start) > .06) onStart(v); else e.target.value = clock(c.start, true) }} onKeyDown={e => { if (e.key === 'Enter') e.currentTarget.blur() }} />
      <span className="hidden w-14 shrink-0 text-end text-sm tabular-nums text-dim sm:inline">{clock(length)}</span>
      <button className="btn btn-icon h-8 w-8 opacity-60 hover:bg-fg/10 hover:opacity-100" title={t('Supprimer')} aria-label={t('Supprimer')} onClick={e => { e.stopPropagation(); onDrop() }}><Trash2 size={15} /></button></li>
  )
}

interface Clip { from: number; sound: AudioBuffer; peaks: Float32Array }
const STEP = .02
let ears: AudioContext | null = null

/** Forty seconds of sound around the beginning of a chapter. The line is moved, or the wave is touched where it should be; it can be heard from there. */
function Wave({ item, start, low, high, duration, title, onMove, onStep }: { item: number; start: number; low: number; high: number; duration: number; title: string; onMove: (s: number) => void; onStep: (d: number) => void }) {
  const box = useRef<HTMLCanvasElement>(null), [clip, setClip] = useState<Clip | 'wait' | 'none'>('wait'), [mark, setMark] = useState(start), [playing, setPlaying] = useState<{ node: AudioBufferSourceNode; at: number; from: number } | null>(null), [head, setHead] = useState<number | null>(null), kept = useRef(new Map<number, Clip>()), [middle, setMiddle] = useState(start)
  useEffect(() => { setMark(start); setMiddle(m => Math.abs(m - start) > HALF * .8 ? start : m) }, [start])
  const from = Math.max(0, Math.min(middle - HALF, duration - HALF * 2)), to = Math.min(duration, from + HALF * 2), stop = useCallback(() => { setPlaying(p => { try { p?.node.stop() } catch { /* over */ } return null }); setHead(null) }, [])
  useEffect(() => {
    const k = Math.round(from * 10), had = kept.current.get(k); let gone = false; stop(); if (had) { setClip(had); return }
    setClip('wait')
    void (async () => {
      try {
        const r = await fetch(`api/items/${item}/clip?from=${from.toFixed(2)}&to=${to.toFixed(2)}`); if (!r.ok) throw new Error()
        ears ??= new AudioContext(); const sound = await ears.decodeAudioData(await r.arrayBuffer()), data = sound.getChannelData(0), n = Math.floor(sound.duration / STEP), peaks = new Float32Array(n), each = Math.floor(sound.sampleRate * STEP)
        for (let i = 0; i < n; i++) { let top = 0; for (let j = i * each; j < (i + 1) * each; j += 4) { const v = Math.abs(data[j] ?? 0); if (v > top) top = v } peaks[i] = top }
        const c = { from: Number(r.headers.get('X-From') ?? from), sound, peaks }; if (kept.current.size > 12) kept.current.clear(); kept.current.set(k, c); if (!gone) setClip(c)
      } catch { if (!gone) setClip('none') }
    })()
    return () => { gone = true }
  }, [item, from, to, stop])
  useEffect(() => stop, [stop])

  useEffect(() => {
    const c = box.current; if (!c) return; const draw = () => {
      const w = c.clientWidth, h = c.clientHeight, dpr = Math.min(2, devicePixelRatio); if (!w) return; c.width = w * dpr; c.height = h * dpr; const g = c.getContext('2d')!; g.scale(dpr, dpr); const css = getComputedStyle(c), ink = css.getPropertyValue('--accent').trim() || '#c9a14a', dim = css.color, x = (s: number) => (s - from) / (to - from) * w
      g.clearRect(0, 0, w, h)
      if (typeof clip === 'object') { const top = Math.max(.02, [...clip.peaks].sort((a, b) => b - a)[Math.floor(clip.peaks.length * .01)] ?? 1); for (let px = 0; px < w; px += 3) { const i = Math.floor((from + px / w * (to - from) - clip.from) / STEP), v = Math.min(1, (clip.peaks[i] ?? 0) / top), tall = Math.max(2, v * (h - 34)); g.globalAlpha = from + px / w * (to - from) >= mark ? 1 : .35; g.fillStyle = from + px / w * (to - from) >= mark ? ink : dim; g.fillRect(px, (h - 16 - tall) / 2 + 2, 2, tall) } }
      g.globalAlpha = .55; g.fillStyle = dim; g.font = '11px sans-serif'; g.textAlign = 'center'; for (let s = Math.ceil(from / 10) * 10; s < to; s += 10) { g.fillText(clock(s), x(s), h - 3) }
      for (const b of [low, high]) if (b > from && b < to && b !== mark) { g.globalAlpha = .6; g.setLineDash([4, 4]); g.strokeStyle = dim; g.beginPath(); g.moveTo(x(b), 0); g.lineTo(x(b), h - 16); g.stroke(); g.setLineDash([]) }
      g.globalAlpha = 1; g.fillStyle = dim; g.fillRect(x(mark) - 1, 0, 2, h - 16); g.beginPath(); g.arc(x(mark), 6, 6, 0, 7); g.fill()
      if (head !== null) { g.globalAlpha = .9; g.fillStyle = ink; g.fillRect(x(head) - .75, 0, 1.5, h - 16) }
    }
    draw(); const o = new ResizeObserver(draw); o.observe(c); return () => o.disconnect()
  }, [clip, mark, from, to, head, low, high])
  useEffect(() => { if (!playing) return; let f = 0; const tick = () => { setHead(playing.from + (ears!.currentTime - playing.at)); f = requestAnimationFrame(tick) }; f = requestAnimationFrame(tick); return () => cancelAnimationFrame(f) }, [playing])

  const fit = (s: number) => Math.max(low ? low + .5 : 0, Math.min(high - .5, s)), place = (e: React.PointerEvent) => { const r = box.current!.getBoundingClientRect(); return fit(from + (e.clientX - r.left) / r.width * (to - from)) }
  const hear = (s: number) => { stop(); if (typeof clip !== 'object' || !ears) return; void ears.resume(); const n = ears.createBufferSource(); n.buffer = clip.sound; n.connect(ears.destination); const off = Math.max(0, s - clip.from); n.start(0, off); const p = { node: n, at: ears.currentTime, from: clip.from + off }; n.onended = () => setPlaying(q => { if (q === p) { setHead(null); return null } return q }); setPlaying(p) }
  const settle = (s: number) => { const v = Math.round(fit(s) * 100) / 100; setMark(v); if (Math.abs(v - start) > .005) onMove(v) }
  /** To where the voice begins again after the nearest long silence. */
  const snap = () => {
    if (typeof clip !== 'object') return; const top = [...clip.peaks].sort((a, b) => a - b)[Math.floor(clip.peaks.length * .9)] ?? 1, quiet = Math.max(.006, top * .09); let best: { at: number; score: number } | null = null, run = 0
    clip.peaks.forEach((v, i) => { if (v < quiet) { run++; return } const len = run * STEP; run = 0; if (len < .45) return; const s = clip.from + i * STEP - .15, far = Math.abs(s - mark); if (far > 18) return; const score = Math.min(len, 4) * 5 - far; if (!best || score > best.score) best = { at: s, score } })
    if (best) { const s = (best as { at: number }).at; settle(s); hear(s) }
  }
  const nudge = (d: number) => settle(mark + d)
  return (
    <div className="p-4 sm:p-5">
      <div className="mb-3 flex items-center gap-2"><button className="btn btn-icon h-9 w-9 hover:bg-fg/10" aria-label={t('Chapitre précédent')} title={t('Chapitre précédent')} onClick={() => onStep(-1)}><ChevronLeft size={19} className="rtl:rotate-180" /></button><b className="min-w-0 flex-1 truncate text-center">{title}</b><button className="btn btn-icon h-9 w-9 hover:bg-fg/10" aria-label={t('Chapitre suivant')} title={t('Chapitre suivant')} onClick={() => onStep(1)}><ChevronRight size={19} className="rtl:rotate-180" /></button></div>
      <div className="relative" dir="ltr"><canvas ref={box} className="block h-40 w-full cursor-ew-resize touch-none text-fg" role="slider" tabIndex={0} aria-label={t('Début du chapitre')} aria-valuemin={Math.round(from)} aria-valuemax={Math.round(to)} aria-valuenow={Math.round(mark)} aria-valuetext={clock(mark, true)}
        onPointerDown={e => { e.currentTarget.setPointerCapture(e.pointerId); setMark(place(e)) }} onPointerMove={e => { if (e.currentTarget.hasPointerCapture(e.pointerId)) setMark(place(e)) }} onPointerUp={e => { const s = place(e); settle(s); hear(s) }} onKeyDown={e => { if (e.key === 'ArrowLeft') nudge(e.shiftKey ? -1 : -.1); else if (e.key === 'ArrowRight') nudge(e.shiftKey ? 1 : .1); else if (e.key === ' ') { e.preventDefault(); if (playing) stop(); else hear(mark) } }} />
        {clip === 'wait' && <span className="absolute inset-0 grid place-items-center"><i className="h-6 w-6 animate-spin rounded-full border-2 border-accent border-t-transparent" /></span>}
        {clip === 'none' && <p className="absolute inset-0 grid place-items-center px-6 text-center text-sm text-dim">{t('Le son de ce format ne se dessine pas ici. Déplacez le début avec les boutons, ou tapez l\'heure dans la liste.')}</p>}</div>
      <div className="mt-4 flex flex-wrap items-center justify-center gap-2" dir="ltr"><button className="btn btn-ghost h-10 px-3 tabular-nums" onClick={() => nudge(-1)}>−1 s</button><button className="btn btn-ghost h-10 px-3 tabular-nums" onClick={() => nudge(-.1)}>−0,1</button>
        <button className="btn btn-primary h-11 min-w-[7.6rem] tabular-nums" disabled={typeof clip !== 'object'} onClick={() => playing ? stop() : hear(mark)}>{playing ? <Pause size={18} /> : <Play size={18} />}{clock(mark, true)}</button>
        <button className="btn btn-ghost h-10 px-3 tabular-nums" onClick={() => nudge(.1)}>+0,1</button><button className="btn btn-ghost h-10 px-3 tabular-nums" onClick={() => nudge(1)}>+1 s</button></div>
      <div className="mt-3 flex flex-wrap justify-center gap-2"><button className="btn btn-ghost h-10" onClick={() => setMiddle(m => Math.max(0, m - HALF * 1.5))}><ChevronLeft size={16} className="rtl:rotate-180" />{t('30 s avant')}</button><button className="btn btn-ghost h-10" disabled={typeof clip !== 'object'} onClick={snap}><Magnet size={16} />{t('Au silence le plus proche')}</button><button className="btn btn-ghost h-10" onClick={() => setMiddle(m => Math.min(duration, m + HALF * 1.5))}>{t('30 s après')}<ChevronRight size={16} className="rtl:rotate-180" /></button></div>
    </div>
  )
}
