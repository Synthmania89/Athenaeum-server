import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate, useParams } from '@tanstack/react-router'
import { ArrowDown, ArrowLeft, ArrowRight, BookOpen, Check, CircleDashed, ExternalLink, GalleryHorizontalEnd, Grid3x3, Headphones, LayoutGrid, Play, RotateCcw, PencilLine, type LucideIcon } from 'lucide-react'
import { useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { api, ApiError, formatHours, img, isSquare, type ItemCard, type Role, type SeriesDetail } from '../api'
import { useMay, useMe } from '../auth'
import { Similar } from '../components/Similar'
import { SeriesWays } from '../components/Ways'
import { useInLibrary } from '../here'
import { Cells, gapOf, ranges } from '../components/Cells'
import { CardGrid } from '../components/CardGrid'
import { binding, ItemPoster } from '../components/Cards'
import { ExtActions, ExtMenu, ExtSections, Svg, useExtDetails } from '../components/ExtSlots'
import { GenreChips } from './Books'
import { CreditsButton, EditionsSection, languageName, SagaSection, SameSection, useAbout, VolumesSection } from '../components/About'
import { Path } from '../components/Path'
import { scopesOf } from '../components/target'
import { PeopleRow, peopleRows, type Maker } from '../components/People'
import { FORM_NAMES, Lane } from '../components/Shelf'
import { savePref } from '../userPrefs'
import { Rating } from '../components/Rating'
import { Lead, Summary } from '../components/Summary'
import { ThemeSong } from '../components/ThemeSong'
import { CompanionSection, useReadAndListen } from '../components/ReadListen'
import { ext, useExt, type DetailInfo } from '../ext'
import { titleParts } from '../titles'
import { Title } from '../components/Title'
import { Img } from '../components/Img'
import { Owl } from '../components/Logo'
import { AdminMenu, PeopleDialog, PersonOut } from '../components/later'
import { Spinner } from '../components/Modal'
import { playItem, useNow } from '../player/Player'
import { FeedButton, FeedSection } from '../podcasts/Podcasts'
import { ShowBody } from '../podcasts/Show'
import { locale, t } from '../i18n'
import { KeepSeries } from './Kept'

const STATUS: Record<string, string> = { ongoing: 'En cours', ended: 'Terminée', completed: 'Terminée', hiatus: 'En pause', cancelled: 'Annulée' }

const ids = (json: string) => { try { return JSON.parse(json) as Record<string, string | undefined> } catch { return {} } }

export function SeriesPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const me = useMe(), may = useMay()
  const qc = useQueryClient()
  const navigate = useNavigate()
  const player = useNow()
  const together = useReadAndListen()
  // A series that has its books in two languages in one folder shows those of one of them.
  const [tongue, setTongue] = useState<{ id: string; l: string } | null>(null), inTongue = tongue?.id === id ? tongue.l : null
  const { data: s, isLoading, error } = useQuery({ queryKey: ['series', Number(id), ...(inTongue ? [inTongue] : [])], queryFn: () => api.get<SeriesDetail>(`api/series/${id}?tongue=${inTongue ?? 'auto'}`) })
  // Its books are on the page of their saga now, or back in their folder.
  const went = error instanceof ApiError ? error.went : undefined
  useEffect(() => { if (went) void navigate({ to: '/series/$id', params: { id: String(went) }, replace: true }) }, [went, navigate])
  // A book that belongs to no series: its own page, and nothing in between.
  const only = s?.alone && s.items.length === 1 ? s.items[0].id : undefined
  useEffect(() => { if (only) void navigate({ to: '/item/$id', params: { id: String(only) }, replace: true }) }, [only, navigate])
  const [people, setPeople] = useState(false)
  const [out, setOut] = useState<Maker | null>(null)
  useInLibrary(s?.libraryId)
  const about = useAbout('series', s?.id)
  if (error instanceof ApiError && error.status === 404 && !went) return <div className="pt-28 text-center text-dim"><Owl pose="oops" size={260} className="mb-4" />{t('Page introuvable.')}</div>
  if (isLoading || !s || went || only) return <div className="pt-24"><Spinner /></div>

  const makers: [Role, string | null][] = [[s.kind === 'podcast' ? 'host' : 'author', s.authors], ['artist', s.artists], ['narrator', s.narrators]]
  const detail: DetailInfo = { ...s, type: 'series' }
  const square = isSquare(s.kind)
  const audio = s.kind === 'audiobook' || s.kind === 'podcast'
  const main = s.items.filter(i => !i.isSpecial)
  const specials = s.items.filter(i => i.isSpecial)
  const cont = s.items.find(i => i.id === s.continueItemId) ?? main[0] ?? s.items[0]
  // A book of a trilogy that is alone in its folder is called as on its own page.
  const book = s.items.length === 1 && s.items[0].saga && s.kind !== 'podcast' ? { ...s.items[0], title: s.items[0].title ?? s.name } : null
  const finishedAll = s.items.length > 0 && s.items.every(i => i.progress?.finished)
  const paired = cont ? s.companions[cont.id] ?? [] : []
  const started = s.items.some(i => (i.progress?.percent ?? 0) > 0)
  const read = s.items.reduce((n, i) => n + (i.progress?.finished ? 1 : i.progress?.percent ?? 0), 0)
  const unit = t(s.kind === 'podcast' ? 'épisodes' : audio || s.kind === 'book' ? 'livres' : main.some(i => i.numberKind === 'chapter') ? 'chapitres' : main.some(i => i.issued) ? 'numéros' : 'tomes')

  const unitOne = t(s.kind === 'podcast' ? 'épisode' : audio || s.kind === 'book' ? 'livre' : main.some(i => i.numberKind === 'chapter') ? 'chapitre' : main.some(i => i.issued) ? 'numéro' : 'tome')

  const open = (i: ItemCard) => {
    if (i.format === 'audio') void playItem(player, i.id)
    else void navigate({ to: '/read/$id', params: { id: String(i.id) } })
  }
  const markAll = async (finished: boolean) => {
    await api.post(`api/series/${s.id}/read-state?finished=${finished}`)
    void qc.invalidateQueries({ queryKey: ['series', s.id] }); void qc.invalidateQueries({ queryKey: ['home'] })
  }

  const lead = s.items.length > 1 && s.kind !== 'podcast'
  /** What it is about, what people think of it, who made it. `top`: at the top of its own tab. */
  const pageAbout = (top?: boolean) => (
        <div className={`grid ${top ? '' : 'mt-10'} grid-cols-[minmax(0,1fr)] gap-x-12 gap-y-8 lg:grid-cols-[minmax(0,1fr)_22rem]`}>
          <div>
            <GenreChips genres={s.genres} />
            {/* Of a series with its volumes, it stands at the top, under the name. */}
            {lead ? null : s.summary ? <Summary key={s.id} text={s.summary} /> : <p className="text-dim">{t('Aucun résumé.')}</p>}
            {/* What people think of it, then who made it, then the rest. */}
            <ExtSections detail={detail} />
            <PeopleRow people={about?.people} names={makers} onAdd={may('edit') ? () => setPeople(true) : undefined} onOut={may('edit') ? setOut : undefined} />
            {/* A single book: link it from here. In a series each book has its own page for it. */}
            {s.items.length === 1 && (s.kind === 'book' || s.kind === 'audiobook') && <CompanionSection item={{ card: s.items[0], seriesName: s.name }} companions={s.companions[s.items[0].id] ?? []} />}
            {s.items.length === 1 && s.kind !== 'podcast' && <>
              <SagaSection about={about} itemId={s.items[0].id} />
              <SameSection about={about} linked={(s.companions[s.items[0].id] ?? []).map(c => c.card.id)} pages={(s.ways?.list ?? []).map(w => w.seriesId)} />
              <EditionsSection itemId={s.items[0].id} workId={about?.workId} />
            </>}
            {s.kind !== 'podcast' && <Similar of="series" id={s.id} />}
          </div>
          <Details detail={detail} rows={[
            ...peopleRows(about?.people, makers),
            [t('Studio'), s.studios], [t('Éditeur'), s.publisher], [t('Langue'), languageName(s.language)], [t('Étiquettes'), s.tags],
          ]} links={s.links} foot={<CreditsButton about={about} />} />
        </div>
  )

  return (
    <div className="pb-12">
      <Backdrop backdrop={s.backdrop} banner={s.banner} poster={s.poster} cover={s.cover} />
      <div className="relative mx-auto -mt-[28vh] max-w-[1600px] px-4 sm:px-8">
        <div className="over flex flex-col gap-6 md:flex-row md:items-end md:gap-9">
          <div className={`mx-auto shrink-0 md:mx-0 md:self-start ${square ? 'w-56 md:w-72' : 'w-44 md:w-64'}`}>
            <div className={`card-img ${binding(square, s.kind)}`} style={{ aspectRatio: square ? '1' : '2 / 3' }}><Img k={s.cover} hash={s.blurhash} width={400} eager title={s.name} className="h-full w-full" /></div>
          </div>
          <div className="min-w-0 flex-1 pb-1 text-center md:text-start">
            <Path library={{ id: s.libraryId, name: s.libraryName }} within={s.within} />
            <h1 className="mt-1.5 text-[2rem] font-extrabold leading-[1.1] tracking-[-.025em] sm:text-5xl lg:text-[3.4rem]">{book ? <Title parts={titleParts(book, { series: s.name, kind: s.kind, alone: true })} /> : s.name}</h1>
            {s.originalName && s.originalName !== s.name && <div className="mt-1.5 text-dim">{s.originalName}</div>}
            <div className="facts mt-3.5 justify-center md:justify-start">
              {s.origin && <span title={t('Se lit {way}', { way: t(WAYS[s.reading ?? 'ltr']) })} className="flex items-center gap-1.5 font-semibold text-accent"><WayIcon way={s.reading} />{t(TYPES[s.origin])}</span>}
              {s.kind !== 'podcast' && s.items.length > 1 && <span className="font-semibold text-accent">{t(FORM_NAMES[s.form])}</span>}
              {s.year && <span>{s.year}</span>}
              {s.status && <span>{STATUS[s.status] ? t(STATUS[s.status]) : s.status}</span>}
              <Rating value={s.rating} about={about} kind={s.kind} />
              <span>{s.itemCount} {s.itemCount === 1 ? unitOne : unit}</span>
              {audio ? s.totalDuration > 0 && <span>{formatHours(s.totalDuration)}</span> : s.totalPages > 0 && <span>{t('{n} pages', { n: s.totalPages.toLocaleString(locale()) })}</span>}
              {s.ageRating && <span><span className="rounded-md border border-hair px-1.5 text-xs font-semibold">{s.ageRating}</span></span>}
              {s.custom && <span title={t('Modifiée à la main : les scans et les recherches automatiques n\'y touchent pas.')} className="flex items-center gap-1.5 text-accent"><PencilLine size={14} />{t('Personnalisée')}</span>}
            </div>
            {lead && s.summary && <Lead key={s.id} text={s.summary} />}
            <SeriesWays s={s} tongue={inTongue} onTongue={l => setTongue({ id, l })} />
            <div className="mt-5 flex flex-wrap items-center justify-center gap-2 md:justify-start">
              {cont && audio && paired.length > 0 && (
                <button className="btn btn-primary" onClick={() => void together(cont.id, paired[0].card.id)}>
                  <BookOpen size={18} />{started ? t('Reprendre avec le livre') : t('Écouter avec le livre')}
                  {s.items.length > 1 && <span className="font-normal opacity-75">· {cont.numberLabel ?? cont.number ?? cont.title}</span>}
                </button>
              )}
              {cont && audio && paired.length > 0 ? (
                <button className="btn btn-ghost" onClick={() => open(cont)}><Headphones size={18} />{t('Audio seulement')}</button>
              ) : cont && s.kind !== 'podcast' && (
                <button className="btn btn-primary" onClick={() => open(cont)}>
                  {audio ? <Headphones size={18} /> : cont.format === 'epub' ? <BookOpen size={18} /> : <Play size={18} />}
                  {started ? t('Reprendre') : audio ? t('Écouter') : t('Lire')}
                  {s.items.length > 1 && <span className="font-normal opacity-75">· {cont.numberLabel ?? cont.number ?? cont.title}</span>}
                </button>
              )}
              {cont && !audio && paired.length > 0 && <button className="btn btn-ghost" onClick={() => void together(paired[0].card.id, cont.id)}><Headphones size={18} />{t('Lire et écouter')}</button>}
              {s.kind === 'podcast' && me.isAdmin && <FeedButton seriesId={s.id} name={s.name} library={s.libraryId} rss={ids(s.providerIds).rss} />}
              <KeepSeries s={s} />
              <button className="btn btn-ghost btn-icon" title={finishedAll ? t('Marquer non lu') : t('Marquer comme lu')} onClick={() => void markAll(!finishedAll)}>
                {finishedAll ? <RotateCcw size={18} /> : <Check size={18} />}
              </button>
              <ThemeSong url={s.theme} />
              <ExtActions detail={detail} />
              {may('edit') || may('delete') ? <AdminMenu target={{ type: 'series', data: s }} /> : <ExtMenu detail={detail} />}
            </div>
            {s.items.length > 1 && started && (
              <div className="mx-auto mt-5 max-w-sm md:mx-0">
                <div className="meter"><span style={{ width: `${read / s.items.length * 100}%` }} /></div>
                <p className="mt-2 text-sm text-dim">{t('{n} sur {total} terminés', { n: s.items.filter(i => i.progress?.finished).length, total: s.items.length })}</p>
              </div>
            )}
          </div>
        </div>

        {out && <PersonOut name={out.name} roles={out.roles} scopes={scopesOf({ type: 'series', data: s })} onClose={() => setOut(null)} onDone={() => { for (const k of ['series', 'item', 'person', 'people', 'home', 'shelves', 'group']) void qc.invalidateQueries({ queryKey: [k] }) }} />}
        {people && <PeopleDialog target={{ type: 'series', data: s }} onClose={() => setPeople(false)} onSaved={() => { for (const k of [['series', s.id], ['series', s.id], ['person'], ['people'], ['home']]) void qc.invalidateQueries({ queryKey: k }) }} />}

        {s.kind !== 'podcast' && <Volumes key={s.id} title={`${unit[0].toUpperCase()}${unit.slice(1)}`} main={main} specials={specials} s={s} at={started && !finishedAll ? cont?.id : undefined} onOpen={open} />}

        {/* What plugins put on the page itself: the maps of its world, pictures about it. */}
        <ExtSections detail={detail} place="page" />
        {s.kind === 'podcast' ? <div className="mt-10"><ShowBody s={s} onPlay={open} about={<>{pageAbout(true)}<FeedSection seriesId={s.id} name={s.name} /></>} aside={(s.summary || (about?.people.length ?? 0) > 0) && <>
          {s.summary && <div><h2 className="sect-title mb-3">{t('À propos')}</h2><Summary key={s.id} text={s.summary} short /></div>}
          <PeopleRow people={about?.people} names={makers} />
        </>} /></div> : <>
          {pageAbout()}
          {s.items.length > 1 && (s.kind === 'book' || s.kind === 'audiobook') && s.providerIds !== '{}' && <VolumesSection seriesId={s.id} />}
        </>}
      </div>
    </div>
  )
}

