// Personal settings live on the server (they follow the user to any browser or device) with a
// copy in localStorage so pages read them instantly. On sign-in the server copy wins.
import type { Me } from './api'
import { applyFont, chooseFont } from './fonts'
import { getLang, setLang, type Lang } from './i18n'
import { applyTheme } from './theme'

type Prefs = Me['preferences']
type Changes = Partial<Omit<Prefs, 'reader'>> & { reader?: Record<string, unknown> }
let current: Prefs | null = null
let hydratedFor: number | null = null
let timer: number | undefined
/** Chosen here, and not yet known to the server. Only that is sent: another device chose things too, and what this page read of them may be old. */
let waiting: Changes = {}
const kept = () => `ath.prefs.changes.${hydratedFor}`
const some = () => Object.keys(waiting).length > 0

function push() {
  window.clearTimeout(timer)
  timer = window.setTimeout(send, 400)
}
function choose(c: Changes) {
  if (!current) return
  current = { ...current, ...c, reader: { ...current.reader, ...c.reader } } as Prefs
  waiting = { ...waiting, ...c, ...(waiting.reader || c.reader ? { reader: { ...waiting.reader, ...c.reader } } : {}) }
  push()
}
function keep() { try { if (some()) localStorage.setItem(kept(), JSON.stringify(waiting)); else localStorage.removeItem(kept()) } catch { /* off */ } }
function send() {
  if (!timer) return
  window.clearTimeout(timer)
  timer = undefined
  if (!some()) return
  // Kept until the server has them: it may be out of reach (books kept on the phone).
  keep()
  const sent = waiting, body = JSON.stringify(sent), who = hydratedFor
  // keepalive: a choice made just before the page is closed or reloaded still reaches the server. A browser takes 64 KB that way.
  void fetch('api/me/preferences/changes', { method: 'PUT', keepalive: body.length < 60_000, headers: { 'Content-Type': 'application/json' }, body }).then(r => {
    if (!r.ok || who !== hydratedFor) return
    // What was chosen again since stays to be sent.
    const { reader, ...rest } = waiting, still = Object.fromEntries(Object.entries(reader ?? {}).filter(([k, v]) => sent.reader?.[k] !== v))
    waiting = Object.fromEntries(Object.entries(rest).filter(([k, v]) => sent[k as keyof Changes] !== v)) as Changes
    if (Object.keys(still).length) waiting.reader = still
    keep()
  }).catch(() => {})
}
window.addEventListener('pagehide', send)
document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'hidden') send() })
window.addEventListener('ath:online', () => { if (hydratedFor && some()) push() })

/** Apply what the account has saved: theme, font, language, reader and player settings. */
export function hydrate(me: Me) {
  // Once per user and page load: later redraws (a language change) must not bring old values back.
  if (hydratedFor === me.id) return
  hydratedFor = me.id
  waiting = {}
  try { waiting = (JSON.parse(localStorage.getItem(kept()) ?? 'null') as Changes | null) ?? {}; localStorage.removeItem(`ath.prefs.unsent.${me.id}`) } catch { /* off */ }
  current = { ...me.preferences, ...waiting, reader: { ...(me.preferences.reader ?? {}), ...waiting.reader } } as Prefs
  if (some()) push()
  const p = current
  try { for (const [k, v] of Object.entries(p.reader)) localStorage.setItem(k, String(v)) } catch { /* storage off */ }
  if (p.theme) applyTheme(p.theme)
  if (p.font) { try { localStorage.setItem('ath.font', p.font) } catch { /* off */ } applyFont(p.font) }
  if (p.language && p.language !== getLang()) setLang(p.language as Lang)
  window.dispatchEvent(new Event('ath:prefs'))
}

/** A reader or player setting (stored under its localStorage key). */
export function savePref(key: string, value: string | number) {
  try { localStorage.setItem(key, String(value)) } catch { /* off */ }
  choose({ reader: { [key]: String(value) } })
}

export function saveTheme(id: string) { applyTheme(id); choose({ theme: id }) }
export function saveFont(id: string) { chooseFont(id); choose({ font: id }) }
export function saveLanguage(id: Lang) { setLang(id); choose({ language: id }) }
export function saveHiddenLibraries(ids: number[]) { choose({ hiddenLibraries: ids }) }
