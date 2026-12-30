import { BookOpenCheck, Crosshair, Headphones, Highlighter, List, LoaderCircle, Pause, Play, X } from 'lucide-react'
import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { api, formatDuration, img, itemLabel, type ItemDetail } from '../api'
import { useMe } from '../auth'
import { LinkDialog, startedAt, useCompanions } from '../components/ReadListen'
import { isRtl, t } from '../i18n'
import { SPEEDS, usePlayer } from '../player/Player'
import { ways } from '../player/listen'
import { SkipIcon } from '../player/Tools'
import { Visualizer } from '../player/Visualizer'
import { freshItem } from '../progress'
import { savePref } from '../userPrefs'
import { timeMap, type Mark, type TimeMap } from './sync'

/** What a reader lets "read and listen" do. */
export interface ReaderPort {
  itemId: number
  /** Share of the book before the page on screen. */
  percent: () => number
  /** True once the reader turned a page. */
  moved: () => boolean
  /** The chapters of the text; waits until percentages are exact. */
  marks: () => Promise<Mark[]>
  goTo: (percent: number) => void
  /** For a text that can be lit sentence by sentence. */
  voice?: () => VoicePort | null
}
/** The sentence that a recording says, in the text. Places are shares of the book, from 0 to 1. */
export interface VoicePort {
  share: (part: number, letter: number) => Promise<number>
  show: (percent: number) => Promise<void>
  clear: () => void
  /** The page goes with the voice again. */
  follow: () => void
  /** The reader turned the page: the voice does not pull them back. */
  away: () => boolean
  /** The next touch on the text gives its sentence; what comes back calls it off. */
  pick: (done: (part: number, letter: number) => void) => () => void
}

interface Anchor { id: number; part: number; letter: number; second: number }
const mapFor = async (audio: ItemDetail, port: ReaderPort) => {
  const voice = port.voice?.(), said: [number, number][] = []
  if (voice) for (const a of await api.get<Anchor[]>(`api/items/${port.itemId}/spoken/${audio.card.id}`).catch(() => [])) said.push([a.second, await voice.share(a.part, a.letter)])
  return timeMap(audio.chapters, audio.card.duration, await port.marks(), said)
}

/** Play an audiobook from its own place, or from the page on screen when it was never started. */
async function listen(play: (d: ItemDetail, from?: number) => void, audioId: number, port: ReaderPort) {
  const d = await freshItem(audioId)
  const own = (startedAt(d.card)?.position ?? 0) > 5
  play(d, !own && port.percent() > 0.005 ? (await mapFor(d, port)).toAudio(port.percent()) : undefined)
}

/** Top bar of the reader: start the linked audiobook, or link one (admins). Hidden while it plays: the bar below is there. */
export function ListenButton({ item, port, className }: { item: ItemDetail; port: ReaderPort; className: string }) {
  const me = useMe()
  const player = usePlayer()
  const companions = useCompanions(item.card.id, item.companions)
  const [dialog, setDialog] = useState(false)
  const [busy, setBusy] = useState(false)
  if (companions.some(c => c.card.id === player.item?.card.id) || (companions.length === 0 && !me.isAdmin)) return null
  const label = companions.length > 0 ? t('Écouter le livre audio en lisant') : t('Associer un livre audio')
  return (
    <>
      <button className={className} title={label} aria-label={label} disabled={busy} onClick={() => {
        if (companions.length === 0) { setDialog(true); return }
        setBusy(true)
        void listen(player.play, companions[0].card.id, port).finally(() => setBusy(false))
      }}>{busy ? <LoaderCircle size={19} className="animate-spin" /> : <Headphones size={19} />}</button>
      {dialog && <LinkDialog item={item} onClose={() => setDialog(false)} />}
    </>
  )
}

/**
 * The audio controls under the pages: the reader covers the site's player bar, and this one also
 * brings the text to the voice or the voice to the page. Each side keeps its own saved place.
 */
