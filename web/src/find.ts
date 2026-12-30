import { languageName } from './components/About'
import { t } from './i18n'

/** What somebody looks for. The server does the finding (Finder.cs): "a|b" is one or the other, "-a|b" none of them. */
export const FILTER_KEYS = ['lib', 'kind', 'genre', 'tag', 'author', 'artist', 'narrator', 'publisher', 'language', 'origin', 'status', 'age', 'format', 'state', 'missing', 'from', 'to', 'minPages', 'maxPages', 'minHours', 'maxHours', 'rating', 'days', 'holes', 'own'] as const
export type FilterKey = (typeof FILTER_KEYS)[number]
export type Filter = Partial<Record<FilterKey, string>>

export interface Choice { name: string; count: number }
export interface Choices {
  total: number; genres: Choice[]; tags: Choice[]; publishers: Choice[]; languages: Choice[]; origins: Choice[]; statuses: Choice[]; ages: Choice[]; formats: Choice[]
  years: { from: number; to: number } | null; pages: number; hours: number
}

export const STATE_NAMES: Record<string, string> = { unread: 'Pas commencés', want: 'À lire', reading: 'En cours|read', finished: 'Terminés', paused: 'En pause|read', dropped: 'Abandonnés' }
export const MISSING_NAMES: Record<string, string> = { cover: 'Couverture', summary: 'Résumé', genres: 'Genres', author: 'Auteur', year: 'Année', language: 'Langue', rating: 'Note', publisher: 'Éditeur' }
export const ORIGIN_NAMES: Record<string, string> = { manga: 'Mangas', manhwa: 'Manhwas', manhua: 'Manhuas' }
export const PAGES: [string, Filter][] = [['Moins de 150 pages', { maxPages: '150' }], ['150 à 400 pages', { minPages: '150', maxPages: '400' }], ['400 à 700 pages', { minPages: '400', maxPages: '700' }], ['Plus de 700 pages', { minPages: '700' }]]
export const HOURS: [string, Filter][] = [['Moins de 3 h', { maxHours: '3' }], ['3 à 10 h', { minHours: '3', maxHours: '10' }], ['10 à 20 h', { minHours: '10', maxHours: '20' }], ['Plus de 20 h', { minHours: '20' }]]
export const DAYS: [string, string][] = [['7', '7 jours'], ['30', '30 jours'], ['90', '3 mois'], ['365', '1 an']]

export const words = (v?: string): { not: boolean; any: string[] } => (!v ? { not: false, any: [] } : { not: v.startsWith('-'), any: (v.startsWith('-') ? v.slice(1) : v).split('|').filter(Boolean) })
export const write = (any: string[], not = false) => (any.length === 0 ? undefined : (not ? '-' : '') + any.join('|'))
export const clean = (f: Filter): Filter => Object.fromEntries(Object.entries(f).filter(([k, v]) => (FILTER_KEYS as readonly string[]).includes(k) && v != null && v !== '')) as Filter
export const isEmpty = (f: Filter) => Object.keys(clean(f)).length === 0
export const toParams = (f: Filter) => new URLSearchParams(clean(f) as Record<string, string>)

/** The fields of the house are called what the administrator called them; Filters.tsx learns them. */
const owned = new Map<string, string>(); export const learnOwn = (all: { key: string; name: string }[]) => all.forEach(o => owned.set(o.key, o.name)); const ownName = (k: string) => owned.get(k) ?? k

const one = (key: FilterKey, v: string) =>
  key === 'state' ? t(STATE_NAMES[v] ?? v) : key === 'language' ? languageName(v) ?? v : key === 'origin' ? t(ORIGIN_NAMES[v] ?? v) : key === 'missing' ? t('Sans {x}', { x: t(MISSING_NAMES[v] ?? v).toLowerCase() }) : key === 'format' ? v.toUpperCase() : v

/** What is asked, one line for each thing, with the filter that is left without it. */
export function told(f: Filter): { key: string; text: string; not: boolean; without: Filter }[] {
  const out: { key: string; text: string; not: boolean; without: Filter }[] = [], c = clean(f)
  const drop = (...keys: FilterKey[]) => { const r = { ...c }; keys.forEach(k => delete r[k]); return r }
  const between = (a: FilterKey, b: FilterKey, say: (x: string) => string) => { if (c[a] || c[b]) out.push({ key: a, not: false, without: drop(a, b), text: c[a] && c[b] ? say(`${c[a]} – ${c[b]}`) : c[a] ? `≥ ${say(c[a]!)}` : `≤ ${say(c[b]!)}` }) }
  for (const k of ['state', 'genre', 'tag', 'author', 'artist', 'narrator', 'language', 'format', 'origin', 'publisher', 'status', 'age', 'missing'] as const) {
    const { not, any } = words(c[k])
    any.forEach(v => out.push({ key: `${k}:${v}`, text: one(k, v), not, without: { ...drop(k), ...(any.length > 1 ? { [k]: write(any.filter(x => x !== v), not) } : {}) } }))
  }
  between('from', 'to', x => x); between('minPages', 'maxPages', x => t('{n} pages', { n: x })); between('minHours', 'maxHours', x => `${x} h`)
  if (c.rating) out.push({ key: 'rating', text: t('Note de {n} et plus', { n: c.rating }), not: false, without: drop('rating') })
  if (c.days) out.push({ key: 'days', text: t('Ajouté depuis {n} jours', { n: c.days }), not: false, without: drop('days') })
  if (c.own) { const [k, v] = [c.own.slice(0, c.own.indexOf(':')), c.own.slice(c.own.indexOf(':') + 1)]; out.push({ key: 'own', text: v === '*' ? ownName(k) : `${ownName(k)} : ${v === 'yes' ? t('Oui') : v}`, not: false, without: drop('own') }) }
  if (c.holes) out.push({ key: 'holes', text: t('Il manque des tomes'), not: false, without: drop('holes') })
  return out
}
