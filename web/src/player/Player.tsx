import { Link } from '@tanstack/react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { AudioWaveform, BookOpen, ChevronDown, ChevronUp, List, Pause, Play, RotateCcw, RotateCw, SkipBack, SkipForward, Volume2, VolumeX, X } from 'lucide-react'
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { api, formatDuration, img, itemLabel, trackUrl, type ItemCard, type ItemDetail } from '../api'
import { useMe } from '../auth'
import { LinkDialog, useCompanions, useReadAndListen } from '../components/ReadListen'
import { freshItem, saveProgress, spend } from '../progress'
import { holdThemeSong, stopThemeSong } from '../themeSong'
import { savePref } from '../userPrefs'
import { t } from '../i18n'
import { bindPlayer, emit, ext, useExt } from '../ext'
import { AfterToggle, Bars, EpisodesButton } from './EpisodeMenu'
import { Visualizer } from './Visualizer'

interface PlayerApi {
  item: ItemDetail | null
  playing: boolean
  play: (item: ItemDetail, from?: number) => void
  toggle: () => void
  seek: (seconds: number) => void
  close: () => void
  position: number
  total: number
  rate: number
  setRate: (r: number) => void
  volume: number
  setVolume: (v: number) => void
  /** Taps the sound (before the volume) for the visualizer; null until the first play. */
  analyser: AnalyserNode | null
  visualizer: boolean
  setVisualizer: (on: boolean) => void
}

const Ctx = createContext<PlayerApi | null>(null)
/** All of it, drawn again several times a second: for what shows the time that goes by. */
export const usePlayer = () => useContext(Ctx)!

/** What is on, and what comes after it. It changes when somebody does something, and not with the seconds: lists and pages listen to this one. */
export interface NowPlaying {
  item: ItemDetail | null
  playing: boolean
  play: (item: ItemDetail, from?: number) => void
  toggle: () => void
  /** After an episode: the next one, or silence. */
  after: 'next' | 'stop'
  setAfter: (a: 'next' | 'stop') => void
  /** Towards the newest episodes, or the oldest. */
  way: 'newer' | 'older'
  setWay: (w: 'newer' | 'older') => void
  /** The episode that comes next, when there is one that was not heard. */
  next: ItemCard | null
  /** Where the episode is in its show, from the newest. */
  place: number
}
const NowCtx = createContext<NowPlaying | null>(null)
export const useNow = () => useContext(NowCtx)!
const AFTER = ['next', 'stop'] as const, WAYS = ['newer', 'older'] as const
const chosen = <T extends string>(key: string, among: readonly T[]): T => { try { const v = localStorage.getItem(key) as T; return among.includes(v) ? v : among[0] } catch { return among[0] } }

export const SPEEDS = [0.75, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5]
const load = (k: string, d: number) => { try { const v = parseFloat(localStorage.getItem(k) ?? ''); return isNaN(v) ? d : v } catch { return d } }
const save = (k: string, v: number) => savePref(k, v)

/** The volume goes up to 200 %. */
export const VOLUME_MAX = 2
const decibels = (db: number) => 10 ** (db / 20)
/**
 * Up to 100 %, the recording as it is. Over it, a simple gain is not enough: most recordings already peak near the top, so all it does is
 * cut off the loud parts. Here the voice is raised, a compressor holds the loud parts, and a soft ceiling rounds what is left. Measured on
 * speech at the level of an audiobook (-20 LUFS): 125 % is heard 5 dB louder, 150 % 7 dB and 200 % 10 dB, about twice as loud.
 */
const levels = (v: number) => (v <= 1 ? { plain: v, loud: 0 } : { plain: 0, loud: decibels(25 * (v - 1) ** 0.7 - 5) })
/** Straight up to 0.7, then bends and never goes over 1. For sounds up to 2: they are halved before it. */
const ceiling = () => Float32Array.from({ length: 4097 }, (_, i) => { const x = i / 1024 - 2, a = Math.abs(x); return Math.sign(x) * (a < 0.7 ? a : 0.7 + 0.3 * Math.tanh((a - 0.7) / 0.3)) })
interface Graph { ctx: AudioContext; plain: GainNode; loud: GainNode }

/**
 * One audio element for the whole site. A book made of many files is played as one timeline (track offsets).
 * The volume is set in Web Audio, which can go over 100 %: the audio comes from the same origin as the page.
 */
