import { Owl } from '../components/Logo'
import { useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { BookOpen, ChevronLeft, ChevronRight, Headphones, Plus, Star } from 'lucide-react'
import { Fragment, useEffect, useState } from 'react'
import { useMe } from '../auth'
import { api, img, isSquare, itemLabel, kindLabel, type ContinueEntry, type Home as HomeData, type SeriesCard, type Spotlight } from '../api'
import { homeOrder } from '../ext'
import { homeHidden, homeRows } from '../components/HomeRows'
import { ExtHomeSection } from '../components/ExtSlots'
import { Img } from '../components/Img'
import { binding, ContinueCard, itemInfo, ItemPoster, SeriesPoster, seriesInfo, useVisible } from '../components/Cards'
import { Spinner } from '../components/Modal'
import { Row } from '../components/Row'
import { Welcome } from '../components/Welcome'
import { Wide } from './Series'
import { locale, t } from '../i18n'
import { seriesLabel, shelfName } from '../titles'

export function HomePage() {
  const me = useMe()
  // The user's own choice for the hero, or the server default.
  const mine = (() => {
    try { return new URLSearchParams([['spotlight', localStorage.getItem('ath.home.spotlight')], ['spotlightLibraries', localStorage.getItem('ath.home.spotlightLibraries')]].filter(x => x[1]) as string[][]).toString() } catch { return '' }
  })()
  const { data, isLoading } = useQuery({ queryKey: ['home', mine], queryFn: () => api.get<HomeData>(`api/home${mine ? `?${mine}` : ''}`), staleTime: 30_000 })
  const visible = useVisible()
  if (isLoading || !data) return <div className="pt-24"><Spinner /></div>
  const empty = data.libraries.length === 0
  const sections = homeRows() ?? (data.sections?.length ? data.sections : ['continue', 'upNext', 'recentlyAdded', 'recentlyUpdated'])
  // The libraries that this person does not want on this page; they are still theirs to open.
  const aside = homeHidden(), shelves = data.libraries.filter(r => !aside.includes(r.library.id))
  // Plugins may hide some cards (hidden content, "remove from Continue").
  const cont = data.continueItems.filter(c => visible(itemInfo(c.item, 'continue', c.kind, c.seriesName)))
  const next = data.upNext.filter(c => visible(itemInfo(c.item, 'upNext', c.kind, c.seriesName)))
  const shown = (list: SeriesCard[]) => list.filter(s => visible(seriesInfo(s, 'home')))
  const out = (list: ContinueEntry[]) => list.filter(c => visible(itemInfo(c.item, 'home', c.kind, c.seriesName)))
  const hour = new Date().getHours()
  const hello = t(hour < 5 ? 'Encore debout, {name} ?' : hour < 12 ? 'Bonjour, {name}' : hour < 18 ? 'Bon après-midi, {name}' : 'Bonsoir, {name}', { name: me.name })
  const rows: Record<string, React.ReactNode> = {
    continue: cont.length > 0 && <Row key="continue" title={<><span className="block text-[1.6rem] leading-tight sm:text-3xl">{hello}</span><span className="mt-1 block text-base font-medium text-dim">{t('On reprend où vous en étiez.')}</span></>}>{cont.map(c => <ContinueCard key={c.item.id} c={c} />)}</Row>,
    upNext: next.length > 0 && <Row key="upNext" title={t('À suivre')}>{next.map(c => <ContinueCard key={c.item.id} c={c} context="upNext" />)}</Row>,
    wanted: (data.wanted ?? []).length > 0 && <Row key="wanted" title={t('À lire')} to="/history" search={{ tab: 'want' }}>{out(data.wanted!).map(c => <ItemPoster key={c.item.id} i={c.item} square={isSquare(c.kind)} kind={c.kind} seriesName={c.seriesName} alone={c.alone} even />)}</Row>,
    recentlyAdded: shelves.map(r => shown(r.recentlyAdded).length > 0 && (
      <Row key={`a${r.library.id}`} title={<Titled what={t('Ajouts récents')} name={r.library.name} />} to="/library/$id" params={{ id: String(r.library.id) }}>
        {shown(r.recentlyAdded).map(s => <SeriesPoster key={s.id} s={s} square={isSquare(r.library.kind)} kind={r.library.kind} context="home" />)}
      </Row>
    )),
    recentlyUpdated: shelves.map(r => out(r.releases).length > 0 && (
      <Row key={`u${r.library.id}`} title={<Titled what={t('Nouvelles sorties')} name={r.library.name} />} to="/library/$id" params={{ id: String(r.library.id) }}>
        {out(r.releases).map(c => <Release key={c.item.id} c={c} />)}
      </Row>
    )),
  }
  return (
    <div className="pb-6">
      {data.spotlight.length > 0 ? <SpotlightHero items={data.spotlight} /> : <div style={{ height: 'var(--page-top)' }} />}
      <div className={data.spotlight.length > 0 ? 'relative z-10 -mt-14 sm:-mt-16' : ''}>
        <Welcome home={data} />
        {homeOrder(sections).map(k => <Fragment key={k}>{k.startsWith('plugin:') ? <ExtHomeSection id={k} /> : rows[k]}</Fragment>)}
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

/** The day of an episode, the year of a book. The day is that of the feed, wherever the reader is. */
const outOn = (published: string | null | undefined, year: number | null) => (published ? new Date(published).toLocaleDateString(locale(), { day: 'numeric', month: 'short', year: 'numeric', ...(published.includes('T00:00:00') ? { timeZone: 'UTC' } : {}) }) : year ? String(year) : null)

/** A book or an episode that came out: its own cover, and under its title the series and the date. */
function Release({ c }: { c: ContinueEntry }) {
  // The only book of its folder has no number to show, unless it is that of a trilogy.
  const i = !c.alone ? c.item : c.item.saga ? { ...c.item, title: c.item.title ?? c.seriesName } : { ...c.item, number: null, numberLabel: null, title: c.item.title ?? c.seriesName }
  const said = itemLabel(i, { series: c.seriesName, kind: c.kind, alone: c.alone }).includes(shelfName(c.seriesName, c.kind))
  return <ItemPoster i={i} square={isSquare(c.kind)} kind={c.kind} seriesName={c.seriesName} seriesCover={c.seriesCover} alone={c.alone} under={[outOn(c.publishedAt, c.item.year), c.alone || said ? null : c.seriesName].filter(Boolean).join(' · ')} />
}

const Titled = ({ what, name }: { what: string; name: string }) => <span>{name}<small>{what}</small></span>

/** The series of the day, one after the other: its picture across the page, its cover, and the covers of the others to choose from. */
function SpotlightHero({ items }: { items: Spotlight[] }) {
  const [i, setI] = useState(0)
  const [paused, setPaused] = useState(false)
  useEffect(() => {
    if (paused || items.length < 2) return
    const h = setInterval(() => setI(v => (v + 1) % items.length), 9000)
    return () => clearInterval(h)
  }, [paused, i, items.length])
  const s = items[i]
  const square = isSquare(s.kind)
  // About one book or one episode: its page first, and that of its series next to it.
  const one = s.item, book = one?.id ?? s.itemId
  const called = (x: Spotlight) => (x.item ? itemLabel(x.item, { series: x.name, kind: x.kind }) : seriesLabel(x))
  const name = called(s)
  const Icon = square ? Headphones : BookOpen
  const go = (n: number) => setI((n + items.length) % items.length)
  return (
    <section className="hero relative h-[74svh] max-h-[820px] min-h-[500px] w-full overflow-hidden" onMouseEnter={() => setPaused(true)} onMouseLeave={() => setPaused(false)}>
      <div className="melt absolute inset-0">{items.map((x, n) => (
        // No banner: the cover, blurred and enlarged, makes the background.
        x.backdrop || x.banner || x.poster
          ? <Wide key={x.id} backdrop={x.backdrop} banner={x.banner} poster={x.poster} className={`absolute inset-0 h-full w-full object-cover transition-opacity duration-1000 ${n === i ? 'opacity-100' : 'opacity-0'}`} loading={n === 0 ? 'eager' : 'lazy'} />
          : <img key={x.id} src={img(x.cover, 400)} alt="" className={`absolute inset-0 h-full w-full scale-125 object-cover blur-3xl transition-opacity duration-1000 ${n === i ? 'opacity-100' : 'opacity-0'}`} loading={n === 0 ? 'eager' : 'lazy'} />
      ))}
        <div className="scrim-left absolute inset-0" />
        <div className="scrim-bottom absolute inset-0" />
      </div>
      <div className="over absolute inset-x-0 bottom-20 flex items-end justify-between gap-8 px-4 sm:bottom-24 sm:px-8">
        <div key={s.id} className="flex min-w-0 max-w-4xl items-end gap-8 fade-in">
          {s.cover && (
            <Link to={book ? '/item/$id' : '/series/$id'} params={{ id: String(book ?? s.id) }} className="card hidden shrink-0 md:block" tabIndex={-1} aria-hidden>
              <div className={`card-img ${square ? 'h-48' : 'h-72'} ${binding(square, s.kind)}`} style={{ aspectRatio: square ? '1' : '2 / 3' }}><Img k={s.cover} hash={s.coverBlurhash} width={400} eager className="h-full w-full" /></div>
            </Link>
          )}
          <div className="min-w-0 pb-1">
            {s.cover && !s.backdrop && <div className={`card-img mb-5 w-32 md:hidden ${binding(square, s.kind)}`} style={{ aspectRatio: square ? '1' : '2 / 3' }}><Img k={s.cover} hash={s.coverBlurhash} width={400} eager className="h-full w-full" /></div>}
            {one && !name.includes(shelfName(s.name, s.kind)) && <Link to="/series/$id" params={{ id: String(s.id) }} className="mb-1.5 inline-block text-[1.02rem] font-semibold text-accent hover:underline">{s.name}</Link>}
            <h1 className={`mb-2.5 line-clamp-3 font-extrabold leading-[1.08] tracking-[-.025em] ${name.length > 44 ? 'text-[1.7rem] sm:text-4xl xl:text-[2.7rem]' : 'text-[2.1rem] sm:text-5xl xl:text-[3.6rem]'}`}>{name}</h1>
            <div className="mb-3 flex flex-wrap items-center gap-x-3 gap-y-1 text-[.95rem] text-fg/85">
              {s.authors && <span className="font-semibold">{s.authors.split(',')[0]}</span>}
              {outOn(s.publishedAt, s.year) && <span>{outOn(s.publishedAt, s.year)}</span>}
              {s.rating != null && <span className="flex items-center gap-1"><Star size={15} className="fill-current text-accent" />{s.rating.toFixed(1)}</span>}
            </div>
            {s.summary && <p className="line-clamp-3 max-w-2xl text-[.97rem] leading-relaxed text-fg/85 sm:text-[1.05rem]">{s.summary}</p>}
            <div className="mt-5 flex flex-wrap items-center gap-2">
              {book && <Link to="/item/$id" params={{ id: String(book) }} className="btn btn-primary"><Icon size={18} />{s.kind === 'podcast' ? t('Voir l\'épisode') : s.kind === 'book' || s.kind === 'audiobook' ? t('Voir le livre') : t('Voir le tome')}</Link>}
              {!s.itemId && <Link to="/series/$id" params={{ id: String(s.id) }} className={`btn ${one ? 'btn-ghost' : 'btn-primary'}`}>{!one && <Icon size={18} />}{s.kind === 'podcast' ? t('Voir le podcast') : t('Voir la série')}</Link>}
              <span className="chip hidden h-9 px-3.5 sm:inline-flex">{kindLabel(s.kind)}</span>
              {s.genres?.split(',').slice(0, 2).map(g => <span key={g} className="chip hidden h-9 px-3.5 sm:inline-flex">{g.trim()}</span>)}
            </div>
          </div>
        </div>
        {items.length > 1 && (
          <div className="hidden shrink-0 items-end gap-2 lg:flex">
            <button className="btn btn-ghost btn-icon mb-1.5 h-9 w-9" onClick={() => go(i - 1)} aria-label={t('Précédent')}><ChevronLeft size={18} className="flip" /></button>
            {items.map((x, n) => <button key={x.id} onClick={() => setI(n)} title={called(x)} aria-label={called(x)} aria-current={n === i} className="shelf-pick"><img src={img(x.cover, 200)} alt="" /></button>)}
            <button className="btn btn-ghost btn-icon mb-1.5 h-9 w-9" onClick={() => go(i + 1)} aria-label={t('Suivant')}><ChevronRight size={18} className="flip" /></button>
          </div>
        )}
      </div>
      {items.length > 1 && <div className="absolute end-4 flex gap-1.5 max-sm:bottom-[4.4rem] sm:bottom-20 sm:end-8 lg:hidden">{items.map((x, n) => <button key={x.id} onClick={() => setI(n)} aria-label={x.name} aria-current={n === i} className={`h-1.5 rounded-full transition-all ${n === i ? 'w-6 bg-accent' : 'w-1.5 bg-fg/40'}`} />)}</div>}
    </section>
  )
}
