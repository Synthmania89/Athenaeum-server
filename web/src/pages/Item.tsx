import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { BookOpen, Check, ChevronLeft, ChevronRight, Download, Headphones, Play, RotateCcw, Star } from 'lucide-react'
import { useState } from 'react'
import { api, fileUrl, formatDuration, formatHours, isSquare, itemLabel } from '../api'
import { useMe } from '../auth'
import { Img } from '../components/Img'
import { AdminMenu } from '../components/MetaDialogs'
import { Spinner } from '../components/Modal'
import { playItem, usePlayer } from '../player/Player'
import { Backdrop, Details } from './Series'
import { ExtActions, ExtSections } from '../components/ExtSlots'
import { CreditsButton, EditionsSection, languageName, SagaSection, SameSection, useAbout } from '../components/About'
import { Makers, PeopleRow, NameLinks } from '../components/People'
import { PeopleDialog } from '../components/PeopleEditor'
import { ThemeSong } from '../components/ThemeSong'
import { CompanionSection, useReadAndListen } from '../components/ReadListen'
import type { DetailInfo } from '../ext'
import { useInLibrary } from '../here'
import { binding } from '../components/Cards'
import { locale, t, tn } from '../i18n'
import { freshItem } from '../progress'
import { KeepButton } from './Kept'

const sameName = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase()