export function PlayerProvider({ children }: { children: ReactNode }) {
  const audio = useRef<HTMLAudioElement | null>(null)
  const graph = useRef<Graph | null>(null)
  const [analyser, setAnalyser] = useState<AnalyserNode | null>(null)
  const [visualizer, setVisualizer] = useState(() => { try { return localStorage.getItem('ath.visualizer') !== 'off' } catch { return true } })
  const [item, setItem] = useState<ItemDetail | null>(null)
  const [track, setTrack] = useState(0)
  const [playing, setPlaying] = useState(false)
  const [position, setPosition] = useState(0)
  const [rate, setRate] = useState(() => load('ath.rate', 1))
  const [volume, setVolume] = useState(() => load('ath.volume', 1))
  const pendingSeek = useRef<number | null>(null)
  /** The latest of everything, for what runs outside of a drawing: the end of a track, the keys of a headset, plugins. */
  const latest = useRef({} as { item: ItemDetail | null; playing: boolean; rate: number; volume: number; total: number; track: number; tracks: ItemDetail['tracks']; position: number; seekGlobal: (s: number) => void; setRate: (r: number) => void; setVolume: (v: number) => void; play: (d: ItemDetail, from?: number) => void; after: 'next' | 'stop'; next: ItemCard | null })
  const lastSync = useRef(0)
  const qc = useQueryClient()
  const [after, setAfterState] = useState(() => chosen('ath.podcast.after', AFTER))
  const [way, setWayState] = useState(() => chosen('ath.podcast.way', WAYS))
  const setAfter = useCallback((a: 'next' | 'stop') => { setAfterState(a); savePref('ath.podcast.after', a) }, [])
  const setWay = useCallback((w: 'newer' | 'older') => { setWayState(w); savePref('ath.podcast.way', w) }, [])
  const cast = item?.kind === 'podcast' ? item.card.id : null
  const follows = useQuery({ queryKey: ['following', cast, way], queryFn: () => api.get<{ place: number; next: ItemCard | null }>(`api/items/${cast}/following?way=${way}`), enabled: cast != null, staleTime: 30_000, retry: 1 }).data
  const next = cast != null ? follows?.next ?? null : null, place = follows?.place ?? 0

  const total = item?.card.duration ?? 0
  const tracks = item?.tracks ?? []

  if (!audio.current && typeof window !== 'undefined') {
    audio.current = new Audio()
    audio.current.preload = 'auto'
  }

  const ensureGraph = useCallback(() => {
    if (graph.current || !audio.current) return
    try {
      const ctx = new AudioContext()
      const src = ctx.createMediaElementSource(audio.current)
      const plain = ctx.createGain(), loud = ctx.createGain()
      const hold = new DynamicsCompressorNode(ctx, { threshold: -12, knee: 8, ratio: 10, attack: 0.003, release: 0.06 })
      const half = new GainNode(ctx, { gain: 0.5 })
      const top = new WaveShaperNode(ctx, { curve: ceiling(), oversample: '4x' })
      src.connect(plain).connect(ctx.destination)
      src.connect(loud).connect(hold).connect(half).connect(top).connect(ctx.destination)
      const v = levels(volume)
      plain.gain.value = v.plain; loud.gain.value = v.loud
      // From here on the volume is set in the graph alone: left on the element too, it would count twice.
      audio.current.volume = 1
      // The analyser reads the sound before the volume, so muting does not flatten the visualizer.
      const an = ctx.createAnalyser()
      an.fftSize = 4096
      an.smoothingTimeConstant = 0.72
      an.minDecibels = -92
      an.maxDecibels = -26
      src.connect(an)
      graph.current = { ctx, plain, loud }
      setAnalyser(an)
    } catch { /* Web Audio unavailable: plain element volume */ }
  }, [volume])

  // The time really listened to, whatever the speed: for the journal of whoever listens.
  const playingId = playing ? item?.card.id : undefined
  useEffect(() => {
    if (playingId == null) return
    let at = Date.now()
    const count = () => { const now = Date.now(); spend(playingId, (now - at) / 1000); at = now }
    const timer = window.setInterval(count, 5000)
    return () => { count(); window.clearInterval(timer) }
  }, [playingId])

  const sync = useCallback((force = false) => {
    const a = audio.current
    if (!item || !a) return
    const now = Date.now()
    if (!force && now - lastSync.current < 15000) return
    lastSync.current = now
    const pos = (tracks[track]?.offset ?? 0) + a.currentTime
    void saveProgress(qc, item.card.id, { position: pos, percent: total > 0 ? Math.min(1, pos / total) : 0 })
      // The lists say where it is now: when it stops, and not every few seconds.
      .then(() => { void qc.invalidateQueries({ queryKey: ['home'] }); if (force) { void qc.invalidateQueries({ queryKey: ['series', item.card.seriesId] }); void qc.invalidateQueries({ queryKey: ['shelves'] }) } })
  }, [item, track, tracks, total, qc])

  const loadTrack = useCallback((index: number, at: number, autoplay: boolean) => {
    const a = audio.current
    if (!a || !item) return
    setTrack(index)
    a.src = trackUrl(item.card.id, tracks[index]?.index ?? index)
    pendingSeek.current = at
    a.playbackRate = rate
    if (autoplay) { ensureGraph(); void graph.current?.ctx.resume(); void a.play().catch(() => setPlaying(false)) }
  }, [item, tracks, rate, ensureGraph])

  /** Global position (whole book) -> track + offset. */
  const seekGlobal = useCallback((seconds: number, autoplay?: boolean) => {
    const a = audio.current
    if (!a || !item) return
    const s = Math.max(0, Math.min(seconds, Math.max(0, total - 0.5)))
    let index = tracks.length - 1
    while (index > 0 && tracks[index].offset > s) index--
    if (index < 0) index = 0
    const within = s - (tracks[index]?.offset ?? 0)
    if (index !== track || !a.src) loadTrack(index, within, autoplay ?? !a.paused)
    // Still opening: the place asked first must not come back over this one.
    else if (a.readyState === 0) pendingSeek.current = within
    else a.currentTime = within
    setPosition(s)
  }, [item, tracks, track, total, loadTrack])

  // Element events.
  useEffect(() => {
    const a = audio.current
    if (!a) return
    const onTime = () => { setPosition((tracks[track]?.offset ?? 0) + a.currentTime); sync() }
    const onMeta = () => { if (pendingSeek.current != null) { a.currentTime = pendingSeek.current; pendingSeek.current = null } a.playbackRate = rate }
    // An audiobook, a podcast: the music of the page gives way, whatever started them.
    const onPlay = () => { setPlaying(true); holdThemeSong('player', true) }
    const onPause = () => { setPlaying(false); sync(true); holdThemeSong('player', false) }
    const onEnded = () => {
      if (track < tracks.length - 1) { loadTrack(track + 1, 0, true); return }
      setPlaying(false); sync(true)
      const l = latest.current
      if (l.item?.kind !== 'podcast') return
      // The next one begins, where it was left if it was begun.
      if (l.after === 'next' && l.next) void freshItem(l.next.id).then(d => latest.current.play(d)).catch(() => {})
    }
    a.addEventListener('timeupdate', onTime); a.addEventListener('loadedmetadata', onMeta)
    a.addEventListener('play', onPlay); a.addEventListener('pause', onPause); a.addEventListener('ended', onEnded)
    return () => {
      a.removeEventListener('timeupdate', onTime); a.removeEventListener('loadedmetadata', onMeta)
      a.removeEventListener('play', onPlay); a.removeEventListener('pause', onPause); a.removeEventListener('ended', onEnded)
    }
  }, [track, tracks, rate, sync, loadTrack])

  useEffect(() => {
    const on = () => { setRate(load('ath.rate', 1)); setVolume(load('ath.volume', 1)); setAfterState(chosen('ath.podcast.after', AFTER)); setWayState(chosen('ath.podcast.way', WAYS)) }
    window.addEventListener('ath:prefs', on)
    return () => window.removeEventListener('ath:prefs', on)
  }, [])
  useEffect(() => { if (audio.current) audio.current.playbackRate = rate; if (rate !== load('ath.rate', 1)) save('ath.rate', rate) }, [rate])
  useEffect(() => {
    const g = graph.current
    if (g) {
      // A few hundredths of a second to get there, so that moving the slider does not crackle.
      const v = levels(volume), now = g.ctx.currentTime
      g.plain.gain.setTargetAtTime(v.plain, now, 0.02); g.loud.gain.setTargetAtTime(v.loud, now, 0.02)
    }
    else if (audio.current) audio.current.volume = Math.min(1, volume)
    if (volume !== load('ath.volume', 1)) save('ath.volume', volume)
  }, [volume])
  useEffect(() => {
    const flush = () => sync(true)
    window.addEventListener('pagehide', flush)
    return () => window.removeEventListener('pagehide', flush)
  }, [sync])
  useEffect(() => {
    document.documentElement.style.setProperty('--player-h', item ? `calc(${visualizer ? '6.25rem' : '4.9rem'} + var(--deck-gap))` : '0px')
  }, [item, visualizer])
  useEffect(() => {
    const on = () => { try { setVisualizer(localStorage.getItem('ath.visualizer') !== 'off') } catch { /* off */ } }
    window.addEventListener('ath:prefs', on)
    return () => window.removeEventListener('ath:prefs', on)
  }, [])

  const play = useCallback((next: ItemDetail, from?: number) => {
    const a = audio.current
    if (!a) return
    // At the click, without waiting for the first sound.
    stopThemeSong(220)
    if (item && item.card.id === next.card.id && from == null) { ensureGraph(); void graph.current?.ctx.resume(); void a.play(); return }
    sync(true)
    setItem(next)
    const start = from ?? (next.card.progress && !next.card.progress.finished ? next.card.progress.position : 0)
    // Defer until state holds the new item's tracks.
    setTimeout(() => {
      let index = next.tracks.length - 1
      while (index > 0 && next.tracks[index].offset > start) index--
      const t = next.tracks[Math.max(0, index)]
      a.src = trackUrl(next.card.id, t?.index ?? 0)
      pendingSeek.current = start - (t?.offset ?? 0)
      setTrack(Math.max(0, index))
      setPosition(start)
      ensureGraph()
      void graph.current?.ctx.resume()
      void a.play().catch(() => setPlaying(false))
    }, 0)
  }, [item, sync, ensureGraph])

  // window.Athenaeum.player for plugins (bookmarks, sleep timer, shortcuts), always reading the latest state.
  Object.assign(latest.current, { item, playing, rate, volume, total, track, tracks, position, seekGlobal, setRate, setVolume, play, after, next })
  useEffect(() => {
    const state = () => {
      const l = latest.current, a = audio.current
      return {
        itemId: l.item?.card.id ?? null, seriesId: l.item?.card.seriesId ?? null, title: l.item ? itemLabel(l.item.card, { series: l.item.seriesName, kind: l.item.kind, alone: l.item.alone }) : null,
        playing: l.playing, position: (l.tracks[l.track]?.offset ?? 0) + (a?.currentTime ?? 0), duration: l.total, rate: l.rate, volume: l.volume,
        chapters: l.item?.chapters ?? [], kind: l.item?.kind ?? null,
      }
    }
    bindPlayer({
      state,
      toggle: () => { const a = audio.current; if (!a || !latest.current.item) return; if (a.paused) { ensureGraph(); void graph.current?.ctx.resume(); void a.play() } else a.pause() },
      play: () => { const a = audio.current; if (!a || !latest.current.item) return; ensureGraph(); void graph.current?.ctx.resume(); void a.play() },
      pause: () => audio.current?.pause(),
      seek: s => latest.current.seekGlobal(s),
      setRate: r => latest.current.setRate(Math.min(4, Math.max(0.5, Math.round(r * 100) / 100))),
      setVolume: v => latest.current.setVolume(Math.min(VOLUME_MAX, Math.max(0, v))),
      playItem: async (id, from) => { const d = await freshItem(id); latest.current.play(d, from) },
    })
    return () => { void state }
  }, [ensureGraph])
  // Lock screen, headset buttons and media keys. Not every browser knows every action: each one is tried alone.
  useEffect(() => {
    if (!('mediaSession' in navigator)) return
    const on = (action: MediaSessionAction, run: MediaSessionActionHandler) => { try { navigator.mediaSession.setActionHandler(action, run) } catch { /* not here */ } }
    const now = () => { const l = latest.current; return (l.tracks[l.track]?.offset ?? 0) + (audio.current?.currentTime ?? 0) }
    const seek = (s: number) => latest.current.seekGlobal(s)
    // One chapter further, or back to the start of this one first; 30 seconds when the book has no chapters.
    const chapter = (way: 1 | -1) => {
      const list = latest.current.item?.chapters ?? [], at = now()
      if (list.length < 2) { seek(at + way * 30); return }
      const c = Math.max(0, list.findLastIndex(x => x.start <= at + 0.5))
      const to = way > 0 ? c + 1 : at - list[c].start > 4 ? c : c - 1
      if (to < list.length) seek(list[Math.max(0, to)].start)
    }
    on('play', () => { ensureGraph(); void graph.current?.ctx.resume(); void audio.current?.play() })
    on('pause', () => audio.current?.pause())
    on('seekbackward', d => seek(now() - (d.seekOffset || 30)))
    on('seekforward', d => seek(now() + (d.seekOffset || 30)))
    on('seekto', d => { if (d.seekTime != null) seek(d.seekTime) })
    on('previoustrack', () => chapter(-1))
    on('nexttrack', () => chapter(1))
  }, [ensureGraph])
  useEffect(() => {
    if (!('mediaSession' in navigator)) return
    navigator.mediaSession.metadata = item && new MediaMetadata({
      title: itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone }), artist: item.authors ?? '', album: item.seriesName,
      artwork: item.card.cover ?? item.seriesCover ? [{ src: new URL(img(item.card.cover ?? item.seriesCover, 800)!, document.baseURI).href, sizes: '800x800' }] : [],
    })
  }, [item])
  const tick = Math.floor(position / 5)
  useEffect(() => {
    if (!('mediaSession' in navigator)) return
    navigator.mediaSession.playbackState = !item ? 'none' : playing ? 'playing' : 'paused'
    try { navigator.mediaSession.setPositionState?.(item && total > 0 ? { duration: total, position: Math.min(total, latest.current.position), playbackRate: rate } : undefined) } catch { /* odd values */ }
  }, [item, playing, rate, total, tick])
  useEffect(() => { emit('player', null) }, [item, playing, rate])
  useEffect(() => { emit('player:time', position) }, [position])

  const value = useMemo<PlayerApi>(() => ({
    item, playing, play,
    toggle: () => { const a = audio.current; if (!a) return; if (a.paused) { ensureGraph(); void graph.current?.ctx.resume(); void a.play() } else a.pause() },
    seek: (s: number) => seekGlobal(s),
    close: () => { sync(true); audio.current?.pause(); setItem(null) },
    position, total, rate, setRate, volume, setVolume,
    analyser, visualizer,
    setVisualizer: (on: boolean) => { setVisualizer(on); savePref('ath.visualizer', on ? 'on' : 'off') },
  }), [item, playing, play, seekGlobal, sync, ensureGraph, position, total, rate, volume, analyser, visualizer])

  // The same functions as long as the same thing is on: a list of a hundred episodes is not drawn again with each second.
  const play2 = useCallback((d: ItemDetail, from?: number) => latest.current.play(d, from), [])
  const toggle2 = useCallback(() => { const a = audio.current; if (!a || !latest.current.item) return; if (a.paused) { ensureGraph(); void graph.current?.ctx.resume(); void a.play() } else a.pause() }, [ensureGraph])
  const now = useMemo<NowPlaying>(() => ({ item, playing, play: play2, toggle: toggle2, after, setAfter, way, setWay, next, place }), [item, playing, play2, toggle2, after, setAfter, way, setWay, next, place])

  return <NowCtx.Provider value={now}><Ctx.Provider value={value}>{children}</Ctx.Provider></NowCtx.Provider>
}

