import { Link } from '@tanstack/react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { BookOpen, ChevronDown, ChevronUp, ListMusic, Pause, Play, SkipBack, SkipForward, Volume2, VolumeX, X } from 'lucide-react'
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { api, formatDuration, img, itemLabel, trackUrl, type ItemCard, type ItemDetail } from '../api'
import { useMe } from '../auth'
import { LinkDialog, useCompanions, useReadAndListen } from '../components/ReadListen'
import { freshItem, saveProgress, spend } from '../progress'
import { holdThemeSong, stopThemeSong } from '../themeSong'
import { savePref } from '../userPrefs'
import { t } from '../i18n'
import { bindPlayer, emit, ext, useExt } from '../ext'
import { Elsewhere } from '../reader/Elsewhere'
import { usePassages } from '../reader/passages'
import { AfterToggle, EpisodesButton } from './EpisodeMenu'
import { keepRate, longer, queue, rateOf, rewindOf, shiftQueue, sleep, sleepAfter, sleepIn, wake, ways } from './listen'
import { PlayerSide, useMoment } from './Side'
import { AsideButtons, AsideHost } from '../components/Aside'
import { CastButton, SkipIcon, SleepTool, SpeedTool, WaysTool } from './Tools'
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
  /** For this series; `all`: for everything. */
  setRate: (r: number, all?: boolean) => void
  volume: number
  setVolume: (v: number) => void
  /** Taps the sound (before the volume) for the visualizer; null until the first play. */
  analyser: AnalyserNode | null
  visualizer: boolean
  setVisualizer: (on: boolean) => void
  /** Another device in the room that can play the sound. */
  cast: { can: boolean; on: boolean; ask: () => Promise<void> }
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

