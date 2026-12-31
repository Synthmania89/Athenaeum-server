import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { BookOpen, BookOpenText, ChevronLeft, ChevronRight, Download, Headphones, Play, PencilLine } from 'lucide-react'
import { useState, useMemo } from 'react'
import { api, fileUrl, formatHours, isSquare, type Role, type SeriesDetail, type ItemDetail } from '../api'
import { useMay, useMe } from '../auth'
import { Img } from '../components/Img'
import { AdminMenu, PeopleDialog, PersonOut } from '../components/later'
import { Spinner } from '../components/Modal'
import { playItem, useNow, usePlayer } from '../player/Player'
import { Backdrop, Details } from './Series'
import { ExtActions, ExtMenu, ExtSections } from '../components/ExtSlots'
import { chaptersOf, QueueButton } from '../player/Side'
import { Chapters } from '../reader/Panel'
import { GenreChips } from './Books'
import { BookPassages } from './Passages'
import { CreditsButton, EditionsSection, languageName, SagaSection, SameSection, useAbout } from '../components/About'
import { scopesOf } from '../components/target'
import { PeopleRow, peopleRows, type Maker } from '../components/People'
import { Rating } from '../components/Rating'
import { Summary } from '../components/Summary'
import { ThemeSong } from '../components/ThemeSong'
import { CompanionSection, useReadAndListen } from '../components/ReadListen'
import type { DetailInfo } from '../ext'
import { shelfName, titleParts } from '../titles'
import { Title } from '../components/Title'
import { useInLibrary } from '../here'
import { BookParts } from '../components/BookParts'
import { OwnFields } from '../components/OwnFields'
import { Similar } from '../components/Similar'
import { ItemWays } from '../components/Ways'
import { Path } from '../components/Path'
import { useLibraries } from '../components/Layout'
import { binding } from '../components/Cards'
import { locale, t, tn } from '../i18n'
import { freshItem } from '../progress'
import { KeepButton } from './Kept'
import { MyReadings, StateButton, useBookJournal } from '../components/ReadState'

