import { useSyncExternalStore } from 'react'
import { api, img, itemLabel, pageUrl, trackUrl, fileUrl, type ItemCard, type ItemDetail, type Me } from './api'
import { logoFiles, savedLogo, type LogoStyle } from './components/Logo'
import { isPhoto, parseOwl } from './owls'
import { browserShelf, knowsWifi } from './shelf'
import { getLang } from './i18n'
import { currentTheme } from './theme'

/**
 * Books kept on the device, by the Android app (window.AthenaeumApp.offline) or by the browser itself (shelf.ts). It stores addresses and gives them back when the server
 * is out of reach; which addresses make up a book is decided here, so a new server never needs a new app for that.
 */
export interface Native { send(method: string, args: unknown): unknown; listen(hear: (s: Partial<State> & { one?: Kept }) => void): void }
export interface Kept { id: string; state: 'waiting' | 'running' | 'done' | 'error'; share: number; bytes: number; error?: string; version?: string; at?: number; info?: { title: string; item: ItemDetail } | null }
interface State { offline: boolean; wifiOnly: boolean; waiting: 'wifi' | 'network' | null; free: number; shell: string; items: Kept[] }

const app = (window as unknown as { AthenaeumApp?: { offline?: Native } }).AthenaeumApp?.offline
const native = app ?? browserShelf() as Native | undefined
export const canKeep = !!native
/** In a browser the download lives as long as the page; an app goes on by itself, and always knows whether it is on Wi-Fi. */
export const inBrowser = !!native && !app
export const hasWifi = !!app || (!!native && knowsWifi())

let state: State = { offline: false, wifiOnly: true, waiting: null, free: 0, shell: '', items: [] }
const listeners = new Set<() => void>()
let greeted = ''
const change = (next: State) => { const was = state.offline; state = next; listeners.forEach(f => f()); if (was !== next.offline) window.dispatchEvent(new Event(next.offline ? 'ath:offline' : 'ath:online')) }

native?.listen(s => {
  if (s.one) { const one = s.one; change({ ...state, waiting: s.waiting ?? null, items: state.items.map(k => (k.id === one.id ? { ...k, ...one, error: one.error } : k)) }) }
  else change({ ...state, ...s } as State)
})

export const offlineState = () => state
export const useOffline = () => useSyncExternalStore(f => { listeners.add(f); return () => { listeners.delete(f) } }, () => state)

export const keptId = (itemId: number) => `item-${itemId}`
export const keptOf = (itemId: number) => state.items.find(k => k.id === keptId(itemId))

/** Pages at the width of a big phone; a tablet gets them as they are. */
const PAGE_WIDTH = Math.min(screen.width, screen.height) >= 700 ? undefined : 1600

export function keep(item: ItemDetail) {
  if (!native) return
  const i = item.card
  const files: { url: string; size?: number; text?: string }[] = [{ url: `api/items/${i.id}`, text: JSON.stringify(item) }]
  for (const cover of new Set([i.cover, item.seriesCover])) if (cover) files.push({ url: img(cover, 800)!, size: 120_000 })
  if (i.format === 'epub') files.push({ url: fileUrl(i.id), size: item.size })
  else if (i.format === 'audio') for (const tr of item.tracks) files.push({ url: trackUrl(i.id, tr.index), size: tr.size })
  else for (let n = 0; n < i.pageCount; n++) files.push({ url: pageUrl(i.id, n, item.version, PAGE_WIDTH), size: Math.round(Math.min(item.size / Math.max(1, i.pageCount), PAGE_WIDTH ? 450_000 : Infinity)) })
  native.send('save', { id: keptId(i.id), version: item.version, info: { title: item.kind === 'podcast' ? `${item.seriesName} · ${itemLabel(i, { kind: 'podcast' })}` : itemLabel(i, { series: item.seriesName, kind: item.kind, alone: item.alone }), item }, files })
}

/** Several books of a series: the ones already here are left alone. */
export async function keepCards(cards: ItemCard[]) {
  for (const c of cards) if (!keptOf(c.id)) keep(await api.get<ItemDetail>(`api/items/${c.id}`))
}

export const unkeep = (id: string) => { native?.send('remove', { id }); change({ ...state, items: state.items.filter(k => k.id !== id) }) }
export const retryKept = () => native?.send('retry', {})
export const setWifiOnly = (on: boolean) => { change({ ...state, wifiOnly: on }); native?.send('wifiOnly', { on }) }

/** A request did not come through: the app looks whether the server is gone. */
export const lost = () => { if (!state.offline) native?.send('lost', {}) }
window.addEventListener('ath:lost', lost)

/** What the interface needs to open without the server, renewed when the server or the person's settings change. */
async function keepShell(me: Me) {
  if (!native || state.offline || state.items.length === 0) return
  const { version, files } = await api.get<{ version: string; files: { url: string; size: number }[] }>('api/offline/files')
  const [auth, libraries, scripts] = await Promise.all([api.get<{ version: string; ui: { css: string | null; logo?: string } }>('api/auth/state'), api.get('api/libraries'), api.get<{ type: string; url: string }[]>('api/plugins/client')])
  const theme = currentTheme(), style = savedLogo() ?? (auth.ui.logo as LogoStyle | undefined) ?? 'rainbow', owl = parseOwl(me.avatar)
  const pictures = [...logoFiles(theme, style), ...['asleep', 'oops', 'searching', 'listening'].map(p => `logo/owl-${p}.webp`),
    ...(isPhoto(me.avatar) ? [img(me.avatar, 200)!] : [`avatars/${owl.look}-${owl.plumage}.webp`, `avatars/back-${owl.backdrop}.webp`]), 'avatars/back-violet.webp']
  const texts = { 'api/me': me, 'api/auth/state': auth, 'api/libraries': libraries, 'api/plugins/client': scripts }
  // A change of theme or of plugins makes a new copy too: the files that did not change are not downloaded again.
  const mark = [version, auth.version, auth.ui.css ?? '', theme, style, me.avatar ?? '', getLang(), me.preferences.font ?? '', scripts.map(s => s.url).join()].join('|')
  if (mark === state.shell) return
  native.send('save', {
    id: 'shell', version: mark, info: null,
    files: [{ url: '' }, ...files, ...Object.entries(texts).map(([url, v]) => ({ url, text: JSON.stringify(v) })), ...pictures.map(url => ({ url, size: 60_000 })), ...scripts.filter(s => s.type !== 'words' || getLang() !== 'fr').map(s => ({ url: s.url.replace('{lang}', getLang()) })), ...(auth.ui.css ? [{ url: `api/branding/css?v=${auth.ui.css}` }] : [])],
  })
}

/** Somebody signs out. */
export const byeOffline = async () => { greeted = ''; if (inBrowser) await native?.send('bye', {}) }

/** Once the person is known. The shelf is theirs alone. */
export function startOffline(me: Me) {
  if (!native) return
  if (greeted !== String(me.id)) {
    greeted = String(me.id)
    native.send('hello', { user: greeted })
    // When a first book is kept, and whenever the app opens with some.
    let timer = 0
    const later = () => { window.clearTimeout(timer); timer = window.setTimeout(() => void keepShell(me).catch(() => {}), state.shell ? 4000 : 300) }
    let had = -1
    listeners.add(() => { if (state.items.length !== had) { had = state.items.length; if (had) later() } })
    window.addEventListener('ath:online', later)
  }
}
