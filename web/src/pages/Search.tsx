import { Owl } from '../components/Logo'
import { useQuery } from '@tanstack/react-query'
import { useSearch } from '@tanstack/react-router'
import { api, isSquare, type ItemCard, type LibraryKind, type SeriesCard } from '../api'
import { ItemPoster, SeriesPoster, seriesInfo, useVisible } from '../components/Cards'
import { ExtSearchSections } from '../components/ExtSlots'
import { Spinner } from '../components/Modal'
import { t } from '../i18n'

interface Results { series: { card: SeriesCard; libraryName: string; kind: LibraryKind }[]; items: { card: ItemCard; seriesName: string; libraryId: number; kind: LibraryKind }[] }

export function SearchPage() {
  const { q } = useSearch({ strict: false }) as { q?: string }
  const visible = useVisible()
  const { data, isLoading } = useQuery({ queryKey: ['search', q], queryFn: () => api.get<Results>(`api/search?q=${encodeURIComponent(q ?? '')}&limit=40`), enabled: !!q })
  return (
    <div className="mx-auto max-w-[1900px] px-4 pt-20 sm:px-8">
      <h1 className="mb-6 text-2xl font-extrabold">{t('Résultats pour « {q} »', { q })}</h1>
      {isLoading ? <Spinner /> : !data || (data.series.length === 0 && data.items.length === 0) ? <div className="py-12 text-center text-dim"><Owl pose={q ? 'oops' : 'searching'} size={220} className="mb-3" />{t('Rien trouvé.')}</div> : (
        <>
          {data.series.length > 0 && (
            <section className="mb-10">
              <h2 className="mb-4 text-lg font-bold">{t('Séries')}</h2>
              <div className="flex flex-wrap gap-4">{data.series.filter(s => visible(seriesInfo(s.card, 'search'))).map(s => <SeriesPoster key={s.card.id} s={s.card} square={isSquare(s.kind)} kind={s.kind} context="search" />)}</div>
            </section>
          )}
          {data.items.length > 0 && (
            <section>
              <h2 className="mb-4 text-lg font-bold">{t('Livres, tomes et épisodes')}</h2>
              <div className="flex flex-wrap gap-4">{data.items.map(i => <ItemPoster key={i.card.id} i={i.card} square={isSquare(i.kind)} kind={i.kind} seriesName={i.seriesName} />)}</div>
            </section>
          )}
        </>
      )}
      {q && data && <ExtSearchSections q={q} found={data.series.length + data.items.length} />}
    </div>
  )
}
