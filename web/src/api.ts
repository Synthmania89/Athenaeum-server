import { t, tm } from './i18n'

// Typed client for Athenaeum Server. Every URL is relative ("api/...") so it resolves against
// <base href>, which the server sets to "/" or "/srv/" depending on how the page was opened.

export type LibraryKind = 'comic' | 'manga' | 'book' | 'audiobook' | 'podcast'
export type ItemFormat = 'archive' | 'pdf' | 'epub' | 'imageFolder' | 'audio'
export type NumberKind = 'none' | 'volume' | 'chapter' | 'issue' | 'episode'

export interface Progress { page: number; locator: string | null; position: number; percent: number; finished: boolean; updatedAt: string; pointer?: string | null }
export interface Library { id: number; name: string; kind: LibraryKind; sortOrder: number; adult: boolean; cover: string | null; blurhash: string | null; seriesCount: number; itemCount: number; lastScanAt: string | null }
/** Where a drawn series comes from: Japan, Korea or China. */
export type DrawnType = 'manga' | 'manhwa' | 'manhua'
export type ReadingWay = 'rtl' | 'ltr' | 'vertical'
export interface SeriesCard {
  id: number; libraryId: number; name: string; cover: string | null; blurhash: string | null; aspect: number; itemCount: number; year: number | null; authors: string | null; addedAt: string; updatedAt: string; readPercent: number
  kind?: LibraryKind | null; genres?: string | null; language?: string | null; status?: string | null; ageRating?: string | null; rating?: number | null
  totalPages?: number; totalDuration?: number; finished?: number; formats?: string[] | null; origin?: DrawnType | null
  /** The only book there is in it, when it belongs to a series of books. */
  only?: Pick<ItemCard, 'title' | 'fileName' | 'number' | 'numberKind' | 'numberLabel' | 'isSpecial' | 'saga' | 'sagaNumber'> | null
}
export interface ItemCard { id: number; seriesId: number; format: ItemFormat; saga?: string | null; sagaNumber?: number | null; number: number | null; numberKind: NumberKind; numberLabel: string | null; title: string | null; fileName: string; isSpecial: boolean; cover: string | null; blurhash: string | null; aspect: number; pageCount: number; duration: number; year: number | null; addedAt: string; progress: Progress | null; genres?: string | null }
/** An episode in the list of its show. */
export interface Episode { item: ItemCard; summary: string | null; publishedAt: string | null; rating: number | null; people: { id: number | null; name: string; role: Role; portrait: string | null; blurhash: string | null }[] }
export interface ContinueEntry { item: ItemCard; seriesName: string; libraryId: number; kind: LibraryKind; publishedAt?: string | null; seriesCover?: string | null; alone?: boolean }
export interface ExternalLink { provider: string; name: string; id: string; url: string }
export interface SeriesDetail {
  id: number; libraryId: number; libraryName: string; kind: LibraryKind; name: string; originalName: string | null; summary: string | null
  authors: string | null; narrators: string | null; genres: string | null; tags: string | null; publisher: string | null; language: string | null
  year: number | null; status: string | null; ageRating: string | null; cover: string | null; blurhash: string | null; aspect: number
  itemCount: number; totalPages: number; totalDuration: number; addedAt: string; updatedAt: string; lockedFields: string; providerIds: string
  coverLocked: boolean; backdrop: string | null; backdropBlurhash: string | null; rating: number | null; links: ExternalLink[]
  metadataFetchedAt: string | null; items: ItemCard[]; continueItemId: number | null
  /** Linked audiobooks or books, by item id. */
  companions: Record<string, Companion[]>
  origin: DrawnType | null
  /** How it is read when the person has not chosen; the choice of an administrator, if any. */
  reading: ReadingWay | null; readingMode: ReadingWay | null
  /** A strip for wide screens and a tall picture for phones, when there are. */
  banner: string | null; poster: string | null
  artists: string | null
  /** The address of the music of the page. */
  theme: string | null
  /** Changed by an administrator: the scans and the sources leave it alone. */
  custom: boolean
}
export interface Track { index: number; title: string | null; duration: number; offset: number; mime: string; size: number }
export interface Chapter { index: number; title: string; start: number; end: number }
export interface ItemDetail {
  card: ItemCard; libraryId: number; kind: LibraryKind; seriesName: string; seriesCover: string | null; seriesBackdrop: string | null; tags: string | null; ageRating: string | null; rating: number | null; summary: string | null
  authors: string | null; narrators: string | null; genres: string | null; publisher: string | null; language: string | null; isbn: string | null
  size: number; path: string; tracks: Track[]; chapters: Chapter[]; prevId: number | null; nextId: number | null; version: string
  providerIds: string; lockedFields: string; coverLocked: boolean; links: ExternalLink[]; metadataFetchedAt: string | null; publishedAt: string | null
  companions: Companion[]; origin: DrawnType | null; reading: ReadingWay | null
  saga: string | null; sagaNumber: number | null; seriesBanner: string | null; seriesPoster: string | null
  artists: string | null; guests: string | null; theme: string | null
  /** The summary is that of the series: this one has none of its own. */
  seriesSummary: boolean
  /** Changed by an administrator: the scans and the sources leave it alone. */
  custom: boolean
  /** The only book of its series. */
  alone: boolean
}
/** A book of a saga, and the one of the library that it is. */
export interface SagaVolume { number: number | null; title: string; year: number | null; itemId: number | null }
/** The other form of the same book: the text of an audiobook, or the audiobook of a text. */
export interface Companion { card: ItemCard; seriesName: string; libraryName: string; libraryId: number; kind: LibraryKind; authors: string | null; narrators: string | null }
export interface LinkCandidate { item: Companion; score: number; linked: boolean; linkedTo: number | null }
export interface Spotlight { id: number; libraryId: number; name: string; summary: string | null; year: number | null; genres: string | null; rating: number | null; authors: string | null; cover: string | null; coverBlurhash: string | null; coverAspect: number; backdrop: string | null; backdropBlurhash: string | null; itemCount: number; kind: LibraryKind; banner: string | null; poster: string | null
  /** The very book or episode this is about; the texts and the cover are then its own. */
  item: ItemCard | null; publishedAt: string | null; only?: SeriesCard['only'] }