/** The bottom bar. Lives inside the page layout (it uses router links); the audio itself lives in PlayerProvider. */
export function PlayerBar() {
  const value = usePlayer()
  const { item, playing, position, total, rate, setRate, volume, setVolume, analyser, visualizer } = value
  const seekGlobal = (s: number, autoplay?: boolean) => { value.seek(s); if (autoplay && !playing) value.toggle() }
  const [expanded, setExpanded] = useState(false)
  const [showChapters, setShowChapters] = useState(false)
  if (!item) return null
  const chapter = item.chapters.findLast(c => c.start <= position + 0.5)
  const long = item.chapters.length > 1
  /** One chapter further, or back to the start of this one first. */
  const skip = (way: 1 | -1) => {
    const at = chapter ? item.chapters.indexOf(chapter) : 0
    const to = item.chapters[way > 0 ? at + 1 : position - (chapter?.start ?? 0) > 4 ? at : Math.max(0, at - 1)]
    if (to) seekGlobal(to.start)
  }
  return (
    <>
      {(
        <div className={`deck ${expanded ? `${long ? 'h-[min(41rem,calc(100dvh-var(--nav-h)-6.5rem))]' : 'h-[24rem]'} max-sm:flex max-sm:flex-col sm:h-[var(--deck-h)]` : 'h-[var(--deck-h)]'}`}>
          {/* Phone: the visualizer runs along the top edge of the bar. */}
          {visualizer && <Visualizer analyser={analyser} playing={playing} className="pointer-events-none absolute inset-x-0 -top-7 h-7 w-full md:hidden" />}
          <div className="mx-auto flex h-full max-h-[var(--deck-h)] w-full max-w-[1840px] shrink-0 items-center gap-3 px-3 sm:px-6">
            <Link to="/item/$id" params={{ id: String(item.card.id) }} className="h-14 w-14 shrink-0 overflow-hidden rounded-lg bg-well shadow-lg">
              {(item.card.cover ?? item.seriesCover) && <img src={img(item.card.cover ?? item.seriesCover, 200)} alt="" className="h-full w-full object-cover" />}
            </Link>
            <div className="min-w-0 flex-1 sm:max-w-[16rem]">
              <div className="truncate font-semibold leading-snug">{itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone })}</div>
              <div className="truncate text-xs text-dim">{chapter?.title ?? (item.kind === 'podcast' ? <Link to="/series/$id" params={{ id: String(item.card.seriesId) }} className="hover:text-accent">{item.seriesName}</Link> : item.seriesName)}</div>
            </div>
            <div className="flex items-center gap-1">
              <button className="btn btn-icon hidden hover:bg-fg/10 sm:inline-flex" onClick={() => seekGlobal(position - 30)} title="-30 s"><RotateCcw size={20} /></button>
              <button className="btn btn-primary btn-icon h-11 w-11" onClick={value.toggle} title={playing ? t('Pause') : t('Lecture')}>{playing ? <Pause size={22} /> : <Play size={22} className="ms-0.5" />}</button>
              <button className="btn btn-icon hidden hover:bg-fg/10 sm:inline-flex" onClick={() => seekGlobal(position + 30)} title="+30 s"><RotateCw size={20} /></button>
            </div>
            <div dir="ltr" className={`hidden flex-1 gap-3 md:flex ${visualizer ? 'items-end pb-4' : 'items-center'}`}>
              <span className="w-16 pb-px text-end text-xs tabular-nums text-dim">{formatDuration(position)}</span>
              <div className="flex flex-1 flex-col">
                {/* The spectrum sits right on the progress bar, the same width. */}
                {visualizer && <Visualizer analyser={analyser} playing={playing} className="-mb-1 h-12 w-full" />}
                <div className="relative flex items-center">
                  <input type="range" className="slider w-full" min={0} max={total || 1} step={1} value={position}
                    style={{ ['--fill' as string]: `${total ? (position / total) * 100 : 0}%` }}
                    onChange={e => seekGlobal(parseFloat(e.target.value))} />
                  <Markers itemId={item.card.id} total={total} onSeek={s => seekGlobal(s)} />
                </div>
              </div>
              <span className="w-16 pb-px text-xs tabular-nums text-dim">-{formatDuration(Math.max(0, total - position))}</span>
            </div>
            <BookButton item={item} />
            {item.kind === 'podcast' && <><AfterToggle className="hidden sm:inline-flex" /><EpisodesButton item={item} /></>}
            <PlayerExtras rate={rate} setRate={setRate} volume={volume} setVolume={setVolume} chapters={long} onChapters={() => setShowChapters(v => !v)}
              visualizer={visualizer} setVisualizer={value.setVisualizer} />
            <button className="btn btn-icon sm:hidden" onClick={() => setExpanded(v => !v)} aria-expanded={expanded} aria-label={expanded ? t('Réduire le lecteur') : t('Ouvrir le lecteur')}>{expanded ? <ChevronDown size={20} /> : <ChevronUp size={20} />}</button>
            <button className="btn btn-icon hover:bg-fg/10" onClick={value.close} title={t('Fermer')}><X size={18} /></button>
          </div>
          {expanded && (
            <div className="flex min-h-0 flex-1 flex-col gap-4 overflow-y-auto px-5 pb-4 sm:hidden">
              <div className="shrink-0">
                <input type="range" dir="ltr" aria-label={t('Position')} className="slider w-full" min={0} max={total || 1} step={1} value={position}
                  style={{ ['--fill' as string]: `${total ? (position / total) * 100 : 0}%` }} onChange={e => seekGlobal(parseFloat(e.target.value))} />
                <div dir="ltr" className="mt-2 flex justify-between text-xs tabular-nums text-dim"><span>{formatDuration(position)}</span><span>-{formatDuration(Math.max(0, total - position))}</span></div>
              </div>
              <div dir="ltr" className="flex shrink-0 items-center justify-center gap-4">
                {long && <button className="btn btn-ghost btn-icon h-12 w-12" onClick={() => skip(-1)} aria-label={t('Chapitre précédent')}><SkipBack size={20} /></button>}
                <button className="btn btn-ghost btn-icon h-12 w-12" onClick={() => seekGlobal(position - 30)} aria-label="-30 s"><RotateCcw /></button>
                <button className="btn btn-ghost btn-icon h-12 w-12" onClick={() => seekGlobal(position + 30)} aria-label="+30 s"><RotateCw /></button>
                {long && <button className="btn btn-ghost btn-icon h-12 w-12" onClick={() => skip(1)} disabled={chapter === item.chapters.at(-1)} aria-label={t('Chapitre suivant')}><SkipForward size={20} /></button>}
              </div>
              <VolumeControl volume={volume} setVolume={setVolume} wide />
              {item.kind === 'podcast' && <div className="flex justify-center"><AfterToggle wide /></div>}
              <div className="flex flex-wrap justify-center gap-1.5">
                {SPEEDS.map(s => <button key={s} className={`chip ${s === rate ? 'chip-accent' : ''}`} onClick={() => setRate(s)}>{s}×</button>)}
              </div>
              {long && (
                <section className="flex min-h-[9rem] flex-1 flex-col">
                  <h2 className="mb-1.5 font-semibold">{t('Chapitres')}<small className="ms-2 font-normal tabular-nums text-dim">{(chapter ? item.chapters.indexOf(chapter) : 0) + 1} / {item.chapters.length}</small></h2>
                  <Chapters item={item} on={chapter} playing={playing} onPick={at => seekGlobal(at, true)} className="-mx-2 min-h-0 flex-1 overflow-y-auto overscroll-contain" />
                </section>
              )}
            </div>
          )}
          {showChapters && (
            <div className="pop absolute bottom-[calc(100%+.6rem)] end-0 max-h-[60vh] w-[min(22rem,calc(100vw-1rem))] overflow-y-auto p-2">
              <Chapters item={item} on={chapter} playing={playing} onPick={at => { seekGlobal(at, true); setShowChapters(false) }} />
            </div>
          )}
        </div>
      )}
    </>
  )
}