export function ReadAlong({ item, port, ready, bg, fg }: { item: ItemDetail; port: ReaderPort; ready: boolean; bg: string; fg: string }) {
  const player = usePlayer(), skips = ways.use()
  const audio = player.item
  const companions = useCompanions(item.card.id, item.companions)
  const linked = !!audio && companions.some(c => c.card.id === audio.card.id)
  const [busy, setBusy] = useState<'book' | 'audio' | null>(null)
  const [chapters, setChapters] = useState(false)
  const now = useRef(player)
  now.current = player
  const [follows, setFollows] = useState(() => { try { return localStorage.getItem('ath.follow') !== 'false' } catch { return true } }), [picking, setPicking] = useState(false), [fixed, setFixed] = useState(0), [said, setSaid] = useState<string | null>(null)
  const voice = port.voice?.() ?? null, map = useRef<TimeMap | null>(null), audioId = linked ? audio!.card.id : null
  // What the voice says is lit in the text, and the page turns with it.
  useEffect(() => { map.current = null; if (audioId == null || !voice || !ready) return; let gone = false; void mapFor(now.current.item!, port).then(m => { if (!gone) map.current = m }); return () => { gone = true } }, [audioId, ready, fixed, port, !voice]) // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { if (audioId != null && player.playing && follows && map.current && !picking) void port.voice?.()?.show(map.current.toText(player.position + .2)) }, [audioId, player.position, player.playing, follows, picking, port])
  useEffect(() => { if (!follows || audioId == null) port.voice?.()?.clear() }, [follows, audioId, port])
  useEffect(() => {
    const v = port.voice?.(); if (!picking || !v || audioId == null) return
    return v.pick((part, letter) => {
      // Between the ear and the finger, a third of a second.
      const second = Math.max(0, now.current.position - .35); setPicking(false)
      void api.post(`api/items/${port.itemId}/spoken/${audioId}`, { part, letter, second }).then(() => { setFixed(n => n + 1); setSaid(t('Le texte est calé sur la voix.')) }, () => setSaid(t('Erreur'))).then(() => window.setTimeout(() => setSaid(null), 2600))
    })
  }, [picking, audioId, port])
  const alive = useRef(true)
  useEffect(() => { alive.current = true; return () => { alive.current = false } }, [])

  // Room for the bar: both readers end above it.
  const shown = !!audio
  useLayoutEffect(() => {
    const wide = window.matchMedia('(min-width: 768px)')
    const set = () => document.documentElement.style.setProperty('--reader-audio', shown ? (wide.matches ? '4rem' : '6.25rem') : '0px')
    set()
    wide.addEventListener('change', set)
    return () => { wide.removeEventListener('change', set); document.documentElement.style.setProperty('--reader-audio', '0px') }
  }, [shown])

  const toBook = async (auto = false) => {
    const a = now.current.item
    if (!a) return
    setBusy('book')
    try {
      const map = await mapFor(a, port); if (!auto) port.voice?.()?.follow()
      // Meanwhile the reader may have turned pages or closed the book: then the page stays theirs.
      if (alive.current && !(auto && port.moved())) port.goTo(map.toText(now.current.position))
    } finally { setBusy(null) }
  }
  const toAudio = async () => {
    const a = now.current.item
    if (!a) return
    setBusy('audio')
    try {
      const map = await mapFor(a, port)
      if (!alive.current) return
      now.current.seek(map.toAudio(port.percent()))
      if (!now.current.playing) now.current.toggle()
    } finally { setBusy(null) }
  }

  // On opening: a side that was never started takes the place of the other one.
  const placed = useRef(false)
  useEffect(() => {
    if (!ready || placed.current) return
    placed.current = true
    const params = new URLSearchParams(location.search)
    const asked = Number(params.get('listen')) || null
    const own = (startedAt(item.card)?.percent ?? 0) > 0.002 || params.has('cfi') || params.has('page')
    if (asked && now.current.item?.card.id !== asked) void listen((d, from) => { if (alive.current) now.current.play(d, from) }, asked, port)
    else if (!own && linked && now.current.position > 30) void toBook(true)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ready])

  if (!audio) return null
  const { playing, position, total, rate, setRate, seek, toggle, close, analyser, visualizer } = player
  const chapter = audio.chapters.findLast(c => c.start <= position + 0.5)
  const fill = { ['--fill' as string]: `${total ? (position / total) * 100 : 0}%` }
  const icon = 'btn btn-icon h-9 w-9 shrink-0 hover:bg-current/10'
  const slider = <input type="range" className="slider w-full" min={0} max={total || 1} step={1} value={position} style={fill} aria-label={t('Position')} onChange={e => seek(parseFloat(e.target.value))} />
  const small = (on: boolean) => `btn h-8 gap-1.5 px-2 text-xs hover:bg-current/10 ${on ? 'text-accent' : ''}`
  const turnFollow = () => { const off = follows && !port.voice?.()?.away(); setFollows(!off); savePref('ath.follow', String(!off)); if (!off) { port.voice?.()?.follow(); if (map.current) void port.voice?.()?.show(map.current.toText(position)) } }
  const jumps = linked && (
    <div className="flex shrink-0 items-center gap-1">
      {voice ? <>
        <button className={small(follows)} aria-pressed={follows} onClick={turnFollow} title={t('Le texte s\'éclaire et la page tourne avec la voix (approximatif)')}><Highlighter size={16} /><span className="hidden lg:inline">{t('Suivre la voix')}</span></button>
        <button className={small(picking)} aria-pressed={picking} onClick={() => setPicking(v => !v)} title={t('Caler : dire où en est la voix')} aria-label={t('Caler : dire où en est la voix')}><Crosshair size={16} /></button>
      </> : <>
      <button className="btn h-8 gap-1.5 px-2 text-xs hover:bg-current/10" disabled={busy != null} onClick={() => void toBook()} title={t('Aller à la page où en est la voix (approximatif)')}>
        {busy === 'book' ? <LoaderCircle size={16} className="animate-spin" /> : <BookOpenCheck size={16} />}<span className="hidden lg:inline">{t('Page de la voix')}</span>
      </button></>}
      <button className="btn h-8 gap-1.5 px-2 text-xs hover:bg-current/10" disabled={busy != null} onClick={() => void toAudio()} title={t('Écouter à partir de la page affichée (approximatif)')}>
        {busy === 'audio' ? <LoaderCircle size={16} className="animate-spin" /> : <Headphones size={16} />}<span className="hidden lg:inline">{t('Écouter d\'ici')}</span>
      </button>
    </div>
  )
  return (
    <div dir="ltr" className="fixed inset-x-0 bottom-0 z-50 select-none border-t border-current/15" data-read-along style={{ background: bg, color: fg, height: 'var(--reader-audio)' }}>
      <div className="mx-auto flex h-full max-w-[1800px] flex-col justify-center gap-1 px-3 md:flex-row md:items-center md:gap-3 sm:px-5">
        <div className="flex min-w-0 items-center gap-2 md:w-[17rem] md:shrink-0 lg:w-[20rem]">
          <span className="h-10 w-10 shrink-0 overflow-hidden rounded bg-black/30">{audio.card.cover && <img src={img(audio.card.cover, 200)} alt="" className="h-full w-full object-cover" />}</span>
          <div className="min-w-0 flex-1">
            <div className="truncate text-sm font-semibold">{itemLabel(audio.card, { series: audio.seriesName, kind: audio.kind, alone: audio.alone })}</div>
            <div className="truncate text-xs opacity-65">{chapter?.title ?? audio.seriesName}</div>
          </div>
          <button className={icon} onClick={() => seek(position - skips.back)} title={t('Reculer de {n} s', { n: skips.back })} aria-label={t('Reculer de {n} s', { n: skips.back })}><SkipIcon n={skips.back} back size={20} /></button>
          <button className="btn btn-primary btn-icon h-10 w-10 shrink-0" onClick={toggle} title={playing ? t('Pause') : t('Lecture')} aria-label={playing ? t('Pause') : t('Lecture')}>{playing ? <Pause size={20} /> : <Play size={20} className="ml-0.5" />}</button>
          <button className={icon} onClick={() => seek(position + skips.fwd)} title={t('Avancer de {n} s', { n: skips.fwd })} aria-label={t('Avancer de {n} s', { n: skips.fwd })}><SkipIcon n={skips.fwd} size={20} /></button>
          <button className={`${icon} md:hidden`} onClick={close} title={t('Arrêter l\'audio')} aria-label={t('Arrêter l\'audio')}><X size={18} /></button>
        </div>
        <div className="flex min-w-0 flex-1 items-center gap-2 md:gap-3">
          <span className="w-14 shrink-0 text-right text-xs tabular-nums opacity-65">{formatDuration(position)}</span>
          <div className="flex min-w-0 flex-1 flex-col">
            {visualizer && <Visualizer analyser={analyser} playing={playing} className="pointer-events-none -mb-1 hidden h-7 w-full md:block" />}
            {slider}
          </div>
          <span className="hidden w-14 shrink-0 text-xs tabular-nums opacity-65 sm:inline">-{formatDuration(Math.max(0, total - position))}</span>
          {jumps}
          {audio.chapters.length > 1 && <button className={`${icon} hidden md:inline-flex`} onClick={() => setChapters(v => !v)} title={t('Chapitres du livre audio')} aria-label={t('Chapitres du livre audio')}><List size={18} /></button>}
          <select className="h-8 shrink-0 rounded-md border border-current/20 bg-transparent px-1.5 text-xs" value={rate} onChange={e => setRate(parseFloat(e.target.value))} title={t('Vitesse')} aria-label={t('Vitesse')}>
            {[...new Set([...SPEEDS, rate])].sort((a, b) => a - b).map(s => <option key={s} value={s} style={{ background: bg, color: fg }}>{s}×</option>)}
          </select>
          <button className={`${icon} hidden md:inline-flex`} onClick={close} title={t('Arrêter l\'audio')} aria-label={t('Arrêter l\'audio')}><X size={18} /></button>
        </div>
      </div>
      {(picking || said) && <div className="pointer-events-none absolute inset-x-3 bottom-[calc(100%+.75rem)] grid place-items-center"><p dir={isRtl() ? 'rtl' : 'ltr'} role="status" className="glass max-w-md rounded-2xl px-4 py-2.5 text-center text-sm font-semibold text-fg shadow-2xl">{said ?? t('Touchez une phrase au moment où la voix la commence.')}</p></div>}
      {chapters && (
        <div dir={isRtl() ? 'rtl' : 'ltr'} className="glass absolute bottom-[calc(100%+.5rem)] right-3 max-h-[60vh] w-[22rem] overflow-y-auto rounded-xl border border-white/10 p-2 text-fg shadow-2xl">
          {audio.chapters.map(c => (
            <button key={c.index} onClick={() => { seek(c.start); if (!playing) toggle(); setChapters(false) }}
              className={`flex w-full items-center justify-between gap-3 rounded-lg px-3 py-2 text-start text-sm hover:bg-white/10 ${chapter?.index === c.index ? 'text-accent' : ''}`}>
              <span className="truncate">{c.title}</span><span className="shrink-0 text-xs tabular-nums text-dim">{formatDuration(c.start)}</span>
            </button>
          ))}
        </div>
      )}
    </div>
  )
}