export function ItemPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const me = useMe(), may = useMay()
  const qc = useQueryClient()
  const navigate = useNavigate()
  const player = useNow()
  const together = useReadAndListen()
  const { data: d, isLoading } = useQuery({ queryKey: ['item', Number(id)], queryFn: () => freshItem(Number(id)) })
  const [people, setPeople] = useState(false)
  const [out, setOut] = useState<Maker | null>(null)
  // A book that belongs to no series: its page is also that of its folder, with what the menu and the plugins do there.
  const whole = useQuery({ queryKey: ['series', d?.card.seriesId], queryFn: () => api.get<SeriesDetail>(`api/series/${d!.card.seriesId}`), enabled: !!d?.standalone }).data
  useInLibrary(d?.libraryId)
  const about = useAbout('item', d?.card.id)
  const lib = useLibraries().data?.find(l => l.library.id === d?.libraryId)?.library.name
  if (isLoading || !d) return <div className="pt-24"><Spinner /></div>

  const i = d.card
  const parts = titleParts(i, { series: d.seriesName, kind: d.kind, alone: d.alone }), name = parts.map(p => p.before + p.text).join('')
  const makers: [Role, string | null][] = [[d.kind === 'podcast' ? 'host' : 'author', d.authors], ['artist', d.artists], ['narrator', d.narrators], ['guest', d.guests]]
  const detail: DetailInfo = { ...d, type: 'item', id: i.id }
  const all: DetailInfo | null = !d.standalone ? detail : whole ? { ...whole, type: 'series' } : null
  const square = isSquare(d.kind)
  const audio = i.format === 'audio'
  const readable = i.format === 'archive' || i.format === 'pdf' || i.format === 'imageFolder' || i.format === 'epub'
  const pct = i.progress?.finished ? 1 : i.progress?.percent ?? 0
  const playingThis = player.item?.card.id === i.id

  const mark = async (finished: boolean) => {
    if (finished) await api.put(`api/items/${i.id}/progress`, { finished: true, percent: 1, page: Math.max(0, i.pageCount - 1), position: i.duration })
    else await api.del(`api/items/${i.id}/progress`)
    void qc.invalidateQueries({ queryKey: ['item', i.id] }); void qc.invalidateQueries({ queryKey: ['series', i.seriesId] }); void qc.invalidateQueries({ queryKey: ['home'] })
  }

  return (
    <div className="pb-12">
      <Backdrop backdrop={d.seriesBackdrop} banner={d.seriesBanner} poster={d.seriesPoster} cover={i.cover ?? d.seriesCover} />
      <div className="relative mx-auto -mt-[28vh] max-w-[1600px] px-4 sm:px-8">
        <div className="over flex flex-col gap-6 md:flex-row md:items-end md:gap-9">
          <div className={`mx-auto shrink-0 md:mx-0 ${square ? 'w-56 md:w-72' : 'w-44 md:w-64'}`}>
            <div className={`card-img ${binding(square, d.kind)}`} style={{ aspectRatio: square ? '1' : `${Math.min(Math.max(i.aspect || 0.7, 0.5), 1)}` }}>
              <Img k={i.cover ?? (d.kind === 'podcast' ? d.seriesCover : null)} hash={i.blurhash} width={400} eager title={i.title || d.seriesName} className="h-full w-full" />
              {pct > 0 && pct < 1 && <div className="progress-track absolute inset-x-0 bottom-0"><div className="progress-bar" style={{ width: `${pct * 100}%` }} /></div>}
            </div>
          </div>
          <div className="min-w-0 flex-1 pb-1 text-center md:text-start">
            {d.standalone ? <Path within={d.within} library={{ id: d.libraryId, name: lib ?? '' }} />
              : <Link to="/series/$id" params={{ id: String(i.seriesId) }} className="inline-flex items-center gap-1 text-[.95rem] font-semibold text-accent hover:underline"><ChevronLeft size={16} className="flip" />{d.kind !== 'podcast' && parts.some(p => p.part === 'saga' && p.text === shelfName(d.seriesName, d.kind)) ? t('Voir la série') : d.seriesName}</Link>}
            <h1 className={`mt-1.5 text-balance font-extrabold leading-[1.12] tracking-[-.02em] ${name.length > 44 ? 'text-[1.55rem] sm:text-[2.6rem]' : 'text-[1.8rem] sm:text-5xl'}`}><Title parts={parts} /></h1>
            <div className="facts mt-3.5 justify-center md:justify-start">
              {i.year && <span>{i.year}</span>}
              <Rating value={d.rating} about={about} kind={d.kind} />
              {d.ageRating && <span><span className="rounded-md border border-hair px-1.5 text-xs font-semibold">{d.ageRating}</span></span>}
              {audio ? <span>{formatHours(i.duration)}</span> : i.pageCount > 0 && <span>{tn('{n} page', '{n} pages', i.pageCount)}</span>}
              <span className="uppercase">{i.format === 'imageFolder' ? t('images') : i.format === 'archive' ? d.path.split('.').pop() : i.format}</span>
              <span>{(d.size / 1048576).toFixed(d.size > 1073741824 ? 0 : 1)} {t('Mo')}</span>
              {pct > 0 && <span className="font-semibold text-accent">{i.progress?.finished ? t('Terminé') : `${Math.round(pct * 100)} %`}</span>}
              <Left id={i.id} audio={audio} share={i.progress?.finished ? 0 : 1 - pct} seconds={audio ? Math.max(0, i.duration - (i.progress?.position ?? 0)) : null} />
              {d.custom && <span title={t('Modifiée à la main : les scans et les recherches automatiques n\'y touchent pas.')} className="flex items-center gap-1.5 text-accent"><PencilLine size={14} />{t('Personnalisée')}</span>}
            </div>
            <ItemWays d={d} />
            <div className="mt-5 flex flex-wrap items-center justify-center gap-2 md:justify-start">
              {/* With a linked book, play and resume open it too; "audio only" stays one click away. */}
              {audio && d.companions.length > 0 && <button className="btn btn-primary" onClick={() => void together(i.id, d.companions[0].card.id)}><BookOpen size={18} />{pct > 0 && pct < 1 ? t('Reprendre avec le livre') : t('Écouter avec le livre')}</button>}
              {audio && <button className={`btn ${d.companions.length > 0 ? 'btn-ghost' : 'btn-primary'}`} onClick={() => (playingThis ? player.toggle() : void playItem(player, i.id))}>
                <Headphones size={18} />{playingThis && player.playing ? t('Pause') : d.companions.length > 0 ? t('Audio seulement') : pct > 0 && pct < 1 ? t('Reprendre') : t('Écouter')}
              </button>}
              {readable && <button className="btn btn-primary" onClick={() => void navigate({ to: '/read/$id', params: { id: String(i.id) } })}><Play size={18} />{pct > 0 && pct < 1 ? t('Reprendre') : t('Lire')}</button>}
              {readable && <button className="btn btn-ghost btn-icon" title={t('Feuilleter, sans changer votre place')} aria-label={t('Feuilleter, sans changer votre place')} onClick={() => void navigate({ to: '/read/$id', params: { id: String(i.id) }, search: { peek: 1 } as never })}><BookOpenText size={18} /></button>}
              {readable && d.companions.length > 0 && <button className="btn btn-ghost" onClick={() => void together(d.companions[0].card.id, i.id)}><Headphones size={18} />{t('Lire et écouter')}</button>}
              {audio && <QueueButton item={d} />}
              <KeepButton item={d} />
              {may('download') && <a className="btn btn-ghost btn-icon" href={fileUrl(i.id)} download title={t('Télécharger')}><Download size={18} /></a>}
              <StateButton id={i.id} finished={!!i.progress?.finished} onFinished={mark} />
              {d.prevId && <Link to="/item/$id" params={{ id: String(d.prevId) }} className="btn btn-ghost btn-icon" title={t('Précédent')}><ChevronLeft size={18} className="flip" /></Link>}
              {d.nextId && <Link to="/item/$id" params={{ id: String(d.nextId) }} className="btn btn-ghost btn-icon" title={t('Suivant')}><ChevronRight size={18} className="flip" /></Link>}
              <ThemeSong url={d.theme} />
              {all && <><ExtActions detail={all} />
              {may('edit') || may('delete') ? <AdminMenu target={whole && d.standalone ? { type: 'series', data: whole } : { type: 'item', data: d }} /> : <ExtMenu detail={all} />}</>}
            </div>
          </div>
        </div>

        {out && <PersonOut name={out.name} roles={out.roles} scopes={scopesOf(whole && d.standalone ? { type: 'series', data: whole } : { type: 'item', data: d })} onClose={() => setOut(null)} onDone={() => { for (const k of ['series', 'item', 'person', 'people', 'home', 'shelves', 'group']) void qc.invalidateQueries({ queryKey: [k] }) }} />}
        {people && <PeopleDialog target={{ type: 'item', data: d }} onClose={() => setPeople(false)} onSaved={() => { for (const k of [['item', i.id], ['series', i.seriesId], ['person'], ['people'], ['home']]) void qc.invalidateQueries({ queryKey: k }) }} />}

        {all && <ExtSections detail={all} place="page" />}
        <div className="mt-10 grid grid-cols-[minmax(0,1fr)] gap-x-12 gap-y-8 lg:grid-cols-[minmax(0,1fr)_22rem]">
          <BookParts key={i.id} parts={[
            { id: 'about', name: 'À propos', body: <><div>
            <GenreChips genres={d.genres} />
            {d.summary && !(d.seriesSummary && d.kind === 'podcast') ? <Summary key={i.id} text={d.summary} /> : <p className="text-dim">{d.kind === 'podcast' ? t('Cet épisode n\'a pas encore de fiche.') : t('Aucun résumé.')}{d.kind === 'podcast' && me.isAdmin && <> {t('« Identifier », dans le menu, la cherche sur le net.')}</>}</p>}
            <PeopleRow people={about?.people} names={makers} onAdd={may('edit') ? () => setPeople(true) : undefined} onOut={may('edit') ? setOut : undefined} />
            </div></> },
            { id: 'chapters', name: 'Chapitres', body: <div>{audio && d.chapters.length > 1 && <ItemChapters d={d} />}</div> },
            { id: 'mine', name: 'Ma lecture', body: <div><MyReadings id={i.id} /><BookPassages id={i.id} /></div> },
            { id: 'story', name: 'Éditions et saga', body: <div>{d.kind !== 'podcast' && <CompanionSection item={d} companions={d.companions} />}<SagaSection about={about} itemId={i.id} /><SameSection about={about} linked={[...d.companions.map(c => c.card.id), ...(d.ways?.list ?? []).map(w => w.id)]} /><EditionsSection itemId={i.id} workId={about?.workId} /></div> },
            { id: 'more', name: 'Avis et notes', body: <div>{all && <ExtSections detail={all} />}</div> },
            { id: 'like', name: 'Semblables', body: <div>{d.kind !== 'podcast' && <Similar of="item" id={i.id} />}</div> },
          ]} />
          <Details detail={detail} rows={[
            ...peopleRows(about?.people, makers),
            [t('Éditeur'), d.publisher], [t('Langue'), languageName(d.language)], [t('Étiquettes'), d.tags], ['ISBN', d.isbn],
            [t('Publié'), d.publishedAt ? new Date(d.publishedAt).toLocaleDateString(locale(), d.publishedAt.includes('T00:00:00') ? { timeZone: 'UTC' } : undefined) : null],
            [t('Fichier'), me.isAdmin ? d.path : null],
          ]} links={d.links} foot={<><OwnFields d={d} /><CreditsButton about={about} /></>} />
        </div>
      </div>
    </div>
  )
}

