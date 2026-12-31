import { clean, told, type Filter } from './find'
import { worker } from './shelf'
import { useSyncExternalStore } from 'react'
import { api, type ContinueEntry, type Episode, type ItemCard, type LibraryKind, type Me, type SeriesCard, type ShelfPart } from './api'
import * as charts from './charts'
import { alsoLoad, getLang, locale, t, type Lang } from './i18n'
import { savePref } from './userPrefs'

/**
 * The plugin API of the web interface: `window.Athenaeum`.
 *
 * Plugin scripts (ClientAssets of a server plugin, loaded after sign-in) are plain JavaScript. They
 * register small functions that return data (badges, links, info rows, shortcuts...) and the interface
 * draws them in its own components, so they survive re-renders and follow the theme. Athenaeum Enhanced
 * is built on it. Everything here is additive: with no plugin, nothing changes.
 */

export type BadgePos = 'tl' | 'tr' | 'bl' | 'br'
/** A badge on a poster. `icon` is SVG markup (24×24 viewBox), `color`/`bg` any CSS colour. */
/** `tint`: the colour of the glass (server 2.0). `bg`, the older way, gives the same glass; with black letters it is lit from behind. */
/** `label` (with an icon and no text): a name that slides out of the icon while the card is pointed at. */
export interface Badge { pos: BadgePos; text?: string; icon?: string; label?: string; title?: string; color?: string; bg?: string; tint?: string; className?: string; order?: number }
export type CardContext = 'library' | 'home' | 'continue' | 'upNext' | 'series' | 'search'
export type CardInfo =
  | ({ type: 'series'; context: CardContext } & SeriesCard)
  | ({ type: 'item'; context: CardContext; kind?: LibraryKind; seriesName?: string } & ItemCard)
/** `group`, a collection (server 4.2): `{ id, name, series, items }`, the numbers of what is in it; only for the sections that are as wide as the page. */
export interface DetailInfo { type: 'series' | 'item' | 'group'; [k: string]: unknown }
export interface ExtLink { label: string; url: string; icon?: string; group?: string; title?: string }
export interface InfoRow { label: string; value: string; icon?: string; title?: string }
export interface ExtAction { label: string; icon?: string; run: () => void; title?: string; active?: boolean }
export type Scope = 'browse' | 'player' | 'reader' | 'any'
export interface Shortcut { id: string; keys: string; label: string; scope?: Scope; run: (e: KeyboardEvent) => void | boolean }
/** `badge`: a small number on a header button (things that wait), 0 or absent for none. */
/**
 * Where a plugin is set up (server 2.1.2). `configures`: the id of the plugin; its card in Administration › Plugins then has a "Configure"
 * button that leads here. `todo`: what is still missing before it works, shown on that card.
 */
export interface Configures { configures?: string; todo?: string | null }
export interface MenuEntry extends Configures { label: string; icon?: string; run: () => void; badge?: number }
/**
 * A page of its own at /p/<plugin>/<id>, drawn by the plugin into `el`; listed in the side menu unless `menu` is false. Since server 2.8: what
 * follows in the address (/p/<plugin>/<id>/<rest>) is in `at.rest`, and the page is drawn again when it changes; `tab` puts it next to the libraries
 * in the bar at the top; `bleed` gives it the whole width, from the top of the screen, for a picture that goes from edge to edge.
 */
/** `account`: something each person links or arranges for themselves; it is listed in "Linked accounts", in their profile (server 2.1.2). */
export interface PluginPage extends Configures { title: string; icon?: string; menu?: boolean; badge?: number; account?: { text: string; button: string; linked?: boolean } | null; tab?: boolean; bleed?: boolean; /** About what this person reads: a tab of "My readings", and no line of its own in the menu (server 4.1). */ mine?: boolean; render: (el: HTMLElement, at: { rest: string }) => void | (() => void) }
/** A section under the search results; `found` is how many the libraries gave. */
export type SearchSection = (el: HTMLElement, search: { q: string; found: number }) => void | (() => void)
export interface Marker { time: number; label?: string }
/** A section of a detail page drawn by the plugin itself into `el`; may return a cleanup function. */
/** Under the summary, beside the facts; or as wide as the page, right under the books of a series (server 4.2). */
export type SectionPlace = 'about' | 'page'
export type SectionRenderer = (el: HTMLElement, detail: DetailInfo) => void | (() => void)