export function ItemPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const me = useMe()
  const qc = useQueryClient()
  const navigate = useNavigate()
  const player = usePlayer()
  const together = useReadAndListen()
  const { data: d, isLoading } = useQuery({ queryKey: ['item', Number(id)], queryFn: () => freshItem(Number(id)) })
  const [more, setMore] = useState(false)
  const [people, setPeople] = useState(false)
  useInLibrary(d?.libraryId)
  const about = useAbout('item', d?.card.id)
  if (isLoading || !d) return <div className="pt-24"><Spinner /></div>

  const i = d.card
  const detail: DetailInfo = { ...d, type: 'item', id: i.id }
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
            <Link to="/series/$id" params={{ id: String(i.seriesId) }} className="inline-flex items-center gap-1 text-[.95rem] font-semibold text-accent hover:underline"><ChevronLeft size={16} className="flip" />{d.seriesName}</Link>
            <h1 className="mt-1.5 text-[1.8rem] font-extrabold leading-[1.12] tracking-[-.02em] sm:text-5xl">{itemLabel(i)}</h1>
            {d.saga && !sameName(d.saga, d.seriesName) && <div className="mt-1.5 text-dim">{d.sagaNumber != null ? t('{series}, livre {n}', { series: d.saga, n: d.sagaNumber }) : d.saga}</div>}
            <div className="facts mt-3.5 justify-center md:justify-start">
              {i.year && <span>{i.year}</span>}
              {d.rating != null && <span className="flex items-center gap-1"><Star size={15} className="fill-current text-accent" />{d.rating.toFixed(1)}</span>}
              {d.ageRating && <span><span className="rounded-md border border-hair px-1.5 text-xs font-semibold">{d.ageRating}</span></span>}
              {audio ? <span>{formatHours(i.duration)}</span> : i.pageCount > 0 && <span>{tn('{n} page', '{n} pages', i.pageCount)}</span>}
              <span className="uppercase">{i.format === 'imageFolder' ? t('images') : i.format === 'archive' ? d.path.split('.').pop() : i.format}</span>
              <span>{(d.size / 1048576).toFixed(d.size > 1073741824 ? 0 : 1)} {t('Mo')}</span>
              {pct > 0 && <span className="font-semibold text-accent">{i.progress?.finished ? t('Terminé') : `${Math.round(pct * 100)} %`}</span>}
            </div>
            <Makers people={about?.people} names={[[d.kind === 'podcast' ? 'host' : 'author', d.authors], ['artist', d.artists], ['narrator', d.narrators], ['guest', d.guests]]} onAdd={me.isAdmin ? () => setPeople(true) : undefined} />
            <div className="mt-5 flex flex-wrap items-center justify-center gap-2 md:justify-start">
              {/* With a linked book, play and resume open it too; "audio only" stays one click away. */}
              {audio && d.companions.length > 0 && <button className="btn btn-primary" onClick={() => void together(i.id, d.companions[0].card.id)}><BookOpen size={18} />{pct > 0 && pct < 1 ? t('Reprendre avec le livre') : t('Écouter avec le livre')}</button>}
              {audio && <button className={`btn ${d.companions.length > 0 ? 'btn-ghost' : 'btn-primary'}`} onClick={() => (playingThis ? player.toggle() : void playItem(player, i.id))}>
                <Headphones size={18} />{playingThis && player.playing ? t('Pause') : d.companions.length > 0 ? t('Audio seulement') : pct > 0 && pct < 1 ? t('Reprendre') : t('Écouter')}
              </button>}
              {readable && <button className="btn btn-primary" onClick={() => void navigate({ to: '/read/$id', params: { id: String(i.id) } })}><Play size={18} />{pct > 0 && pct < 1 ? t('Reprendre') : t('Lire')}</button>}
              {readable && d.companions.length > 0 && <button className="btn btn-ghost" onClick={() => void together(d.companions[0].card.id, i.id)}><Headphones size={18} />{t('Lire et écouter')}</button>}
              <KeepButton item={d} />
              <a className="btn btn-ghost btn-icon" href={fileUrl(i.id)} download title={t('Télécharger')}><Download size={18} /></a>
              <button className="btn btn-ghost btn-icon" title={i.progress?.finished ? t('Marquer non lu') : t('Marquer comme lu')} onClick={() => void mark(!i.progress?.finished)}>
                {i.progress?.finished ? <RotateCcw size={18} /> : <Check size={18} />}
              </button>
              {d.prevId && <Link to="/item/$id" params={{ id: String(d.prevId) }} className="btn btn-ghost btn-icon" title={t('Précédent')}><ChevronLeft size={18} className="flip" /></Link>}
              {d.nextId && <Link to="/item/$id" params={{ id: String(d.nextId) }} className="btn btn-ghost btn-icon" title={t('Suivant')}><ChevronRight size={18} className="flip" /></Link>}
              <ThemeSong url={d.theme} />
              <ExtActions detail={detail} />
              {me.isAdmin && <AdminMenu target={{ type: 'item', data: d }} />}
            </div>
          </div>
        </div>

        {people && <PeopleDialog target={{ type: 'item', data: d }} onClose={() => setPeople(false)} onSaved={() => { for (const k of [['item', i.id], ['series', i.seriesId], ['person'], ['people'], ['home']]) void qc.invalidateQueries({ queryKey: k }) }} />}

        <div className="mt-10 grid grid-cols-[minmax(0,1fr)] gap-x-12 gap-y-8 lg:grid-cols-[minmax(0,1fr)_22rem]">
          <div>
            {d.genres && <div className="mb-5 flex flex-wrap gap-2">{d.genres.split(',').map(g => <span key={g} className="chip">{g.trim()}</span>)}</div>}
            {d.summary && !(d.seriesSummary && d.kind === 'podcast') ? (
              <div>
                <p className={`prose-summary ${more ? '' : 'line-clamp-4'}`}>{d.summary}</p>
                {d.summary.length > 300 && <button className="mt-2 text-[.95rem] font-semibold text-accent hover:underline" onClick={() => setMore(v => !v)}>{more ? t('Moins') : t('Plus')}</button>}
              </div>
            ) : <p className="text-dim">{d.kind === 'podcast' ? t('Cet épisode n\'a pas encore de fiche.') : t('Aucun résumé.')}{d.kind === 'podcast' && me.isAdmin && <> {t('« Identifier », dans le menu, la cherche sur le net.')}</>}</p>}

            {d.kind !== 'podcast' && <CompanionSection item={d} companions={d.companions} />}
            {about && <PeopleRow people={about.people} />}
            <SagaSection about={about} itemId={i.id} />
            <SameSection about={about} linked={d.companions.map(c => c.card.id)} />
            <EditionsSection itemId={i.id} workId={about?.workId} />

            {audio && d.chapters.length > 0 && (
              <section className="mt-10">
                <h2 className="sect-title mb-4">{t('Chapitres')}<small>{d.chapters.length}</small></h2>
                <div className="surface divide-y divide-[var(--hair)] overflow-hidden">
                  {d.chapters.map(c => {
                    const done = (i.progress?.position ?? 0) >= c.end - 1
                    return (
                      <button key={c.index} onClick={() => player.play(d, c.start)} className="flex w-full items-center gap-3.5 px-4 py-3 text-start text-[.94rem] hover:bg-fg/6">
                        <Play size={14} className="shrink-0 text-accent" />
                        <span className={`flex-1 truncate ${done ? 'text-dim' : ''}`}>{c.title}</span>
                        <span className="shrink-0 tabular-nums text-xs text-dim">{formatDuration(c.end - c.start)}</span>
                      </button>
                    )
                  })}
                </div>
              </section>
            )}
            <ExtSections detail={detail} />
          </div>
          <Details detail={detail} rows={[
            [d.kind === 'podcast' ? t('Animateurs') : t('Auteurs'), d.authors && <NameLinks names={d.authors} people={about?.people} role={d.kind === 'podcast' ? 'host' : 'author'} />], [t('Artistes'), d.artists && <NameLinks names={d.artists} people={about?.people} role="artist" />], [t('Narrateurs'), d.narrators && <NameLinks names={d.narrators} people={about?.people} role="narrator" />],
            [t('Invités'), d.guests && <NameLinks names={d.guests} people={about?.people} role="guest" />], [t('Éditeur'), d.publisher], [t('Langue'), languageName(d.language)], [t('Étiquettes'), d.tags], ['ISBN', d.isbn],
            [t('Publié'), d.publishedAt ? new Date(d.publishedAt).toLocaleDateString(locale(), d.publishedAt.includes('T00:00:00') ? { timeZone: 'UTC' } : undefined) : null],
            [t('Fichier'), me.isAdmin ? d.path : null],
          ]} links={d.links} foot={<CreditsButton about={about} />} />
        </div>
      </div>
    </div>
  )
}
