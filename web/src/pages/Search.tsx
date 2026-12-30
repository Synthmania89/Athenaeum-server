import { Owl } from '../components/Logo'
import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useSearch } from '@tanstack/react-router'
import { Building2, LibraryBig, Search } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { api, isSquare, type ItemCard, type LibraryKind, type PersonCard, type SeriesCard } from '../api'
import { PersonPoster } from '../components/People'
import { ItemPoster, SeriesPoster, seriesInfo, useVisible } from '../components/Cards'
import { ExtSearchSections } from '../components/ExtSlots'
import { Spinner } from '../components/Modal'
import { t } from '../i18n'

type Found = { card: SeriesCard; libraryName: string; kind: LibraryKind }
interface Results { people?: PersonCard[]; groups?: { id: number; name: string; role: 'collection' | 'studio'; libraryName: string }[]; themes?: Found[]; series: Found[]; items: { card: ItemCard; seriesName: string; libraryId: number; kind: LibraryKind }[] }

export function SearchPage() {
  const { q = '' } = useSearch({ strict: false }) as { q?: string }
  const visible = useVisible()
  const { data, isLoading } = useQuery({ queryKey: ['search', q], queryFn: () => api.get<Results>(`api/search?q=${encodeURIComponent(q)}&limit=40`), enabled: !!q })
  return (
    <div className="page max-w-[1900px]">
      <Field q={q} />
      {q && <h1 className="page-title mb-7">{t('Résultats pour « {q} »', { q })}</h1>}
      {!q ? <div className="py-10 text-center text-dim"><Owl pose="searching" size={230} className="mb-4" />{t('Un titre, une personne, une collection, un genre…')}</div>
        : isLoading ? <Spinner /> : !data || (data.series.length === 0 && data.items.length === 0 && !data.people?.length && !data.groups?.length && !data.themes?.length) ? <div className="py-12 text-center text-dim"><Owl pose="oops" size={220} className="mb-3" />{t('Rien trouvé.')}</div> : (
        <>
          {data.series.length > 0 && (
            <section className="mb-11">
              <h2 className="sect-title mb-4">{t('Séries')}<small>{data.series.length}</small></h2>
              <div className="cards-flow">{data.series.filter(s => visible(seriesInfo(s.card, 'search'))).map(s => <SeriesPoster key={s.card.id} s={s.card} square={isSquare(s.kind)} kind={s.kind} context="search" />)}</div>
            </section>
          )}
          {!!data.people?.length && (
            <section className="mb-11">
              <h2 className="sect-title mb-4">{t('Auteurs et narrateurs')}<small>{data.people.length}</small></h2>
              <div className="flex flex-wrap gap-x-6 gap-y-7">{data.people.map(p => <div key={p.id} className="w-28"><PersonPoster p={p} /></div>)}</div>
            </section>
          )}
          {!!data.groups?.length && (
            <section className="mb-11">
              <h2 className="sect-title mb-4">{t('Collections et studios')}<small>{data.groups.length}</small></h2>
              <div className="flex flex-wrap gap-2.5">{data.groups.map(g => (
                <Link key={g.id} to="/group/$id" params={{ id: String(g.id) }} className="surface flex items-center gap-3 px-4 py-3 transition-colors hover:border-accent">
                  <span className="grid h-10 w-10 shrink-0 place-items-center rounded-xl bg-accent-soft text-accent">{g.role === 'studio' ? <Building2 size={19} /> : <LibraryBig size={19} />}</span>
                  <span className="min-w-0 leading-tight"><span className="block truncate font-semibold">{g.name}</span><span className="text-sm text-dim">{g.libraryName}</span></span>
                </Link>))}</div>
            </section>
          )}
          {data.items.length > 0 && (
            <section className="mb-11">
              <h2 className="sect-title mb-4">{t('Livres, tomes et épisodes')}<small>{data.items.length}</small></h2>
              <div className="cards-flow">{data.items.map(i => <ItemPoster key={i.card.id} i={i.card} square={isSquare(i.kind)} kind={i.kind} seriesName={i.seriesName} />)}</div>
            </section>
          )}
          {!!data.themes?.length && (
            <section>
              <h2 className="sect-title mb-4">{t('Dans leurs genres et mots-clés')}<small>{data.themes.length}</small></h2>
              <div className="cards-flow">{data.themes.filter(s => visible(seriesInfo(s.card, 'search'))).map(s => <SeriesPoster key={s.card.id} s={s.card} square={isSquare(s.kind)} kind={s.kind} context="search" />)}</div>
            </section>
          )}
        </>
      )}
      {q && data && <ExtSearchSections q={q} found={data.series.length + data.items.length} />}
    </div>
  )
}

/** Where the header has no room for a field: here, and the results follow what is typed. */
function Field({ q }: { q: string }) {
  const navigate = useNavigate()
  const [text, setText] = useState(q)
  const input = useRef<HTMLInputElement>(null)
  useEffect(() => { if (input.current?.offsetParent && !q) input.current.focus() }, [q])
  useEffect(() => {
    if (text.trim() === q) return
    const h = setTimeout(() => void navigate({ to: '/search', search: { q: text.trim() }, replace: true }), 300)
    return () => clearTimeout(h)
  }, [text, q, navigate])
  return (
    <form role="search" className="find mb-6 lg:hidden" onSubmit={e => { e.preventDefault(); input.current?.blur() }}>
      <Search size={18} />
      <input ref={input} type="search" enterKeyHint="search" className="input !h-12 !text-base" placeholder={t('Rechercher…')} aria-label={t('Rechercher')} value={text} onChange={e => setText(e.target.value)} />
    </form>
  )
}