export const SPEEDS = [0.75, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3]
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
  const audio = useRef<HTMLAudioElement | null>(null), own = useRef<HTMLAudioElement | null>(null)
  /** The sound goes to another device: an element of its own, because the graph below keeps its sound here. */
  const [far, setFar] = useState<{ el: HTMLAudioElement; base: string; item: number } | null>(null), [canCast, setCanCast] = useState(false)
  /** When and how it was paused, to take it up again a little before. */
  const paused = useRef<{ at: number; slept: boolean } | null>(null), touched = useRef(Date.now()), [asked, setAsked] = useState<number | null>(null)
  const graph = useRef<Graph | null>(null)
  const [analyser, setAnalyser] = useState<AnalyserNode | null>(null)
  const [visualizer, setVisualizer] = useState(() => { try { return localStorage.getItem('ath.visualizer') !== 'off' } catch { return true } })
  const [item, setItem] = useState<ItemDetail | null>(null)
  const [track, setTrack] = useState(0)
  const [playing, setPlaying] = useState(false)
  const [position, setPosition] = useState(0)
  const [rate, setRateState] = useState(() => load('ath.rate', 1))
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

  if (!own.current && typeof window !== 'undefined') {
    own.current = new Audio()
    own.current.preload = 'auto'
  }
  audio.current = far?.el ?? own.current
  const urlOf = useCallback((id: number, index: number) => (far?.item === id ? `${far.base}/${index}` : trackUrl(id, index)), [far])
  const setRate = useCallback((r: number, all?: boolean) => {
    setRateState(r)
    const i = latest.current.item
    // Chosen while something is on, it is for that series; otherwise for everything.
    if (i && !all) keepRate(i, r === load('ath.rate', 1) ? null : r); else save('ath.rate', r)
  }, [])

  const ensureGraph = useCallback(() => {
    if (graph.current || !audio.current || audio.current !== own.current) return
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
    a.src = urlOf(item.card.id, tracks[index]?.index ?? index)
    pendingSeek.current = at
    a.playbackRate = rate
    if (autoplay) { ensureGraph(); void graph.current?.ctx.resume(); void a.play().catch(() => setPlaying(false)) }
  }, [item, tracks, rate, ensureGraph, urlOf])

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
    const onPlay = () => { setPlaying(true); paused.current = null; holdThemeSong('player', true) }
    const onPause = () => { setPlaying(false); paused.current ??= { at: Date.now(), slept: false }; sync(true); holdThemeSong('player', false) }
    const onEnded = () => {
      if (track < tracks.length - 1) { loadTrack(track + 1, 0, true); return }
      setPlaying(false); sync(true)
      const l = latest.current
      // Somebody who asked for silence at the end gets it; then what was put aside, before the next episode.
      if (sleep.get().end != null) { wake(); return }
      const mine = shiftQueue()
      if (mine) { void freshItem(mine.id).then(d => latest.current.play(d)).catch(() => {}); return }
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
  }, [track, tracks, rate, sync, loadTrack, far])

  useEffect(() => {
    const on = () => { setRateState(rateOf(latest.current.item) ?? load('ath.rate', 1)); setVolume(load('ath.volume', 1)); setAfterState(chosen('ath.podcast.after', AFTER)); setWayState(chosen('ath.podcast.way', WAYS)) }
    window.addEventListener('ath:prefs', on)
    return () => window.removeEventListener('ath:prefs', on)
  }, [])
  useEffect(() => { if (audio.current) { audio.current.playbackRate = rate; audio.current.preservesPitch = true } }, [rate, far])
  // Each series at its own speed, when one was chosen for it.
  useEffect(() => { if (item) setRateState(rateOf(item) ?? load('ath.rate', 1)) }, [item])

  /** Goes on, a little before where it was left when the pause was long. */
  const resume = useCallback(() => {
    const a = audio.current
    if (!a || !latest.current.item) return
    const p = paused.current, back = p ? rewindOf(Date.now() - p.at, p.slept) : 0
    if (back && a.currentTime > 1) a.currentTime = Math.max(0, a.currentTime - back)
    touched.current = Date.now(); setAsked(null)
    ensureGraph(); void graph.current?.ctx.resume(); void a.play().catch(() => setPlaying(false))
  }, [ensureGraph])
  const stopFor = useCallback((slept: boolean) => { paused.current = { at: Date.now(), slept }; audio.current?.pause() }, [])

  // The timer: the sound goes down during the last twenty seconds, then it stops. The volume that was chosen is not touched.
  const night = sleep.use(), listening = ways.use()
  useEffect(() => {
    const a = audio.current
    if (!a || !playing || night.until == null && night.end == null && !listening.still) return
    const full = graph.current && a === own.current ? 1 : Math.min(1, latest.current.volume)
    const look = () => {
      const l = latest.current, at = (l.tracks[l.track]?.offset ?? 0) + a.currentTime, s = sleep.get()
      const left = s.until != null ? (s.until - Date.now()) / 1000 : s.end != null ? (s.end - at) / l.rate : Infinity
      if (left <= .4) { stopFor(true); a.volume = full; wake(); return }
      a.volume = left < 20 ? full * Math.max(.04, left / 20) ** 1.5 : full
      // Nobody touched anything for hours: a question, and a minute to answer it.
      const alone = Date.now() - touched.current
      if (listening.still > 0 && s.until == null && s.end == null) {
        if (alone > listening.still * 3_600_000 + 60_000) { stopFor(true); setAsked(null) } else if (alone > listening.still * 3_600_000) setAsked(Math.ceil((listening.still * 3_600_000 + 60_000 - alone) / 1000)); else setAsked(null)
      }
    }
    look(); const h = window.setInterval(look, 500)
    return () => { window.clearInterval(h); a.volume = full }
  }, [night, listening.still, playing, far, stopFor])
  useEffect(() => {
    const here = () => { touched.current = Date.now(); setAsked(a => (a == null ? a : null)) }
    const names = ['pointerdown', 'keydown', 'wheel', 'touchstart'] as const; names.forEach(n => window.addEventListener(n, here, { passive: true, capture: true }))
    return () => names.forEach(n => window.removeEventListener(n, here, { capture: true }))
  }, [])
  // Half asleep, without looking for a button: the phone is shaken, and the timer goes on a little.
  useEffect(() => {
    if (!listening.shake || night.until == null && night.end == null) return
    let first = 0, done = 0
    const on = (e: DeviceMotionEvent) => {
      const g = e.acceleration, now = Date.now(); if (!g || now - done < 2500 || Math.hypot(g.x ?? 0, g.y ?? 0, g.z ?? 0) < 13) return
      if (now - first > 900) { first = now; return }
      if (now - first < 120) return
      done = now; first = 0; longer(latest.current.item); touched.current = now; try { navigator.vibrate?.(120) } catch { /* no motor */ }
    }
    window.addEventListener('devicemotion', on)
    return () => window.removeEventListener('devicemotion', on)
  }, [listening.shake, night])

  // A speaker, a television: the browser finds them, and they fetch the sound from the server by themselves.
  useEffect(() => {
    const probe = own.current as (HTMLAudioElement & { remote?: { watchAvailability: (f: (yes: boolean) => void) => Promise<number>; cancelWatchAvailability: (n?: number) => Promise<void> } }) | null
    if (!probe?.remote || !item) return
    let id: number | undefined, gone = false
    void probe.remote.watchAvailability(yes => { if (!gone) setCanCast(yes) }).then(n => { id = n }, () => { if (!gone) setCanCast(/Android/i.test(navigator.userAgent)) })
    return () => { gone = true; if (id != null) void probe.remote!.cancelWatchAvailability(id).catch(() => {}) }
  }, [item])
  const home = useCallback(() => { const l = latest.current, at = l.position, was = l.playing; far?.el.pause(); setFar(null); window.setTimeout(() => { latest.current.seekGlobal(at); if (was) resume() }, 0) }, [far, resume])
  const ask = useCallback(async () => {
    const l = latest.current; if (!l.item) return
    if (far) { home(); return }
    const id = l.item.card.id, at = l.position, { token } = await api.post<{ token: string }>(`api/items/${id}/cast`)
    const el = new Audio(), base = new URL(`cast/${token}`, document.baseURI).href
    el.preload = 'auto'; el.src = `${base}/${l.tracks[l.track]?.index ?? 0}`; el.currentTime = Math.max(0, at - (l.tracks[l.track]?.offset ?? 0)); el.playbackRate = l.rate
    const remote = (el as unknown as { remote?: EventTarget & { prompt: () => Promise<void> } }).remote; if (!remote) return
    try { await remote.prompt() } catch { return }
    own.current?.pause(); setFar({ el, base, item: id }); void el.play().catch(() => {})
    remote.addEventListener('disconnect', () => { el.pause(); setFar(f => (f?.el === el ? null : f)) })
  }, [far, home])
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
    if (item && item.card.id === next.card.id && from == null) { resume(); return }
    sync(true)
    if (far) { far.el.pause(); setFar(null) }
    setItem(next); touched.current = Date.now(); if (sleep.get().end != null) wake()
    const left = next.card.progress && !next.card.progress.finished ? next.card.progress : null, away = left ? Date.now() - Date.parse(left.updatedAt) : 0
    const start = from ?? (left ? Math.max(0, left.position - (left.position > 30 ? rewindOf(away) : 0)) : 0)
    paused.current = null
    // Defer until state holds the new item's tracks.
    setTimeout(() => {
      let index = next.tracks.length - 1
      while (index > 0 && next.tracks[index].offset > start) index--
      const t = next.tracks[Math.max(0, index)]
      const a = own.current!
      a.src = trackUrl(next.card.id, t?.index ?? 0); a.playbackRate = rateOf(next) ?? load('ath.rate', 1)
      pendingSeek.current = start - (t?.offset ?? 0)
      setTrack(Math.max(0, index))
      setPosition(start)
      ensureGraph()
      void graph.current?.ctx.resume()
      void a.play().catch(() => setPlaying(false))
    }, 0)
  }, [item, sync, ensureGraph, resume, far])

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
      toggle: () => { const a = audio.current; if (!a || !latest.current.item) return; if (a.paused) resume(); else a.pause() },
      play: () => resume(),
      pause: () => audio.current?.pause(),
      seek: s => latest.current.seekGlobal(s),
      setRate: r => latest.current.setRate(Math.min(4, Math.max(0.5, Math.round(r * 100) / 100))),
      setVolume: v => latest.current.setVolume(Math.min(VOLUME_MAX, Math.max(0, v))),
      sleep: { in: m => sleepIn(m), after: n => { const l = latest.current; if (l.item) sleepAfter(n, l.item, l.position) }, off: wake, state: () => sleep.get() },
      skip: way => { const l = latest.current, w = ways.get(); if (l.item) l.seekGlobal(l.position + (way > 0 ? w.fwd : -w.back)) },
      playItem: async (id, from) => { const d = await freshItem(id); latest.current.play(d, from) },
    })
    return () => { void state }
  }, [resume])
  // Lock screen, headset buttons and media keys. Not every browser knows every action: each one is tried alone.
  useEffect(() => {
    if (!('mediaSession' in navigator)) return
    const on = (action: MediaSessionAction, run: MediaSessionActionHandler) => { try { navigator.mediaSession.setActionHandler(action, run) } catch { /* not here */ } }
    const now = () => { const l = latest.current; return (l.tracks[l.track]?.offset ?? 0) + (audio.current?.currentTime ?? 0) }
    const seek = (s: number) => latest.current.seekGlobal(s)
    // One chapter further, or back to the start of this one first; 30 seconds when the book has no chapters.
    const chapter = (way: 1 | -1) => {
      const list = latest.current.item?.chapters ?? [], at = now()
      if (list.length < 2) { seek(at + (way > 0 ? ways.get().fwd : -ways.get().back)); return }
      const c = Math.max(0, list.findLastIndex(x => x.start <= at + 0.5))
      const to = way > 0 ? c + 1 : at - list[c].start > 4 ? c : c - 1
      if (to < list.length) seek(list[Math.max(0, to)].start)
    }
    on('play', () => resume())
    on('pause', () => audio.current?.pause())
    on('seekbackward', d => seek(now() - (d.seekOffset || ways.get().back)))
    on('seekforward', d => seek(now() + (d.seekOffset || ways.get().fwd)))
    on('seekto', d => { if (d.seekTime != null) seek(d.seekTime) })
    on('previoustrack', () => chapter(-1))
    on('nexttrack', () => chapter(1))
  }, [resume])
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
    toggle: () => { const a = audio.current; if (!a) return; if (a.paused) resume(); else a.pause() },
    seek: (s: number) => seekGlobal(s),
    close: () => { sync(true); audio.current?.pause(); setFar(null); wake(); setItem(null) },
    position, total, rate, setRate, volume, setVolume,
    analyser: far ? null : analyser, visualizer, cast: { can: canCast || !!far, on: !!far, ask },
    setVisualizer: (on: boolean) => { setVisualizer(on); savePref('ath.visualizer', on ? 'on' : 'off') },
  }), [item, playing, play, seekGlobal, sync, resume, setRate, position, total, rate, volume, analyser, visualizer, canCast, far, ask])

  // The same functions as long as the same thing is on: a list of a hundred episodes is not drawn again with each second.
  const play2 = useCallback((d: ItemDetail, from?: number) => latest.current.play(d, from), [])
  const toggle2 = useCallback(() => { const a = audio.current; if (!a || !latest.current.item) return; if (a.paused) resume(); else a.pause() }, [resume])
  const now = useMemo<NowPlaying>(() => ({ item, playing, play: play2, toggle: toggle2, after, setAfter, way, setWay, next, place }), [item, playing, play2, toggle2, after, setAfter, way, setWay, next, place])

  return <NowCtx.Provider value={now}><Ctx.Provider value={value}>{children}
    {asked != null && <div className="elsewhere still glass text-fg fade-in" role="alertdialog" aria-label={t('Toujours là ?')}><span>{t('Toujours là ? Le son s’arrête dans {n} s.', { n: asked })}</span><button className="btn btn-primary h-8 px-3 text-sm" autoFocus onClick={() => { touched.current = Date.now(); setAsked(null) }}>{t('Je suis là')}</button></div>}
  </Ctx.Provider></NowCtx.Provider>
}

