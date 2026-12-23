// Personal settings live on the server (they follow the user to any browser or device) with a
// copy in localStorage so pages read them instantly. On sign-in the server copy wins.
import { api, type Me } from './api'
import { applyFont, chooseFont } from './fonts'
import { getLang, setLang, type Lang } from './i18n'
import { applyTheme } from './theme'

type Prefs = Me['preferences']
let current: Prefs | null = null
let hydratedFor: number | null = null
let timer: number | undefined

function push() {
  window.clearTimeout(timer)
  timer = window.setTimeout(() => { if (current) void api.put('api/me/preferences', current).catch(() => {}) }, 700)
}

/** Apply what the account has saved: theme, font, language, reader and player settings. */
export function hydrate(me: Me) {
  // Once per user and page load: later redraws (a language change) must not bring old values back.
  if (hydratedFor === me.id) return
  hydratedFor = me.id
  current = { ...me.preferences, reader: { ...(me.preferences.reader ?? {}) } }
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
  if (!current) return
  current = { ...current, reader: { ...current.reader, [key]: String(value) } }
  push()
}

export function saveTheme(id: string) { applyTheme(id); if (current) { current = { ...current, theme: id }; push() } }
export function saveFont(id: string) { chooseFont(id); if (current) { current = { ...current, font: id }; push() } }
export function saveLanguage(id: Lang) { setLang(id); if (current) { current = { ...current, language: id }; push() } }
export function saveHiddenLibraries(ids: number[]) { if (current) { current = { ...current, hiddenLibraries: ids }; push() } }
