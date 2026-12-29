import type { LibraryKind } from './api'

/** The fields of an entry, by the names the server gives them. */
export const FIELD_NAMES: Record<string, string> = {
  title: 'Titre', name: 'Nom', originalName: 'Titre original', saga: 'Saga et tome', authors: 'Auteurs', artists: 'Artistes', narrators: 'Narrateurs', guests: 'Invités', studios: 'Studios', summary: 'Résumé', genres: 'Genres', tags: 'Étiquettes',
  publisher: 'Éditeur', language: 'Langue', isbn: 'ISBN', year: 'Année', status: 'Statut', ageRating: 'Classification', rating: 'Note', cover: 'Couverture', backdrop: 'Fond et bandeau', origin: 'Origine et sens de lecture', ids: 'Identifiants',
}
/** Those that an entry of this kind has. */
export function FIELDS_OF(type: 'series' | 'item', kind: LibraryKind): string[] {
  const drawn = kind === 'comic' || kind === 'manga', heard = kind === 'audiobook', cast = kind === 'podcast'
  return type === 'series'
    ? ['name', 'originalName', 'authors', ...(cast ? [] : ['artists']), ...(heard ? ['narrators'] : []), ...(drawn ? ['studios'] : []), 'summary', 'genres', 'tags', 'publisher', 'language', 'year', 'status', 'ageRating', 'rating', 'cover', 'backdrop', ...(drawn ? ['origin'] : []), 'ids']
    : ['title', ...(cast ? ['guests'] : ['saga']), 'authors', ...(cast ? [] : ['artists']), ...(heard ? ['narrators'] : []), 'summary', 'genres', 'tags', 'publisher', 'language', ...(cast ? [] : ['isbn']), 'year', 'ageRating', 'rating', 'cover', 'ids']
}