/** The chapters of a recording: how long each one is, those that were heard, and the one where this person is. A click plays from there. */
function ItemChapters({ d }: { d: ItemDetail }) {
  const player = usePlayer(), on = player.item?.card.id === d.card.id, position = on ? player.position : d.card.progress?.finished ? d.card.duration : d.card.progress?.position ?? 0
  const all = useMemo(() => chaptersOf(d), [d]), now = position > 0 && !d.card.progress?.finished || on ? d.chapters.findLastIndex(c => c.start <= position + .5) : -1
  return (
    <section className="mt-10">
      <h2 className="sect-title mb-4">{t('Chapitres')}<small>{now >= 0 ? `${now + 1} / ${all.length}` : all.length}</small></h2>
      <div className="surface chaps-wide"><Chapters all={all} at={d.card.duration ? position / d.card.duration : 0} current={now >= 0 ? String(now) : null} seconds={null} onPick={c => player.play(d, d.chapters[Number(c.key)].start)} none="" still /></div>
    </section>
  )
}

/** What is left: an audiobook at the speed that this person listens at, a book at the pace that they read. Nothing while nobody knows. */
function Left({ id, audio, share, seconds }: { id: number; audio: boolean; share: number; seconds: number | null }) {
  const { data } = useBookJournal(id), rate = audio ? parseFloat(localStorage.getItem('ath.rate') || '1') || 1 : 1
  const s = share <= 0 ? 0 : audio ? (share < 1 ? seconds! / rate : 0) : data?.pace ? data.pace * share : 0
  if (s < 60) return null
  const time = formatHours(s), at = new Date(Date.now() + s * 1000).toLocaleTimeString(locale(), { hour: 'numeric', minute: '2-digit' })
  return <span title={audio ? t('Fin à {time}', { time: at }) : t('À votre rythme')}>{share < 1 ? t('encore {time}', { time }) : t('environ {time}', { time })}</span>
}
