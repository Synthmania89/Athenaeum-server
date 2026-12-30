import { useSyncExternalStore } from 'react'

/**
 * A voice for a text. A browser has its own (the voices of the system, or of the network); the Android app lends that of the phone, since a page
 * inside an app has none: `window.AthenaeumVoice`, and the event "ath:spoken" when a piece is finished.
 */
export interface Voice { id: string; name: string; lang: string; /** On the device: it also speaks without a network. */ here: boolean }
interface AppVoice { voices(): string; speak(id: string, text: string, voice: string, lang: string, rate: number): void; stop(): void }
const app = (window as unknown as { AthenaeumVoice?: AppVoice }).AthenaeumVoice

let voices: Voice[] = []
const subs = new Set<() => void>()
function read() {
  const had = voices.length
  try {
    voices = app ? JSON.parse(app.voices()) as Voice[] : 'speechSynthesis' in window ? speechSynthesis.getVoices().map(v => ({ id: v.voiceURI, name: v.name.replace(/^Microsoft |^Google /, m => m), lang: v.lang.replace('_', '-'), here: v.localService })) : []
  } catch { voices = [] }
  if (had || voices.length) subs.forEach(f => f())
}
if (app) window.addEventListener('ath:voices', read)
else if ('speechSynthesis' in window) speechSynthesis.addEventListener?.('voiceschanged', read)
read()
export const canSpeak = () => !!app || 'speechSynthesis' in window && 'SpeechSynthesisUtterance' in window
const subscribe = (f: () => void) => { subs.add(f); return () => { subs.delete(f) } }
export const useVoices = () => useSyncExternalStore(subscribe, () => voices)
/** Those of a language first; of two, the one that lives on the device. */
export const voicesFor = (all: Voice[], lang: string | null) => { const l = lang?.slice(0, 2).toLowerCase(); return all.filter(v => !l || v.lang.toLowerCase().startsWith(l)).sort((a, b) => Number(b.here) - Number(a.here) || a.name.localeCompare(b.name)) }

let turn = 0
export function hush() { turn++; try { if (app) app.stop(); else if ('speechSynthesis' in window) speechSynthesis.cancel() } catch { /* nothing was speaking */ } }

/** `done(false)`: it could not be said. `word`: the letter where the voice is, for those that tell. */
export function say(text: string, o: { voice: string | null; lang: string | null; rate: number }, done: (ok: boolean) => void, word?: (at: number) => void) {
  hush()
  const mine = turn, end = (ok: boolean) => { if (mine === turn) done(ok) }
  if (app) {
    const id = `ath${mine}`
    const heard = (e: Event) => { const d = (e as CustomEvent<{ id: string; ok: boolean }>).detail; if (d?.id !== id) return; window.removeEventListener('ath:spoken', heard); end(d.ok) }
    window.addEventListener('ath:spoken', heard)
    app.speak(id, text, o.voice ?? '', o.lang ?? '', o.rate)
    return
  }
  const u = new SpeechSynthesisUtterance(text)
  const v = speechSynthesis.getVoices().find(x => x.voiceURI === o.voice)
  if (v) { u.voice = v; u.lang = v.lang } else if (o.lang) u.lang = o.lang
  u.rate = o.rate
  u.onend = () => end(true)
  u.onerror = e => { if (e.error !== 'interrupted' && e.error !== 'canceled') end(false) }
  if (word) u.onboundary = e => { if (mine === turn) word(e.charIndex) }
  // Some browsers lose what is asked right after a "stop".
  window.setTimeout(() => { if (mine === turn) speechSynthesis.speak(u) }, 30)
}
