// What the server keeps for whoever reads (src/AthenaeumServer/Journals): the same words here.
import type { ContinueEntry, LibraryKind } from './api'

export type BookState = 'want' | 'reading' | 'paused' | 'dropped' | 'finished'
/** As the server writes them in a reading. */
export type ReadState = 'reading' | 'finished' | 'paused' | 'dropped'
export interface Reading {
  id: number; item: ContinueEntry | null; itemId: number; title: string; maker: string | null; kind: LibraryKind; state: ReadState
  startedAt: string | null; endedAt: string | null; at: string; percent: number; seconds: number; sessions: number; pages: number; nth: number; rating: number | null; note: string | null; byHand: boolean
}
export interface Sitting { id: number; itemId: number; readId: number; startedAt: string; endedAt: string; seconds: number; from: number; to: number; pages: number; via: string; title: string | null; cover: string | null }
export interface BookJournal { /** Seconds for the whole book, at the pace of this person; null while nobody knows. */ pace: number | null; state: BookState | null; reads: Reading[]; sessions: number; seconds: number; last: string | null }
export const STATES: Record<BookState, string> = { want: 'À lire', reading: 'En cours|read', finished: 'Terminé|read', paused: 'En pause|read', dropped: 'Abandonné' }
export const VIAS: Record<string, string> = { web: 'Navigateur', android: 'Téléphone', mihon: 'Mihon', koreader: 'KOReader', kobo: 'Kobo', hand: 'Ajoutée à la main' }