/** The chapters, with the one that is heard. It opens on that one. */
function Chapters({ item, on, playing, onPick, className = '' }: { item: ItemDetail; on?: ItemDetail['chapters'][number]; playing: boolean; onPick: (start: number) => void; className?: string }) {
  const list = useRef<HTMLUListElement>(null)
  useEffect(() => {
    const li = list.current?.querySelector<HTMLElement>('[aria-current=true]'), box = list.current && (list.current.scrollHeight > list.current.clientHeight ? list.current : list.current.parentElement)
    if (li && box) box.scrollTop += li.getBoundingClientRect().top - box.getBoundingClientRect().top - box.clientHeight / 3
  }, [item.card.id])
  return (
    <ul ref={list} className={className} aria-label={t('Chapitres')}>
      {item.chapters.map((c, n) => {
        const here = c === on
        return (
          <li key={c.index} aria-current={here}>
            <button type="button" onClick={() => onPick(c.start)} className={`flex min-h-11 w-full items-center gap-3 rounded-lg px-3 py-2 text-start text-[.95rem] hover:bg-fg/10 ${here ? 'bg-accent-soft font-semibold text-accent' : ''}`}>
              <span className="w-6 shrink-0 text-center text-xs tabular-nums text-dim">{here ? <Bars on={playing} /> : n + 1}</span>
              <span className="min-w-0 flex-1 truncate">{c.title}</span><span className="shrink-0 text-xs font-normal tabular-nums text-dim">{formatDuration(c.start)}</span>
            </button>
          </li>
        )
      })}
    </ul>
  )
}