/** A row of the home page (server 2.8). The administrator orders it with the others, or turns it off. `place`: where it stands until then; `next` is right after what was begun (server 4.1). */
export interface HomeSection { title: string; place?: 'first' | 'next' | 'middle' | 'last'; render: (el: HTMLElement) => void | (() => void) }

/**
 * What the covers of the interface are drawn from (server 2.8): a series, or a book or an episode, as `api/...` and IShelfHost give them. `under`: a
 * line under the title. `here`: on a shelf that already has the name of its series. `el`: anything else, drawn by the plugin.
 */
export type UiCard = { under?: string; here?: boolean } & (SeriesCard | ContinueEntry | { episode: Episode; show: Show } | { el: HTMLElement; key: string })
export interface Show { id: number; name: string; kind: LibraryKind; cover: string | null; blurhash: string | null; rating: number | null }
export interface UiDialog { title: string; wide?: boolean; render: (el: HTMLElement, close: () => void) => void | (() => void); foot?: (el: HTMLElement, close: () => void) => void; onClose?: () => void }
export interface UiBridge {
  /** A row that goes sideways, with a title and arrows. */
  row: (el: HTMLElement, x: { title?: string; note?: string; to?: string; cards: UiCard[]; inside?: boolean }) => () => void
  /** Covers that fill the width. */
  grid: (el: HTMLElement, x: { cards: UiCard[]; square?: boolean }) => () => void
  /** The shelf of the libraries (server 3.0.1): one to three rows that go sideways together, in parts with their names. A series stands there with its first covers, `hand`, behind it. */
  shelf: (el: HTMLElement, x: { parts: (Omit<ShelfPart, 'total'> & { total?: number })[]; kind: LibraryKind; rows?: number; label: string; bare?: boolean }) => () => void
  /** Episodes one under the other, of one show or of several. */
  episodes: (el: HTMLElement, x: { cards: { episode: Episode; show: Show }[]; named?: boolean }) => () => void
  dialog: (x: UiDialog) => { close: () => void }
  /** True when the person said yes. */
  confirm: (x: { title: string; text?: string; yes: string; danger?: boolean }) => Promise<boolean>
}

export interface PlayerBridge {
  state: () => { itemId: number | null; seriesId: number | null; title: string | null; playing: boolean; position: number; duration: number; rate: number; volume: number; chapters: { title: string; start: number; end: number }[]; kind: LibraryKind | null }
  toggle: () => void; play: () => void; pause: () => void; seek: (s: number) => void
  setRate: (r: number) => void; setVolume: (v: number) => void
  /** The sleep timer of the player (server 4.1): in so many minutes, or at the end of this chapter (1) or of a later one. */
  sleep: { in: (minutes: number) => void; after: (chapters: number) => void; off: () => void; state: () => { until: number | null; end: number | null; chapters: number; minutes: number } }
  /** Back or on by the seconds this person chose (server 4.1). */
  skip: (way: 1 | -1) => void
  playItem: (id: number, from?: number) => Promise<void>
}
export interface ReaderState { itemId: number; seriesId: number; format: string; page: number; count: number; locator: string | null; percent: number
  /** Title of the chapter that is open, for a book that has some (server 2.1.1). */
  chapter?: string | null }

/** What somebody filters, in a library or in all of them (server 4.1): `query` is what GET api/find takes, `text` says it in words, `title` when it is one thing (a genre). */
export interface Found { filter: Record<string, string>; query: string; title: string | null; text: string; total: number }

/** The volumes that a series does not have between two that it has (server 4.1). */
export interface Missing { series: number; name: string; kind: string; numbers: number[] }