/** The bottom bar. Lives inside the page layout (it uses router links); the audio itself lives in PlayerProvider. */
export function PlayerBar() {
  const value = usePlayer()
  const { item, playing, position, total, volume, setVolume, analyser, visualizer } = value, w = ways.use(), waiting = queue.use().length
  const seekGlobal = (s: number) => value.seek(s)
  const [expanded, setExpanded] = useState(false), [side, setSide] = useState(false)
  useEffect(() => { if (!side) return; const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') setSide(false) }; window.addEventListener('keydown', esc); return () => window.removeEventListener('keydown', esc) }, [side])
  const mine = useRef(0); mine.current = total ? position / total : 0
  const share = useCallback(() => mine.current, [])
  if (!item) return null
  const chapter = item.chapters.findLast(c => c.start <= position + 0.5)
  const long = item.chapters.length > 1
  /** One chapter further, or back to the start of this one first. */
  const skip = (way: 1 | -1) => {
    const at = chapter ? item.chapters.indexOf(chapter) : 0
    const to = item.chapters[way > 0 ? at + 1 : position - (chapter?.start ?? 0) > 4 ? at : Math.max(0, at - 1)]
    if (to) seekGlobal(to.start)
  }
  const jump = (back: boolean, cls: string, size?: number) => { const n = back ? w.back : w.fwd, name = back ? t('Reculer de {n} s', { n }) : t('Avancer de {n} s', { n }); return <button className={cls} onClick={() => seekGlobal(position + (back ? -n : n))} title={name} aria-label={name}><SkipIcon n={n} back={back} size={size} /></button> }
  const line = <input type="range" dir="ltr" aria-label={t('Position')} className="slider w-full" min={0} max={total || 1} step={1} value={position} style={{ ['--fill' as string]: `${total ? (position / total) * 100 : 0}%` }} onChange={e => seekGlobal(parseFloat(e.target.value))} />
  return (
    <>
      <Moment key={`m${item.card.id}`} item={item} />
      <Elsewhere key={item.card.id} itemId={item.card.id} mine={share} say={p => formatDuration(p.position)} onGo={p => seekGlobal(p.position)} />
      <div className={`deck ${expanded ? 'max-sm:flex max-sm:max-h-[min(43rem,calc(100dvh-var(--nav-h)-5rem))] max-sm:flex-col sm:h-[var(--deck-h)]' : 'h-[var(--deck-h)]'}`}>
        {/* Phone: the visualizer runs along the top edge of the bar. */}
        {visualizer && <Visualizer analyser={analyser} playing={playing} className="pointer-events-none absolute inset-x-0 -top-7 h-7 w-full md:hidden" />}
        <div className="mx-auto flex h-[var(--deck-h)] w-full max-w-[1840px] shrink-0 items-center gap-3 px-3 sm:px-6">
          <Link to="/item/$id" params={{ id: String(item.card.id) }} className="h-14 w-14 shrink-0 overflow-hidden rounded-lg bg-well shadow-lg">
            {(item.card.cover ?? item.seriesCover) && <img src={img(item.card.cover ?? item.seriesCover, 200)} alt="" className="h-full w-full object-cover" />}
          </Link>
          <div className="min-w-0 flex-1 sm:max-w-[16rem]">
            <div className="truncate font-semibold leading-snug">{itemLabel(item.card, { series: item.seriesName, kind: item.kind, alone: item.alone })}</div>
            <div className="truncate text-xs text-dim">{chapter?.title ?? (item.kind === 'podcast' ? <Link to="/series/$id" params={{ id: String(item.card.seriesId) }} className="hover:text-accent">{item.seriesName}</Link> : item.seriesName)}</div>
          </div>
          <div className="flex items-center gap-1">
            {jump(true, 'btn btn-icon hidden hover:bg-fg/10 sm:inline-flex')}
            <button className={`btn btn-primary btn-icon h-11 w-11 ${expanded ? 'max-sm:hidden' : ''}`} onClick={value.toggle} title={playing ? t('Pause') : t('Lecture')} aria-label={playing ? t('Pause') : t('Lecture')}>{playing ? <Pause size={22} /> : <Play size={22} className="ms-0.5" />}</button>
            {jump(false, 'btn btn-icon hidden hover:bg-fg/10 sm:inline-flex')}
          </div>
          <div dir="ltr" className={`hidden min-w-0 flex-1 gap-3 md:flex ${visualizer ? 'items-end pb-4' : 'items-center'}`}>
            <span className="w-16 pb-px text-end text-xs tabular-nums text-dim">{formatDuration(position)}</span>
            <div className="flex min-w-0 flex-1 flex-col">
              {/* The spectrum sits right on the progress bar, the same width. */}
              {visualizer && <Visualizer analyser={analyser} playing={playing} className="-mb-1 h-12 w-full" />}
              <div className="relative flex items-center">{line}<Markers itemId={item.card.id} total={total} onSeek={seekGlobal} /></div>
            </div>
            <span className="w-16 pb-px text-xs tabular-nums text-dim">-{formatDuration(Math.max(0, total - position))}</span>
          </div>
          <div className="hidden items-center gap-0.5 sm:flex">
            <BookButton item={item} />
            {item.kind === 'podcast' && <><AfterToggle /><EpisodesButton item={item} /></>}
            <SpeedTool item={item} /><SleepTool item={item} /><CastButton /><AsideButtons at={{ where: 'player', itemId: item.card.id, seriesId: item.card.seriesId, kind: item.kind }} className="btn btn-icon h-9 w-9 hover:bg-fg/10" size={18} />
            <div className="hidden xl:block"><VolumeControl volume={volume} setVolume={setVolume} /></div>
            <button className={`btn relative h-9 w-9 btn-icon hover:bg-fg/10 ${side ? 'text-accent' : ''}`} onClick={() => setSide(v => !v)} aria-expanded={side} title={t('Chapitres, signets et suite')} aria-label={t('Chapitres, signets et suite')}><ListMusic size={19} />{waiting > 0 && <b className="count-dot">{waiting}</b>}</button>
            <WaysTool />
          </div>
          <button className="btn btn-icon sm:hidden" onClick={() => setExpanded(v => !v)} aria-expanded={expanded} aria-label={expanded ? t('Réduire le lecteur') : t('Ouvrir le lecteur')}>{expanded ? <ChevronDown size={20} /> : <ChevronUp size={20} />}</button>
          <button className="btn btn-icon hover:bg-fg/10" onClick={value.close} title={t('Fermer')} aria-label={t('Fermer')}><X size={18} /></button>
        </div>
        {expanded && (
          <div className="flex min-h-0 flex-1 flex-col gap-3 px-4 pb-3 sm:hidden">
            <div className="shrink-0">{line}
              <div dir="ltr" className="mt-2 flex justify-between text-xs tabular-nums text-dim"><span>{formatDuration(position)}</span><span>-{formatDuration(Math.max(0, total - position))}</span></div>
            </div>
            <div dir="ltr" className="flex shrink-0 items-center justify-center gap-3">
              {long && <button className="btn btn-ghost btn-icon h-12 w-12" onClick={() => skip(-1)} aria-label={t('Chapitre précédent')}><SkipBack size={20} /></button>}
              {jump(true, 'btn btn-ghost btn-icon h-12 w-12', 27)}
              <button className="btn btn-primary btn-icon h-14 w-14" onClick={value.toggle} aria-label={playing ? t('Pause') : t('Lecture')}>{playing ? <Pause size={26} /> : <Play size={26} className="ms-0.5" />}</button>
              {jump(false, 'btn btn-ghost btn-icon h-12 w-12', 27)}
              {long && <button className="btn btn-ghost btn-icon h-12 w-12" onClick={() => skip(1)} disabled={chapter === item.chapters.at(-1)} aria-label={t('Chapitre suivant')}><SkipForward size={20} /></button>}
            </div>
            <div className="play-tools">
              <SpeedTool item={item} /><SleepTool item={item} /><BookButton item={item} />{item.kind === 'podcast' && <AfterToggle />}<CastButton /><AsideButtons at={{ where: 'player', itemId: item.card.id, seriesId: item.card.seriesId, kind: item.kind }} className="btn btn-ghost btn-icon h-10 w-10" size={18} /><WaysTool />
            </div>
            <PlayerSide key={item.card.id} item={item} className="play-side-in" />
          </div>
        )}
        <AsideHost where="player" itemId={item.card.id} />
        {side && <div className="pop play-side-pop"><PlayerSide key={item.card.id} item={item} /></div>}
      </div>
    </>
  )
}

/** The key or the plugin that asks for a bookmark gets one at this moment. */
function Moment({ item }: { item: ItemDetail }) {
  const { add } = useMoment(item), now = useRef(add); now.current = add
  useEffect(() => { const on = () => now.current(); window.addEventListener('ath:bookmark', on); return () => window.removeEventListener('ath:bookmark', on) }, [])
  return null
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
      <button className={`btn btn-icon h-9 w-9 hover:bg-fg/10 ${books.length > 0 ? 'text-accent' : 'text-dim'}`} title={label} aria-label={label}
        onClick={() => (books.length > 0 ? void together(item.card.id, books[0].card.id) : setDialog(true))}><BookOpen size={19} /></button>
      {dialog && <LinkDialog item={item} onClose={() => setDialog(false)} />}
    </>
  )
}

/** The moments that were marked, and those of plugins, on the line of the time; a click goes there. */
function Markers({ itemId, total, onSeek }: { itemId: number; total: number; onSeek: (s: number) => void }) {
  useExt()
  const { all } = usePassages(itemId)
  if (!total) return null
  return (
    <>
      {[...all.flatMap(m => (m.position != null ? [{ time: m.position, label: m.note ?? m.chapter ?? formatDuration(m.position) }] : [])), ...ext.markers(itemId)].filter(m => m.time >= 0 && m.time <= total).map((m, i) => (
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
      <input type="range" className={`slider ${wide ? 'flex-1' : 'w-[104px]'}`} min={0} dir="ltr" max={VOLUME_MAX} step={0.05} value={volume} aria-label={t('Volume')}
        style={{ ['--fill' as string]: `${(volume / VOLUME_MAX) * 100}%` }} onChange={e => setVolume(parseFloat(e.target.value))} title={`${Math.round(volume * 100)} %`} />
      <span className={`w-10 text-xs tabular-nums ${volume > 1 ? 'text-accent' : 'text-dim'}`}>{Math.round(volume * 100)}%</span>
    </div>
  )
}

/** Convenience for pages: fetch the item then play it. */
export async function playItem(player: Pick<PlayerApi, 'play'>, id: number, from?: number) {
  const detail = await freshItem(id)
  player.play(detail, from)
}