/** The linked book, one click away while listening; admins can link one from here. */
function BookButton({ item }: { item: ItemDetail }) {
  const me = useMe()
  const together = useReadAndListen()
  const books = useCompanions(item.card.id, item.companions)
  const [dialog, setDialog] = useState(false)
  if (item.card.format !== 'audio' || item.kind === 'podcast' || (books.length === 0 && !me.isAdmin)) return null
  const label = books.length > 0 ? t('Lire le livre en écoutant') : t('Associer un livre')
  return (
    <>
      <button className={`btn btn-icon h-9 w-9 hover:bg-fg/10 ${books.length > 0 ? 'text-accent' : 'hidden text-dim sm:inline-flex'}`} title={label} aria-label={label}
        onClick={() => (books.length > 0 ? void together(item.card.id, books[0].card.id) : setDialog(true))}><BookOpen size={19} /></button>
      {dialog && <LinkDialog item={item} onClose={() => setDialog(false)} />}
    </>
  )
}

/** Plugin marks on the timeline (Enhanced's bookmarks); click to jump. */
function Markers({ itemId, total, onSeek }: { itemId: number; total: number; onSeek: (s: number) => void }) {
  useExt()
  if (!total) return null
  return (
    <>
      {ext.markers(itemId).filter(m => m.time >= 0 && m.time <= total).map((m, i) => (
        <button key={i} type="button" title={m.label} onClick={() => onSeek(m.time)}
          className="absolute top-1/2 z-10 h-3.5 w-1.5 -translate-x-1/2 -translate-y-1/2 rounded-sm bg-fg/90 shadow hover:bg-accent"
          style={{ left: `${(m.time / total) * 100}%` }} />
      ))}
    </>
  )
}