/** Words chosen in a book that is open (server 4.1). `sentence`: the one they are in. `language`: that of the book, when it says it. `close`: puts the words down. */
export interface SelectionInfo { itemId: number; seriesId: number; book: string; text: string; sentence: string | null; language: string | null; chapter: string | null; close: () => void }

/** Something a person marked in a book (server 4.1): as GET api/me/marks gives it. */
export interface PassageInfo { id: number; itemId: number; book: string; text: string | null; note: string | null; chapter: string | null; color: string; page: number | null }

/** A line of the side menu that a plugin adds under the libraries (server 4.1): a collection that somebody pinned… */
export interface SideEntry { label: string; path: string; icon?: string; count?: number }

/** What is open: a book in a reader, or what the player plays (server 4.1). */
export interface Beside { where: 'reader' | 'player'; itemId: number; seriesId: number; kind: string }
/** Something beside a book that is open or listened to (server 4.1): a map, a list of who is who. The interface gives it its place; `render` fills it. */
export interface AsideTool { label: string; icon: string; render: (el: HTMLElement, at: Beside, close: () => void) => void | (() => void) }

/** What was chosen in a list (server 4.1): series, and the books among them that are alone. `close`: puts it all down. */
export interface Chosen { series: number[]; items: number[]; close: () => void }

type Fn<A, R> = (a: A) => R
const registry = {
  badges: new Map<string, Fn<CardInfo, Badge[] | null | undefined>>(),
  filters: new Map<string, Fn<CardInfo, boolean>>(),
  cardActions: new Map<string, Fn<CardInfo, ExtAction[] | null | undefined>>(),
  links: new Map<string, Fn<DetailInfo, ExtLink[] | null | undefined>>(),
  info: new Map<string, Fn<DetailInfo, InfoRow[] | null | undefined>>(),
  actions: new Map<string, Fn<DetailInfo, ExtAction[] | null | undefined>>(),
  sections: new Map<string, { render: SectionRenderer; place: SectionPlace }>(),
  shortcuts: new Map<string, Shortcut[]>(),
  menu: new Map<string, MenuEntry>(),
  header: new Map<string, MenuEntry>(),
  markers: new Map<string, Fn<number, Marker[] | null | undefined>>(),
  pages: new Map<string, PluginPage>(),
  search: new Map<string, SearchSection>(),
  menus: new Map<string, Fn<DetailInfo, ExtAction[] | null | undefined>>(),
  home: new Map<string, HomeSection>(),
  groups: new Map<string, Fn<number, string | null | undefined | Promise<string | null | undefined>>>(),
  commands: new Map<string, ExtAction>(),
  tools: new Map<string, Fn<Beside, AsideTool | null | undefined>>(),
  side: new Map<string, () => SideEntry[] | null | undefined>(),
  selection: new Map<string, Fn<SelectionInfo, ExtAction[] | null | undefined>>(),
  passages: new Map<string, Fn<PassageInfo, ExtAction[] | null | undefined>>(),
  missing: new Map<string, Fn<Missing, ExtAction[] | null | undefined>>(),
  finds: new Map<string, Fn<Found, ExtAction[] | null | undefined>>(),
  chosen: new Map<string, Fn<Chosen, ExtAction[] | null | undefined>>(),
  library: new Map<string, Fn<{ id: number; kind: LibraryKind; name: string; collections?: boolean }, ExtAction[] | null | undefined>>(),
}
let hideBuiltInBadges = false

// ------------------------------------------------------------------ change notification for React

let version = 0
const subscribers = new Set<() => void>()
export function refresh() { version++; subscribers.forEach(s => s()) }
const subscribe = (s: () => void) => { subscribers.add(s); return () => { subscribers.delete(s) } }
/** Components that draw plugin output re-render when a plugin registers something or calls refresh(). */
export const useExt = () => useSyncExternalStore(subscribe, () => version)

const safe = <T,>(what: string, f: () => T): T | null => { try { return f() } catch (e) { console.warn(`[Athenaeum plugin] ${what}`, e); return null } }
const collect = <A, R>(m: Map<string, Fn<A, R[] | null | undefined>>, arg: A, what: string): R[] =>
  [...m.entries()].flatMap(([id, f]) => safe(`${what} ${id}`, () => f(arg)) ?? [])