export interface PagedSeries { total: number; items: SeriesCard[] }
export interface Home {
  spotlight: Spotlight[]
  spotlightSource: string
  sections: string[]
  continueItems: ContinueEntry[]
  upNext: ContinueEntry[]
  libraries: { library: { id: number; name: string; kind: LibraryKind }; recentlyAdded: SeriesCard[]; releases: ContinueEntry[] }[]
}
export interface Me { id: number; name: string; role: string; isAdmin: boolean; avatar: string | null; local: boolean; preferences: { hiddenLibraries: number[]; theme: string | null; font: string | null; language: string | null; reader: Record<string, string> } }
export interface AuthState { quick?: boolean; setupRequired: boolean; signedIn: boolean; user: { id: number; name: string; isAdmin: boolean } | null; siteName: string; version: string; ui: { font: string; theme: string; logo?: string; css: string | null; titles?: string[] }; portal: { url: string; name: string } | null }
export interface Candidate { provider: string; externalId: string; title: string; year: number | null; author: string | null; coverUrl: string | null; description: string | null; url: string | null; score: number
  /** The same book at other sources. */
  also: { provider: string; externalId: string; url: string | null }[] }
export type ImageKind = 'cover' | 'backdrop' | 'logo' | 'banner' | 'poster' | 'audiobookCover' | 'portrait'
export interface RemoteImage { provider: string; providerName: string; url: string; kind: ImageKind; label: string | null; language: string | null; width: number | null; height: number | null; author: string | null; license: string | null; licenseUrl: string | null; page: string | null; free: boolean
  /** A small one, for the list; and the entry that has it in full size, to send back with the choice. */
  thumb?: string | null; externalId?: string | null }
/** A source of pictures: what it has for this kind of library. `chosen`: one of those the server takes pictures from by itself. */
export interface ArtSource { key: string; name: string; kinds: ImageKind[]; configured: boolean; keyNeed: 'none' | 'optional' | 'required'; signupUrl: string | null; description: string | null; chosen: boolean }

export type Role = 'author' | 'artist' | 'narrator' | 'host' | 'guest'
export interface PersonCard { id: number; name: string; portrait: string | null; blurhash: string | null; books: number }
/** `searched`: the sources have been asked who it is. Until then, a portrait may still come. */
export interface Credited { id: number; name: string; role: Role; portrait: string | null; blurhash: string | null; searched: boolean }
/** Somebody the sources know under a name, with their numbers there. */
export interface FoundPerson { name: string; description: string | null; born: number | null; died: number | null; portraits: string[]; books: number | null; knownFor: string | null; sources: { provider: string; url: string | null }[]; ids: Record<string, string> }
export interface KnownPerson { id: number; name: string; portrait: string | null; blurhash: string | null; born: number | null; died: number | null; books: number }
/** Where a picture comes from. `generated`: the server drew it from the cover. */
export interface PictureCredit { use: string; provider: string; providerName: string; author: string | null; license: string | null; licenseUrl: string | null; page: string | null; generated: boolean }
export interface About {
  people: Credited[]
  /** The server is still looking for something: worth asking again in a moment. */
  more: boolean
  saga: { name: string; number: number | null; books: { number: number | null; book: ContinueEntry }[] } | null
  same: ContinueEntry[]; workId: number | null; pictures: PictureCredit[]; texts: { field: string; provider: string; providerName: string }[]
}
export interface PersonPage {
  id: number; name: string; summary: string | null; summaryCredit: string | null; summaryUrl: string | null; born: number | null; died: number | null; portrait: string | null; blurhash: string | null; credit: PictureCredit | null
  links: ExternalLink[]; roles: { role: Role; books: ContinueEntry[]; series: SeriesCard[] }[]; providerIds: string | null; lockedFields: string | null; searched: boolean
}
export interface Edition { id: number; format: 'print' | 'ebook' | 'audiobook'; title: string | null; isbn: string | null; asin: string | null; publisher: string | null; language: string | null; year: number | null; pages: number | null; duration: number | null; abridged: boolean; narrators: string | null; url: string | null; provider: string; providerName: string; mine: boolean }
export interface SourceTerms { data: string | null; pictures: string | null; credit: string | null; url: string | null; site: string | null; business: 'unknown' | 'yes' | 'ask' | 'no'; note: string | null; freePictures: boolean }