const TYPES = { manga: 'Manga', manhwa: 'Manhwa', manhua: 'Manhua' }
const WAYS = { rtl: 'de droite à gauche', ltr: 'de gauche à droite', vertical: 'vers le bas, en continu' }
function WayIcon({ way }: { way: SeriesDetail['reading'] }) { const I = way === 'vertical' ? ArrowDown : way === 'rtl' ? ArrowLeft : ArrowRight; return <I size={15} strokeWidth={2.6} /> }

/** The picture behind a page: a strip on a wide screen and a tall picture on a phone, when there are; else the backdrop, or the cover out of focus. */
export function Backdrop({ backdrop, banner, poster, cover }: { backdrop: string | null; banner?: string | null; poster?: string | null; cover: string | null }) {
  return (
    <div className="melt relative h-[60vh] min-h-[380px] w-full overflow-hidden">
      {backdrop || banner || poster
        ? <Wide backdrop={backdrop} banner={banner} poster={poster} className="absolute inset-0 h-full w-full object-cover fade-in" />
        : cover && <img src={img(cover, 400)} alt="" className="absolute inset-0 h-full w-full scale-150 object-cover opacity-70 blur-3xl saturate-150" />}
      <div className="scrim-bottom absolute inset-0" />
    </div>
  )
}