export const ext = {
  badges: (c: CardInfo) => collect(registry.badges, c, 'badges').sort((a, b) => (a.order ?? 0) - (b.order ?? 0)),
  hideBuiltInBadges: () => hideBuiltInBadges,
  visible: (c: CardInfo) => [...registry.filters.entries()].every(([id, f]) => safe(`filter ${id}`, () => f(c)) !== false),
  cardActions: (c: CardInfo) => collect(registry.cardActions, c, 'card action'),
  links: (d: DetailInfo) => collect(registry.links, d, 'links'),
  info: (d: DetailInfo) => collect(registry.info, d, 'info'),
  actions: (d: DetailInfo) => collect(registry.actions, d, 'actions'),
  sections: (place: SectionPlace) => [...registry.sections.entries()].filter(([, s]) => s.place === place).map(([id, s]): [string, SectionRenderer] => [id, s.render]),
  menu: () => [...registry.menu.values()],
  header: () => [...registry.header.values()],
  pages: () => [...registry.pages.entries()].map(([id, p]) => ({ path: `/p/${id.replace(':', '/')}`, ...p })),
  /** Where the plugin of that id is set up: a page of its own, or what its menu entry opens. */
  setup: (id: string): { path?: string; run?: () => void; todo?: string | null } | null => {
    const mine = (x: Configures) => x.configures?.toLowerCase() === id.toLowerCase()
    const page = [...registry.pages.entries()].find(([, p]) => mine(p))
    if (page) return { path: `/p/${page[0].replace(':', '/')}`, todo: page[1].todo }
    const entry = [...registry.menu.values()].find(mine)
    return entry ? { run: entry.run, todo: entry.todo } : null
  },
  page: (plugin: string, id: string) => registry.pages.get(`${plugin}:${id}`),
  search: () => [...registry.search.entries()],
  markers: (itemId: number) => collect(registry.markers, itemId, 'markers'),
  menus: (d: DetailInfo) => collect(registry.menus, d, 'menu'),
  library: (l: { id: number; kind: LibraryKind; name: string; collections?: boolean }) => collect(registry.library, l, 'library'),
  chosen: (c: Chosen) => collect(registry.chosen, c, 'chosen'),
  commands: () => [...registry.commands.values()],
  tools: (at: Beside) => [...registry.tools.entries()].flatMap(([id, f]): [string, AsideTool][] => { const x = safe(`beside ${id}`, () => f(at)); return x ? [[id, x]] : [] }),
  side: () => [...registry.side.entries()].flatMap(([id, f]) => safe(`side ${id}`, f) ?? []),
  selection: (s: SelectionInfo) => collect(registry.selection, s, 'selection'),
  passages: (p: PassageInfo) => collect(registry.passages, p, 'passage'),
  missing: (m: Missing) => collect(registry.missing, m, 'missing'),
  finds: (f: Found) => collect(registry.finds, f, 'filter'),
  /** The page a plugin has for a collection that a folder makes; null: that of the interface. */
  groupPage: async (id: number) => { for (const [k, f] of registry.groups) { try { const to = await f(id); if (to) return to } catch (e) { console.warn(`[Athenaeum plugin] group ${k}`, e) } } return null },
  groupPages: () => registry.groups.size,
  /** Under the names they have in the setting `home.sections`. */
  home: () => [...registry.home.entries()].map(([id, x]) => ({ id: `plugin:${id}`, ...x })),
}
/** The rows of the home page in their order: those of the setting, and the ones of plugins that it does not know yet. A row that was turned off is there with a "-". */
export const HOME_ROWS: [string, string][] = [['continue', 'Continuer'], ['upNext', 'À suivre'], ['wanted', 'À lire'], ['recentlyAdded', 'Ajouts récents (par bibliothèque)'], ['recentlyUpdated', 'Nouvelles sorties (par bibliothèque)']]
export function homeOrder(saved: string[]) {
  const order = saved.filter(k => !k.startsWith('-'))
  // A row that came with a new version stands in its place until somebody moves it or turns it off.
  if (!saved.includes('wanted') && !saved.includes('-wanted')) order.splice(Math.max(order.indexOf('continue'), order.indexOf('upNext')) + 1, 0, 'wanted')
  for (const s of ext.home()) {
    if (saved.includes(s.id) || saved.includes(`-${s.id}`)) continue
    const at = s.place === 'first' ? 0 : s.place === 'next' ? order.indexOf('continue') + 1 : s.place === 'last' ? order.length : Math.max(order.indexOf('continue'), order.indexOf('upNext')) + 1
    order.splice(at, 0, s.id)
  }
  return order
}