function VolumeControl({ volume, setVolume, wide }: { volume: number; setVolume: (v: number) => void; wide?: boolean }) {
  return (
    <div className={`flex items-center gap-2 ${wide ? 'w-full' : ''}`}>
      <button className="btn btn-icon h-8 w-8 hover:bg-fg/10" onClick={() => setVolume(volume > 0 ? 0 : 1)}>{volume === 0 ? <VolumeX size={18} /> : <Volume2 size={18} />}</button>
      <input type="range" className={`slider ${wide ? 'flex-1' : 'w-[140px]'}`} min={0} dir="ltr" max={VOLUME_MAX} step={0.05} value={volume} aria-label={t('Volume')}
        style={{ ['--fill' as string]: `${(volume / VOLUME_MAX) * 100}%` }} onChange={e => setVolume(parseFloat(e.target.value))} title={`${Math.round(volume * 100)} %`} />
      <span className={`w-10 text-xs tabular-nums ${volume > 1 ? 'text-accent' : 'text-dim'}`}>{Math.round(volume * 100)}%</span>
    </div>
  )
}

function PlayerExtras({ rate, setRate, volume, setVolume, chapters, onChapters, visualizer, setVisualizer }: { rate: number; setRate: (r: number) => void; volume: number; setVolume: (v: number) => void; chapters: boolean; onChapters: () => void; visualizer: boolean; setVisualizer: (on: boolean) => void }) {
  return (
    <div className="hidden items-center gap-2 sm:flex">
      <button className={`btn btn-icon h-8 w-8 hover:bg-fg/10 ${visualizer ? 'text-accent' : 'text-dim'}`} onClick={() => setVisualizer(!visualizer)} title={t('Visualiseur')}><AudioWaveform size={18} /></button>
      <select className="input h-8 w-[4.6rem] px-2 text-xs" value={rate} onChange={e => setRate(parseFloat(e.target.value))} title={t('Vitesse')}>
        {SPEEDS.map(s => <option key={s} value={s}>{s}×</option>)}
      </select>
      <div className="hidden lg:block"><VolumeControl volume={volume} setVolume={setVolume} /></div>
      {chapters && <button className="btn btn-icon h-8 w-8 hover:bg-fg/10" onClick={onChapters} title={t('Chapitres')}><List size={18} /></button>}
    </div>
  )
}

/** Convenience for pages: fetch the item then play it. */
export async function playItem(player: Pick<PlayerApi, 'play'>, id: number, from?: number) {
  const detail = await freshItem(id)
  player.play(detail, from)
}