/** The one of the three whose shape is nearest to that of the screen; the browser chooses before it loads anything. */
export function Wide({ backdrop, banner, poster, ...rest }: { backdrop: string | null; banner?: string | null; poster?: string | null } & React.ImgHTMLAttributes<HTMLImageElement>) {
  return (
    <picture className="contents">
      {poster && <source media="(max-aspect-ratio: 4/5)" srcSet={img(poster, 960)} />}
      {banner && <source media={backdrop ? '(min-aspect-ratio: 2/1)' : 'all'} srcSet={img(banner, 1920)} />}
      <img src={img(backdrop ?? banner ?? poster, 1920)} alt="" {...rest} />
    </picture>
  )
}

export function Details({ rows, links, detail, foot }: { rows: [string, ReactNode][]; links: { provider: string; name: string; url: string }[]; detail: DetailInfo; foot?: ReactNode }) {
  // Plugins add rows (file size, end time) and links (other sites, where to borrow or buy), grouped.
  const extra = useExtDetails(detail)
  const shown = rows.filter(([, v]) => v)
  const groups = new Map<string, typeof extra.links>()
  for (const l of extra.links) { const g = l.group ?? t('Liens'); if (!groups.has(g)) groups.set(g, []); groups.get(g)!.push(l) }
  const ownLinks = links.filter(l => !extra.links.some(x => x.url === l.url))
  if (shown.length === 0 && ownLinks.length === 0 && extra.rows.length === 0 && extra.links.length === 0) return null
  return (
    <div className="surface facts-panel h-fit">
      {shown.map(([k, v]) => <div key={k} className={typeof v === 'string' && /[\\/].*[\\/]/.test(v) ? 'wide' : undefined}><h3>{k}</h3><div>{v}</div></div>)}
      {extra.rows.map(r => (
        <div key={r.label} title={r.title}><h3><Svg html={r.icon} />{r.label}</h3><div>{r.value}</div></div>
      ))}
      {ownLinks.length > 0 && (
        <div className="wide">
          <h3>{t('Liens')}</h3>
          <div className="flex flex-wrap gap-1.5">
            {ownLinks.map(l => <a key={l.provider} href={l.url} target="_blank" rel="noreferrer" className="chip"><ExternalLink size={12} />{t(l.name)}</a>)}
          </div>
        </div>
      )}
      {[...groups.entries()].map(([g, list]) => (
        <div key={g} className="wide">
          <h3>{g}</h3>
          <div className="flex flex-wrap gap-1.5">
            {list.map(l => <a key={l.url} href={l.url} target="_blank" rel="noreferrer" title={l.title} className="chip">{l.icon ? <Svg html={l.icon} /> : <ExternalLink size={12} />}{l.label}</a>)}
          </div>
        </div>
      ))}
      {foot}
    </div>
  )
}