// ------------------------------------------------------------------ events

type Listener = (data: unknown) => void
const listeners = new Map<string, Set<Listener>>()
export function emit(event: string, data?: unknown) {
  listeners.get(event)?.forEach(l => safe(`event ${event}`, () => l(data)))
}
function on(event: string, fn: Listener) {
  if (!listeners.has(event)) listeners.set(event, new Set())
  listeners.get(event)!.add(fn)
  return () => { listeners.get(event)?.delete(fn) }
}

// ------------------------------------------------------------------ bridges set by the app

let me: Me | null = null
let navigateFn: (path: string) => void = p => { location.href = new URL(p.replace(/^\//, ''), document.baseURI).href }
let player: PlayerBridge | null = null
let reader: ReaderState | null = null
let path = '/'

export const bindMe = (m: Me) => { me = m }
export const bindNavigate = (f: (path: string) => void) => { navigateFn = f }
/** To a page of the site, from outside of the pages. */
export const goTo = (path: string) => navigateFn?.(path)
export const bindPlayer = (p: PlayerBridge) => { player = p }
let ui: UiBridge | null = null
export const bindUi = (u: UiBridge) => { ui = u }
export function setReader(s: ReaderState | null) { reader = s; emit('reader', s) }
export function setRoute(p: string) { if (p !== path) { path = p; emit('route', p) } }
const scope = (): Scope => (path.startsWith('/read/') ? 'reader' : 'browse')

// ------------------------------------------------------------------ keyboard

/** "Shift+H", "?", "K", "ArrowLeft", "Ctrl+K": letters upper-case; Shift only counts for letters and named keys. */
export function keyName(e: KeyboardEvent) {
  let k = e.key
  if (k === ' ') k = 'Space'
  const letter = k.length === 1 && /[a-z]/i.test(k)
  if (letter) k = k.toUpperCase()
  const mods = [e.ctrlKey && 'Ctrl', e.altKey && 'Alt', e.metaKey && 'Meta', e.shiftKey && (letter || k.length > 1) && 'Shift'].filter(Boolean)
  return [...mods, k].join('+')
}

function typing(t: EventTarget | null) {
  const el = t as HTMLElement | null
  if (!el) return false
  return el.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(el.tagName)
}

function onKey(e: KeyboardEvent) {
  if (e.defaultPrevented || e.isComposing || typing(e.target)) return
  const name = keyName(e)
  const here = scope()
  const audio = !!player?.state().itemId
  for (const list of registry.shortcuts.values()) {
    for (const s of list) {
      if (s.keys !== name) continue
      const sc = s.scope ?? 'browse'
      const ok = sc === 'any' || sc === here || (sc === 'player' && audio && here !== 'reader')
      if (!ok) continue
      const r = safe(`shortcut ${s.id}`, () => s.run(e))
      if (r !== false) { e.preventDefault(); e.stopPropagation(); return }
    }
  }
}

// ------------------------------------------------------------------ toast

function toast(message: string, tone: 'ok' | 'error' | 'info' = 'info', ms = 2600) {
  let host = document.getElementById('ath-ext-toasts')
  if (!host) {
    host = document.createElement('div')
    host.id = 'ath-ext-toasts'
    host.style.cssText = 'position:fixed;left:50%;bottom:calc(var(--player-h,0px) + var(--nav-h,0px) + 1.5rem);transform:translateX(-50%);z-index:100;display:flex;flex-direction:column;gap:.5rem;align-items:center;pointer-events:none'
    document.body.appendChild(host)
  }
  const el = document.createElement('div')
  el.className = 'glass fade-in'
  el.style.cssText = `pointer-events:auto;padding:.6rem 1rem;border-radius:.75rem;font-size:.875rem;font-weight:600;box-shadow:0 10px 30px rgba(0,0,0,.4);border:1px solid ${tone === 'error' ? 'rgba(248,113,113,.5)' : 'var(--line-dark, rgba(255,255,255,.1))'};color:${tone === 'error' ? '#fca5a5' : 'var(--fg)'}`
  el.textContent = message
  host.appendChild(el)
  setTimeout(() => { el.style.transition = 'opacity .3s'; el.style.opacity = '0'; setTimeout(() => el.remove(), 320) }, ms)
}

// ------------------------------------------------------------------ the public object

function makePublic(ns: string) {
  const reg = <V,>(m: Map<string, V>) => (id: string, v: V) => { m.set(`${ns}:${id}`, v); refresh(); return () => { m.delete(`${ns}:${id}`); refresh() } }
  return {
    badges: { register: reg(registry.badges), hideBuiltIn: (on = true) => { hideBuiltInBadges = on; refresh() } },
    cards: { registerFilter: reg(registry.filters), registerActions: reg(registry.cardActions) },
    details: { registerLinks: reg(registry.links), registerInfo: reg(registry.info), registerActions: reg(registry.actions), registerSection: (id: string, render: SectionRenderer, o?: { place?: SectionPlace }) => reg(registry.sections)(id, { render, place: o?.place === 'page' ? 'page' : 'about' }),
      /** For a plugin that draws the page of a collection itself (server 4.2): the wide sections of the others, in `el`. Gives back what takes them away. */
      drawSections: (el: HTMLElement, detail: DetailInfo) => { const ends = ext.sections('page').map(([id, render]) => { const one = document.createElement('div'); el.append(one); try { return render(one, detail) } catch (e) { console.warn('[Athenaeum plugin] section', id, e) } }); return () => { for (const f of ends) if (typeof f === 'function') f() } }, registerMenu: reg(registry.menus), /** What can be done about missing volumes: a small button beside them (server 4.1). */ registerMissing: reg(registry.missing) },
    home: { register: reg(registry.home) },
    library: { registerActions: reg(registry.library) },
    /** The charts of the interface (server 4.1): columns, lines, squares, a list with bars, a line without axes, a ring. They follow the theme and can be read as a table. */
    charts,
    /** Something to do, found by its name in the search field (server 4.1). `title`: other words for it. */
    commands: { register: reg(registry.commands) },
    /** A button in the readers and in the player that opens something beside the book (server 4.1). Null where there is nothing for this one. */
    beside: { register: reg(registry.tools) },
    /** Lines of the side menu, under the libraries (server 4.1). */
    side: { register: reg(registry.side) },
    /** Buttons beside a filter that is on, in a library or in Explore (server 4.1): to keep it, to do something with what it finds. */
    filters: {
      registerActions: reg(registry.finds),
      /** What a filter asks for, in the words of the person: "Fantasy, Not started". `query`: as in Found. */
      describe: (query: string) => told(clean(Object.fromEntries(new URLSearchParams(query)) as Filter)).map(x => (x.not ? `– ${x.text}` : x.text)).join(', '),
    },
    /** Buttons for what was chosen in a list (server 4.1): put in a collection, send somewhere. */
    chosen: { registerActions: reg(registry.chosen) },
    /** The page of a collection that a folder makes (IGroupHost), when the plugin has its own (server 3.0.1): the path for this number, or null. */
    groups: { registerPage: reg(registry.groups) },
    shortcuts: {
      register: (id: string, list: Shortcut[]) => { registry.shortcuts.set(`${ns}:${id}`, list); return () => registry.shortcuts.delete(`${ns}:${id}`) },
      keyName,
    },
    menu: { register: reg(registry.menu) },
    header: { register: reg(registry.header) },
    pages: { register: reg(registry.pages) },
    search: { registerSection: reg(registry.search) },
    player: {
      state: () => player?.state() ?? null,
      toggle: () => player?.toggle(), play: () => player?.play(), pause: () => player?.pause(),
      seek: (s: number) => player?.seek(s), setRate: (r: number) => player?.setRate(r), setVolume: (v: number) => player?.setVolume(v),
      playItem: (id: number, from?: number) => player?.playItem(id, from),
      get sleep() { return player?.sleep }, skip: (way: 1 | -1) => player?.skip(way),
      /** A bookmark at this moment, or the end of the one that is there (server 4.1). */
      bookmark: () => { window.dispatchEvent(new Event('ath:bookmark')) },
      registerMarkers: reg(registry.markers),
    },
    reader: {
      state: () => reader,
      /** Buttons for the words that are chosen in a book (server 4.1): a dictionary, a translation… */
      registerSelection: reg(registry.selection),
      /** Puts a bookmark where the reader is, or takes it away (server 4.1). */
      bookmark: () => { window.dispatchEvent(new Event('ath:bookmark')) },
    },
    /** What people mark in their books (server 4.1): a small button on each passage. */
    passages: { registerActions: reg(registry.passages) },
    /** Per-user values saved on the server with the account (roaming), under this plugin's name. */
    prefs: {
      get: (key: string) => { try { return localStorage.getItem(`ath.plugin.${ns}.${key}`) } catch { return null } },
      set: (key: string, value: string) => savePref(`ath.plugin.${ns}.${key}`, value),
    },
  }
}

/**
 * The words of the plugins (server 4.1): one file with those of all of them, in the language of the person and no other. The French text is
 * the key in ours, so French is nearly empty. A plugin holds the object of `A.words('Its.Assembly')`: { ru: { 'Texte': 'Текст' } }, filled as languages come.
 */
const WORDS: Record<string, Record<string, Record<string, string>>> = {}
/** What a plugin says of itself, its name, its settings: by our words, or by those it brought with it. A plugin does not wait for the next server to speak. */
export function said(text: string) {
  const ours = t(text); if (ours !== text) return ours
  for (const words of Object.values(WORDS)) { const its = words[getLang()]?.[text]; if (its) return its }
  return text
}
export async function loadWords(url: string) {
  const load = async (lang: Lang) => {
    const all = await api.get<Record<string, Record<string, string>>>(url.replace('{lang}', lang))
    for (const name of Object.keys(all)) (WORDS[name] ??= {})[lang] = all[name]
  }
  alsoLoad.add(load)
  await load(getLang())
}

export function installGlobal() {
  const w = window as unknown as Record<string, unknown>
  if (w.Athenaeum) return
  window.addEventListener('keydown', onKey, true)
  w.Athenaeum = {
    version: '4.1',
    /** One namespace per plugin: `const A = Athenaeum.plugin('enhanced')`. */
    plugin: (ns: string) => ({ ...base, ...makePublic(ns) }),
  }
  const base = {
    api: { get: api.get, post: api.post, put: api.put, del: api.del },
    base: () => document.baseURI,
    lang: () => getLang(),
    /** The translations of a plugin, by language, from the `words.xx.json` it embeds (server 4.1). `name`: that of its DLL. */
    words: (name: string) => (WORDS[name] ??= {}),
    /** For dates and numbers: toLocaleDateString(A.locale()). */
    locale: () => locale(),
    me: () => me,
    path: () => path,
    navigate: (p: string) => navigateFn(p),
    toast,
    refresh,
    /** After a plugin changed something on the server (server 3.0.3): the page asks for it again. refresh() only draws what it has. */
    reload: () => window.dispatchEvent(new Event('ath:reload')),
    on,
    /** Covers, rows, episodes and windows drawn by the interface itself (server 2.8). Each takes an element of its own and gives a function that takes them away. */
    get ui() { return ui },
    /** The service worker of this site (server 4.1): it shows the notices that a server sends to a browser. Started the first time that it is asked for; refused where the site is not on https. */
    worker,
  }
}
