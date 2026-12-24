import { savePref } from './userPrefs'

/**
 * The music of a page, soft and once through. One player for the whole site: from a series to one of its books with the same music, it goes on
 * without starting again.
 */
const ON = 'ath.theme.song', VOLUME = 'ath.theme.volume'
export const themeSongOn = () => { try { return localStorage.getItem(ON) !== 'off' } catch { return true } }
export const themeSongVolume = () => { try { const n = Number(localStorage.getItem(VOLUME) ?? NaN); return n >= 0 && n <= 100 ? n : 30 } catch { return 30 } }

let audio: HTMLAudioElement | null = null
let now: string | null = null
let leaving: number | undefined, fading: number | undefined
/** What was asked for before the browser had seen a click: it plays nothing until then. */
let waiting: string | null = null

const changed = () => window.dispatchEvent(new Event('ath:theme'))
export const themeSongPlaying = (url: string) => now === url && !!audio && !audio.paused

function fade(to: number, ms: number, then?: () => void) {
  window.clearInterval(fading)
  if (!audio) return
  const a = audio, from = a.volume, start = performance.now()
  fading = window.setInterval(() => {
    const k = Math.min(1, (performance.now() - start) / ms)
    a.volume = Math.max(0, Math.min(1, from + (to - from) * k))
    if (k === 1) { window.clearInterval(fading); then?.() }
  }, 40)
}

/** What is being read or listened to: as long as there is something, no page plays its music. */
const holding = new Set<string>()
export function holdThemeSong(who: string, on: boolean) { if (on) { holding.add(who); stopThemeSong(220) } else holding.delete(who) }

/** `anyway`: asked for by a button, even when the account has it turned off. */
export function playThemeSong(url: string, anyway = false) {
  window.clearTimeout(leaving)
  if (!anyway && (!themeSongOn() || holding.size > 0)) return
  if (now === url && audio && !audio.ended) { if (audio.paused && anyway) void audio.play(); fade(themeSongVolume() / 100, 600); return }
  if (!audio) { audio = new Audio(); audio.addEventListener('ended', changed); audio.addEventListener('pause', changed); audio.addEventListener('playing', changed) }
  now = url; waiting = null
  audio.src = url; audio.volume = 0
  audio.play().then(() => fade(themeSongVolume() / 100, 1400)).catch((e: unknown) => {
    if ((e as DOMException)?.name === 'NotAllowedError' && now === url) waiting = url
  })
}

/** Leaving the page: a moment is left to the next one, which may have the same music. */
export function leaveThemeSong() { window.clearTimeout(leaving); leaving = window.setTimeout(() => stopThemeSong(400), 120) }
export function stopThemeSong(ms = 500) { waiting = null; if (!audio || audio.paused) { now = null; return } fade(0, ms, () => { audio?.pause(); now = null; changed() }) }

for (const e of ['pointerdown', 'keydown']) window.addEventListener(e, () => { if (waiting && waiting === now) { const url = waiting; waiting = null; now = null; playThemeSong(url) } }, { capture: true, passive: true })
document.addEventListener('visibilitychange', () => { if (document.hidden && audio && !audio.paused) { audio.pause() } })

export function setThemeSong(on: boolean) { savePref(ON, on ? 'on' : 'off'); if (!on) stopThemeSong(300); changed() }
export function setThemeSongVolume(v: number) { savePref(VOLUME, Math.round(v)); if (audio && !audio.paused) fade(v / 100, 120) }