/** The books of the series, right under its name: on a shelf that opens where one is, or all of them on the page. */
type VolumesWay = 'lane' | 'grid' | 'cells'
const VOLUME_WAYS: [VolumesWay, string, LucideIcon][] = [['lane', 'Sur une étagère', GalleryHorizontalEnd], ['grid', 'Tout étaler', LayoutGrid], ['cells', 'En petites cases', Grid3x3]]

function Volumes({ title, main, specials, s, at, onOpen }: { title: string; main: ItemCard[]; specials: ItemCard[]; s: SeriesDetail; at?: number; onOpen: (i: ItemCard) => void }) {
  const [way, setWay] = useState<VolumesWay>(() => { try { const w = localStorage.getItem('ath.volumes'); return w === 'grid' || w === 'cells' ? w : 'lane' } catch { return 'lane' } })
  const spread = way !== 'lane', gap = useMemo(() => (s.kind === 'podcast' || main.some(i => i.issued) ? null : gapOf(main)), [main, s.kind])
  useExt()
  const square = isSquare(s.kind), only = s.items.length === 1
  const box = useRef<HTMLElement>(null)
  // The one that is being read is on the screen, with the one before it.
  useLayoutEffect(() => {
    const run = box.current?.querySelector<HTMLElement>('.lane-run'), cell = at ? box.current?.querySelector<HTMLElement>(`[data-item="${at}"]`) : null
    if (run && cell) run.scrollBy({ left: cell.getBoundingClientRect().left - run.getBoundingClientRect().left - (cell.offsetWidth + 18) })
  }, [at, way])
  if (main.length + specials.length === 0) return null
  // Magazines: a part for each year, the last one first. Their special issues have their place in the year.
  const years = [...new Set([...main, ...specials].map(i => i.issued?.slice(0, 4)).filter(Boolean))].sort().reverse()
  const parts = (years.length > 1 ? [...years.map(y => ({ key: y!, list: s.items.filter(i => i.issued?.startsWith(y!)) })), { key: t('Sans date'), list: s.items.filter(i => !i.issued) }] : [{ key: title, list: main }, { key: t('Hors-série'), list: specials }]).filter(p => p.list.length > 0)
  const rows = main.length > 72 ? 3 : main.length > 28 ? 2 : 1
  const card = (i: ItemCard) => <ItemPoster i={i} square={square} kind={s.kind} seriesName={s.name} seriesCover={s.cover} here alone={only} even={!spread} />
  const turn = (w: VolumesWay) => { setWay(w); savePref('ath.volumes', w) }
  return (
    <section ref={box} className="mt-10">
      <div className="mb-4 flex flex-wrap items-center gap-x-3 gap-y-2">
        <h2 className="sect-title">{parts[0].key}<small>{parts[0].list.length}</small></h2>
        {gap && <span className="gap-line"><CircleDashed size={15} />{t('Il manque :')} <b>{ranges(gap.numbers)}</b>{ext.missing({ series: s.id, name: s.name, kind: gap.kind, numbers: gap.numbers }).map((a, n) => <button key={n} title={a.title} onClick={() => a.run()}>{a.label}</button>)}</span>}
        {s.items.length > 4 && <div className="segments segments-icons ms-auto" role="group" aria-label={t('Présentation')}>{VOLUME_WAYS.map(([w, name, Icon]) => <button key={w} aria-pressed={way === w} onClick={() => turn(w)} title={t(name)} aria-label={t(name)}><Icon size={17} /></button>)}</div>}
      </div>
      {way === 'cells' ? <Cells items={[...main, ...specials]} gap={gap} at={at} onOpen={onOpen} /> : spread ? parts.map((p, n) => (
        <div key={p.key} className={n > 0 ? 'mt-10' : ''}>
          {n > 0 && <h2 className="sect-title mb-4">{p.key}<small>{p.list.length}</small></h2>}
          <CardGrid square={square}>{p.list.map(i => <div key={i.id} className="ath-cell">{card(i)}</div>)}</CardGrid>
        </div>
      )) : (
        <div className="lane-out">
          <Lane label={title} rows={rows} count={s.items.length}>
            {parts.map((p, n) => (
              <section key={p.key} className="lane-part" aria-label={p.key}>
                {n > 0 && <h3><span>{p.key}<small>{p.list.length}</small></span></h3>}
                {n === 0 && parts.length > 1 && <h3 aria-hidden>&nbsp;</h3>}
                <div className={`lane-books ${square ? 'lane-square' : ''}`} style={{ '--rows': Math.min(rows, p.list.length) } as React.CSSProperties}>{p.list.map(i => <div key={i.id} data-item={i.id} className="lane-cell">{card(i)}</div>)}</div>
              </section>
            ))}
          </Lane>
        </div>
      )}
    </section>
  )
}