export class ApiError extends Error {
  status: number
  /** More about the error, untranslated (what another program answered). */
  detail?: string
  /** A series that is not there any more: the one its books are in now. */
  went?: number
  constructor(status: number, message: string, detail?: string, went?: number) { super(message); this.status = status; this.detail = detail; this.went = went }
}

async function request<T>(method: string, url: string, body?: unknown, signal?: AbortSignal): Promise<T> {
  const res = await fetch(url, {
    method, signal,
    credentials: 'same-origin',
    headers: body !== undefined && !(body instanceof FormData) ? { 'Content-Type': 'application/json' } : undefined,
    body: body === undefined ? undefined : body instanceof FormData ? body : JSON.stringify(body),
  }).catch((e: unknown) => { if (!signal?.aborted) window.dispatchEvent(new Event('ath:lost')); throw e })
  // A proxy that answers for a stopped server.
  if (res.status >= 502 && res.status <= 504 && !res.headers.has('x-offline')) window.dispatchEvent(new Event('ath:lost'))
  if (res.status === 401 && !url.startsWith('api/auth/')) {
    window.dispatchEvent(new Event('ath:unauthorized'))
  }
  if (!res.ok) {
    let message = res.statusText
    let detail: string | undefined, went: number | undefined
    try { const j = await res.json(); message = j.error ?? j.title ?? message; detail = j.detail; went = j.went } catch { /* not json */ }
    throw new ApiError(res.status, tm(message), detail, went)
  }
  if (res.status === 204 || res.headers.get('content-length') === '0') return undefined as T
  const type = res.headers.get('content-type') ?? ''
  return (type.includes('json') ? res.json() : undefined) as Promise<T>
}

export const api = {
  get: <T,>(url: string, signal?: AbortSignal) => request<T>('GET', url, undefined, signal),
  post: <T,>(url: string, body?: unknown) => request<T>('POST', url, body ?? {}),
  put: <T,>(url: string, body?: unknown) => request<T>('PUT', url, body ?? {}),
  del: <T,>(url: string) => request<T>('DELETE', url),
}

/** Cover or banner URL at the width the layout needs; the server picks the nearest pre-built size. */
export const img = (key: string | null | undefined, width: number) => (key ? `img/${key}/${width}` : undefined)
export const pageUrl = (itemId: number, page: number, version: string, width?: number) =>
  `api/items/${itemId}/pages/${page}?v=${version}${width ? `&w=${width}` : ''}`
export const trackUrl = (itemId: number, index: number) => `api/items/${itemId}/tracks/${index}`
export const fileUrl = (itemId: number) => `api/items/${itemId}/file`

export const isSquare = (kind: LibraryKind) => kind === 'audiobook' || kind === 'podcast'

export function formatDuration(seconds: number) {
  if (!seconds || seconds < 0) return '0:00'
  const h = Math.floor(seconds / 3600), m = Math.floor((seconds % 3600) / 60), s = Math.floor(seconds % 60)
  return h > 0 ? `${h}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}` : `${m}:${String(s).padStart(2, '0')}`
}

export function formatHours(seconds: number) {
  const h = Math.floor(seconds / 3600), m = Math.round((seconds % 3600) / 60)
  return h > 0 ? t('{h} h {m}', { h, m: String(m).padStart(2, '0') }) : t('{n} min', { n: m })
}

export { itemLabel } from './titles'

const KIND_LABELS: Record<LibraryKind, string> = {
  comic: 'BD / Comics', manga: 'Mangas', book: 'Livres', audiobook: 'Livres audio', podcast: 'Podcasts',
}
export const kindLabel = (k: LibraryKind) => t(KIND_LABELS[k])
