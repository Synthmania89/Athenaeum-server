import { Owl } from '../components/Logo'
import { useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { ChevronLeft, ChevronRight, Info, Plus, Star } from 'lucide-react'
import { Fragment, useEffect, useState } from 'react'
import { useMe } from '../auth'
import { api, img, isSquare, type Home as HomeData, type SeriesCard, type Spotlight } from '../api'
import { ContinueCard, itemInfo, SeriesPoster, seriesInfo, useVisible } from '../components/Cards'
import { Spinner } from '../components/Modal'
import { Row } from '../components/Row'
import { t } from '../i18n'

export function HomePage() {
  const me = useMe()
  // The user's own choice for the hero, or the server default.
  const mine = (() => { try { return localStorage.getItem('ath.home.spotlight') ?? '' } catch { return '' } })()
  const { data, isLoading } = useQuery({ queryKey: ['home', mine], queryFn: () => api.get<HomeData>(`api/home${mine ? `?spotlight=${mine}` : ''}`), staleTime: 30_000 })
  const visible = useVisible()
  if (isLoading || !data) return <div className="pt-24"><Spinner /></div>
  const empty = data.libraries.length === 0
  const sections = data.sections?.length ? data.sections : ['continue', 'upNext', 'recentlyAdded', 'recentlyUpdated']
  // Plugins may hide some cards (hidden content, "remove from Continue").
  const cont = data.continueItems.filter(c => visible(itemInfo(c.item, 'continue', c.kind, c.seriesName)))
  const next = data.upNext.filter(c => visible(itemInfo(c.item, 'upNext', c.kind, c.seriesName)))
  const shown = (list: SeriesCard[]) => list.filter(s => visible(seriesInfo(s, 'home')))
  const rows: Record<string, React.ReactNode> = {
    continue: cont.length > 0 && <Row key="continue" title={t('Continuer')}>{cont.map(c => <ContinueCard key={c.item.id} c={c} />)}</Row>,
    upNext: next.length > 0 && <Row key="upNext" title={t('À suivre')}>{next.map(c => <ContinueCard key={c.item.id} c={c} context="upNext" />)}</Row>,
    recentlyAdded: data.libraries.map(r => shown(r.recentlyAdded).length > 0 && (
      <Row key={`a${r.library.id}`} title={t('Ajouts récents · {name}', { name: r.library.name })} to="/library/$id" params={{ id: String(r.library.id) }}>
        {shown(r.recentlyAdded).map(s => <SeriesPoster key={s.id} s={s} square={isSquare(r.library.kind)} kind={r.library.kind} context="home" />)}
      </Row>
    )),
    recentlyUpdated: data.libraries.map(r => shown(r.recentlyUpdated).length > 0 && (
      <Row key={`u${r.library.id}`} title={t('Nouveaux tomes · {name}', { name: r.library.name })} to="/library/$id" params={{ id: String(r.library.id) }}>
        {shown(r.recentlyUpdated).map(s => <SeriesPoster key={s.id} s={s} square={isSquare(r.library.kind)} kind={r.library.kind} context="home" />)}
      </Row>
    )),
  }
  return (
    <div className="pb-10">
      {data.spotlight.length > 0 ? <SpotlightHero items={data.spotlight} /> : <div className="h-24" />}
      <div className={data.spotlight.length > 0 ? '-mt-16 relative z-10' : ''}>
        {sections.map(k => <Fragment key={k}>{rows[k]}</Fragment>)}
        {empty && (
          <div className="mx-auto max-w-lg px-6 py-20 text-center">
            <Owl pose="welcome" size={230} className="mb-4" />
            <p className="mb-2 text-lg font-semibold">{t('Aucune bibliothèque à afficher.')}</p>
            <p className="mb-6 text-sm text-dim">{me.isAdmin ? t('Ajoutez un dossier de BD, mangas, livres, livres audio ou podcasts : il apparaîtra ici et dans le menu du haut.') : t('Un administrateur doit d\'abord ajouter des bibliothèques, ou vous donner accès aux siennes.')}</p>
            {me.isAdmin && <Link to="/admin/libraries" className="btn btn-primary"><Plus size={16} />{t('Ajouter une bibliothèque')}</Link>}
          </div>
        )}
      </div>
    </div>
  )
}

/** Rotating hero with the series banner. */
function SpotlightHero({ items }: { items: Spotlight[] }) {
  const [i, setI] = useState(0)
  const [paused, setPaused] = useState(false)
  useEffect(() => {
    if (paused || items.length < 2) return
    const t = setInterval(() => setI(v => (v + 1) % items.length), 9000)
    return () => clearInterval(t)
  }, [paused, items.length])
  const s = items[i]
  return (
    <section className="relative h-[68vh] min-h-[420px] max-h-[760px] w-full overflow-hidden" onMouseEnter={() => setPaused(true)} onMouseLeave={() => setPaused(false)}>
      {items.map((x, n) => (
        // No banner: the cover, blurred and enlarged, makes the background.
        <img key={x.id} src={x.backdrop ? img(x.backdrop, 1920) : img(x.cover, 400)} alt=""
          className={`absolute inset-0 h-full w-full object-cover transition-opacity duration-1000 ${x.backdrop ? '' : 'scale-110 blur-2xl brightness-75'} ${n === i ? 'opacity-100' : 'opacity-0'}`} loading={n === 0 ? 'eager' : 'lazy'} />
      ))}
      <div className="scrim-left absolute inset-0" />
      <div className="scrim-bottom absolute inset-0" />
      <div key={s.id} className="absolute bottom-24 left-0 max-w-2xl px-4 sm:px-8 fade-in">
        <div className="mb-3 flex flex-wrap items-center gap-2 text-sm text-fg/90">
          {s.year && <span>{s.year}</span>}
          {s.rating != null && <span className="flex items-center gap-1"><Star size={14} className="fill-accent text-accent" />{s.rating.toFixed(1)}</span>}
          {s.genres?.split(',').slice(0, 3).map(g => <span key={g} className="chip">{g.trim()}</span>)}
        </div>
        <h1 className="mb-3 text-3xl font-extrabold leading-tight text-white drop-shadow-lg sm:text-5xl">{s.name}</h1>
        {s.summary && <p className="line-clamp-3 max-w-xl text-sm leading-relaxed text-fg/85 sm:text-base">{s.summary}</p>}
        <div className="mt-5 flex gap-2">
          <Link to="/series/$id" params={{ id: String(s.id) }} className="btn btn-primary"><Info size={18} />{t('Voir la série')}</Link>
        </div>
      </div>
      {items.length > 1 && (
        <div className="absolute bottom-24 right-4 flex items-center gap-2 sm:right-8">
          <button className="btn btn-ghost btn-icon h-9 w-9" onClick={() => setI((i - 1 + items.length) % items.length)}><ChevronLeft size={18} /></button>
          <div className="flex gap-1.5">{items.map((x, n) => <button key={x.id} onClick={() => setI(n)} className={`h-1.5 rounded-full transition-all ${n === i ? 'w-6 bg-accent' : 'w-1.5 bg-white/40'}`} />)}</div>
          <button className="btn btn-ghost btn-icon h-9 w-9" onClick={() => setI((i + 1) % items.length)}><ChevronRight size={18} /></button>
        </div>
      )}
    </section>
  )
}
