import type { ItemDetail, LibraryKind, SeriesDetail } from '../api'
import { t } from '../i18n'
import { countBooks } from './Shelf'

// What is corrected, and where: apart from the windows that do it, which only come when they are opened.

export type Target = { type: 'series'; data: SeriesDetail } | { type: 'item'; data: ItemDetail }
export const base = (t: Target) => `api/admin/${t.type === 'series' ? 'series' : 'items'}/${t.type === 'series' ? t.data.id : t.data.card.id}`

/** Where somebody is taken out of. `books`: how many it goes to, when it is not only the page. */
export interface Scope { key: string; label: string; help?: string; url: string; body?: object; books?: number }
/** The page of a series: it alone, or with all of its books. A book: it alone, or its whole series. A collection: all that is in it. */
export function scopesOf(of: Target | { type: 'group'; id: number; name: string; books: number; kind: LibraryKind }): Scope[] {
  if (of.type === 'group') return [{ key: 'all', label: t('Toute la collection et ses {books}', { books: countBooks(of.books, of.kind) }), url: `api/admin/groups/${of.id}`, books: of.books }]
  if (of.type === 'item') return [{ key: 'one', label: of.data.kind === 'podcast' ? t('Cet épisode seulement') : t('Ce livre seulement'), url: base(of) },
    ...(of.data.standalone ? [] : [{ key: 'all', label: t('Toute la série « {name} » et ses livres', { name: of.data.seriesName }), url: `api/admin/series/${of.data.card.seriesId}`, body: { books: true }, books: 2 }])]
  const n = of.data.items.length
  return n < 2 ? [{ key: 'one', label: t('Ce livre'), url: base(of) }] : [
    { key: 'page', label: t('Cette page seulement'), help: t('Ses livres gardent ce nom.'), url: base(of), body: { books: false } },
    { key: 'all', label: t('Cette page et ses {books}', { books: countBooks(n, of.data.kind) }), help: t('Le nom est retiré de chaque livre de la série, en une seule fois.'), url: base(of), body: { books: true }, books: n }]
}
