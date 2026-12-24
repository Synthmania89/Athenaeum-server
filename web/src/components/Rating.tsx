import { Star } from 'lucide-react'
import type { About, LibraryKind } from '../api'
import { t } from '../i18n'

/** The rating out of ten; where it comes from is said when the pointer rests on it. */
export function Rating({ value, about, kind }: { value: number | null; about: About | undefined; kind: LibraryKind }) {
  if (value == null) return null
  const from = about?.texts.find(x => x.field === 'rating')
  const title = !from ? undefined : kind === 'podcast' && from.provider === 'itunes' ? t('Moyenne des derniers avis écrits sur Apple Podcasts') : t('Note de {source}', { source: from.providerName })
  return <span className="flex items-center gap-1" title={title}><Star size={15} className="fill-current text-accent" />{value.toFixed(1)}</span>
}
