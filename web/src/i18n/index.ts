// Interface languages. French is the source text: t('Accueil') returns the French string, or its
// translation from the active table. Adding a language = one file next to this one + two lines below.
import fr from './fr'

export type Lang = 'fr' | 'en' | 'es' | 'it' | 'pt' | 'de' | 'ru' | 'ja' | 'ar'
export const LANGUAGES: { id: Lang; name: string; locale: string; dir?: 'rtl' }[] = [
  { id: 'en', name: 'English', locale: 'en-CA' },
  { id: 'fr', name: 'Français', locale: 'fr-CA' },
  { id: 'es', name: 'Español', locale: 'es' },
  { id: 'it', name: 'Italiano', locale: 'it' },
  { id: 'pt', name: 'Português', locale: 'pt-BR' },
  { id: 'de', name: 'Deutsch', locale: 'de' },
  { id: 'ru', name: 'Русский', locale: 'ru' },
  { id: 'ja', name: '日本語', locale: 'ja' },
  // The digits 0-9, like everywhere else in the interface.
  { id: 'ar', name: 'العربية', locale: 'ar-u-nu-latn', dir: 'rtl' },
]
type Table = Record<string, string>
const tables: Partial<Record<Lang, Table>> = { fr }
/** The others are only downloaded by the people who read them. */
const files: Partial<Record<Lang, () => Promise<{ default: Table }>>> = {
  en: () => import('./en'), es: () => import('./es'), it: () => import('./it'), pt: () => import('./pt'), de: () => import('./de'), ru: () => import('./ru'), ja: () => import('./ja'), ar: () => import('./ar'),
}
const KEY = 'ath.lang'
const known = (id: string | null | undefined): Lang | null => LANGUAGES.find(l => l.id === id)?.id ?? null

function detect(): Lang {
  try { const saved = known(localStorage.getItem(KEY)); if (saved) return saved } catch { /* storage off */ }
  for (const wanted of navigator.languages ?? [navigator.language]) { const l = known(wanted?.toLowerCase().split('-')[0]); if (l) return l }
  return 'en'
}

let current: Lang = detect()
let wanted: Lang = current
let table: Table = tables[current] ?? fr

function wear(lang: Lang) {
  current = lang
  table = tables[lang] ?? fr
  document.documentElement.lang = lang
  document.documentElement.dir = LANGUAGES.find(l => l.id === lang)?.dir ?? 'ltr'
}
async function load(lang: Lang) { if (!tables[lang]) tables[lang] = (await files[lang]!()).default }

/** Before the first page is drawn. */
export const ready = load(current).then(() => wear(current), () => load('en').then(() => wear('en'), () => wear('fr')))

export const getLang = () => current
export const isRtl = () => document.documentElement.dir === 'rtl'
export function hasSavedLang() { try { return !!localStorage.getItem(KEY) } catch { return false } }
export const locale = () => LANGUAGES.find(l => l.id === current)?.locale ?? 'en-CA'

/** A number the way it is written in this language. */
export const num = (n: number) => n.toLocaleString(locale())

const fill = (text: string, vars?: Record<string, string | number | null | undefined>) => {
  if (vars) for (const [k, v] of Object.entries(vars)) text = text.split(`{${k}}`).join(v == null ? '' : String(v))
  return text
}

/** Translate; {name} placeholders are filled from vars. */
/** "En cours|read": a word that is one in French and several elsewhere (a book being read, a series that goes on, a task that runs). */
export const t = (text: string, vars?: Record<string, string | number | null | undefined>) => fill(table[text] ?? text.replace(/\|[a-z]+$/, ''), vars)

/** Plural helper: tn('{n} série', '{n} séries', n). In French, 0 is singular. */
export const tn = (one: string, many: string, n: number, more?: Record<string, string | number>) => t((current === 'fr' ? n < 2 : n === 1) ? one : many, { ...more, n })

/** A message of the server, which may hold a value: "Dossier introuvable : D:\Livres" goes by "Dossier introuvable : {x}". */
let patterns: { of: Table; list: [RegExp, string][] } | null = null
export function tm(text: string) {
  if (table[text]) return table[text]
  if (patterns?.of !== table) {
    patterns = { of: table, list: Object.keys(table).filter(k => k.includes('{x}')).map(k => [new RegExp(`^${k.split('{x}').map(p => p.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('(.+)')}$`, 's'), k]) }
  }
  for (const [re, key] of patterns.list) { const m = re.exec(text); if (m) return t(key, { x: m[1] }) }
  return text
}

/** What else speaks: the words of the plugins arrive with the language, never after it. */
export const alsoLoad = new Set<(lang: Lang) => Promise<unknown>>()

export function setLang(lang: Lang) {
  wanted = lang
  try { localStorage.setItem(KEY, lang) } catch { /* storage off */ }
  // Quick changes of mind: only the last one counts.
  void Promise.all([load(lang), ...[...alsoLoad].map(f => f(lang).catch(() => {}))]).then(() => { if (wanted === lang) { wear(lang); window.dispatchEvent(new Event('ath:lang')) } }, () => { /* no network: the language stays as it was */ })
}
