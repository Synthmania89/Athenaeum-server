import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { BookOpen, Check, ChevronLeft, ChevronRight, Download, Headphones, Play, RotateCcw } from 'lucide-react'
import { useState } from 'react'
import { api, fileUrl, formatDuration, formatHours, isSquare, itemLabel, type ItemDetail } from '../api'
import { useMe } from '../auth'
import { Img } from '../components/Img'
import { AdminMenu } from '../components/MetaDialogs'
import { Spinner } from '../components/Modal'
import { playItem, usePlayer } from '../player/Player'
import { Backdrop, Details } from './Series'
import { ExtActions, ExtSections } from '../components/ExtSlots'
import { CompanionSection, useReadAndListen } from '../components/ReadListen'
import type { DetailInfo } from '../ext'
import { locale, t } from '../i18n'

export function ItemPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const me = useMe()
  const qc = useQueryClient()
  const navigate = useNavigate()
  const player = usePlayer()
  const together = useReadAndListen()
  const { data: d, isLoading } = useQuery({ queryKey: ['item', Number(id)], queryFn: () => api.get<ItemDetail>(`api/items/${id}`) })
  const [more, setMore] = useState(false)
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
      <Backdrop backdrop={null} cover={i.cover ?? d.seriesCover} />
      <div className="relative mx-auto -mt-[22vh] max-w-[1600px] px-4 sm:px-8">
        <div className="flex flex-col gap-6 md:flex-row md:items-end">
          <div className={`mx-auto shrink-0 md:mx-0 ${square ? 'w-56 md:w-64' : 'w-44 md:w-56'}`}>
            <div className="card-img" style={{ aspectRatio: square ? '1' : `${Math.min(Math.max(i.aspect || 0.7, 0.5), 1)}` }}>
              <Img k={i.cover ?? (d.kind === 'podcast' ? d.seriesCover : null)} hash={i.blurhash} width={400} eager title={i.title || d.seriesName} className="h-full w-full" />
              {pct > 0 && pct < 1 && <div className="progress-track absolute inset-x-0 bottom-0"><div className="progress-bar" style={{ width: `${pct * 100}%` }} /></div>}
            </div>
          </div>
          <div className="min-w-0 flex-1 pb-1 text-center md:text-left">
            <Link to="/series/$id" params={{ id: String(i.seriesId) }} className="text-xs font-semibold uppercase tracking-wider text-accent hover:underline">{d.seriesName}</Link>
            <h1 className="mt-1 text-2xl font-extrabold leading-tight text-white drop-shadow sm:text-4xl">{itemLabel(i)}</h1>
            <div className="mt-3 flex flex-wrap items-center justify-center gap-x-3 gap-y-1 text-sm text-fg/85 md:justify-start">
              {i.year && <span>{i.year}</span>}
              {audio ? <span>{formatHours(i.duration)}</span> : i.pageCount > 0 && <span>{t('{n} pages', { n: i.pageCount })}</span>}
              <span className="uppercase">{i.format === 'imageFolder' ? t('images') : i.format === 'archive' ? d.path.split('.').pop() : i.format}</span>
              <span>{(d.size / 1048576).toFixed(d.size > 1073741824 ? 0 : 1)} {t('Mo')}</span>
              {pct > 0 && <span className="text-accent">{i.progress?.finished ? t('Terminé') : `${Math.round(pct * 100)} %`}</span>}
            </div>
            <div className="mt-5 flex flex-wrap items-center justify-center gap-2 md:justify-start">
              {/* With a linked book, play and resume open it too; "audio only" stays one click away. */}
              {audio && d.companions.length > 0 && <button className="btn btn-primary" onClick={() => void together(i.id, d.companions[0].card.id)}><BookOpen size={18} />{pct > 0 && pct < 1 ? t('Reprendre avec le livre') : t('Écouter avec le livre')}</button>}
              {audio && <button className={`btn ${d.companions.length > 0 ? 'btn-ghost' : 'btn-primary'}`} onClick={() => (playingThis ? player.toggle() : void playItem(player, i.id))}>
                <Headphones size={18} />{playingThis && player.playing ? t('Pause') : d.companions.length > 0 ? t('Audio seulement') : pct > 0 && pct < 1 ? t('Reprendre') : t('Écouter')}
              </button>}
              {readable && <button className="btn btn-primary" onClick={() => void navigate({ to: '/read/$id', params: { id: String(i.id) } })}><Play size={18} />{pct > 0 && pct < 1 ? t('Reprendre') : t('Lire')}</button>}
              {readable && d.companions.length > 0 && <button className="btn btn-ghost" onClick={() => void together(d.companions[0].card.id, i.id)}><Headphones size={18} />{t('Lire et écouter')}</button>}
              <a className="btn btn-ghost btn-icon" href={fileUrl(i.id)} download title={t('Télécharger')}><Download size={18} /></a>
              <button className="btn btn-ghost btn-icon" title={i.progress?.finished ? t('Marquer non lu') : t('Marquer comme lu')} onClick={() => void mark(!i.progress?.finished)}>
                {i.progress?.finished ? <RotateCcw size={18} /> : <Check size={18} />}
              </button>
              {d.prevId && <Link to="/item/$id" params={{ id: String(d.prevId) }} className="btn btn-ghost btn-icon" title={t('Précédent')}><ChevronLeft size={18} /></Link>}
              {d.nextId && <Link to="/item/$id" params={{ id: String(d.nextId) }} className="btn btn-ghost btn-icon" title={t('Suivant')}><ChevronRight size={18} /></Link>}
              <ExtActions detail={detail} />
              {me.isAdmin && <AdminMenu target={{ type: 'item', data: d }} />}
            </div>
          </div>
        </div>

        <div className="mt-8 grid gap-8 lg:grid-cols-[1fr_20rem]">
          <div>
            {d.genres && <div className="mb-4 flex flex-wrap gap-1.5">{d.genres.split(',').map(g => <span key={g} className="chip">{g.trim()}</span>)}</div>}
            {d.summary ? (
              <div>
                <p className={`prose-summary ${more ? '' : 'line-clamp-4'}`}>{d.summary}</p>
                {d.summary.length > 300 && <button className="mt-1 text-sm font-semibold text-accent" onClick={() => setMore(v => !v)}>{more ? t('Moins') : t('Plus')}</button>}
              </div>
            ) : <p className="text-dim">{t('Aucun résumé.')}</p>}

            {d.kind !== 'podcast' && <CompanionSection item={d} companions={d.companions} />}

            {audio && d.chapters.length > 0 && (
              <section className="mt-8">
                <h2 className="mb-3 text-lg font-bold">{t('Chapitres')} <span className="text-sm font-normal text-dim">{d.chapters.length}</span></h2>
                <div className="surface divide-y divide-[var(--border-dark)] overflow-hidden rounded-xl">
                  {d.chapters.map(c => {
                    const done = (i.progress?.position ?? 0) >= c.end - 1
                    return (
                      <button key={c.index} onClick={() => player.play(d, c.start)} className="flex w-full items-center gap-3 px-4 py-2.5 text-left text-sm hover:bg-white/5">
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
            [t('Auteurs'), d.authors], [t('Narrateurs'), d.narrators], [t('Éditeur'), d.publisher], [t('Langue'), d.language], ['ISBN', d.isbn],
            [t('Publié'), d.publishedAt ? new Date(d.publishedAt).toLocaleDateString(locale()) : null],
            [t('Fichier'), me.isAdmin ? d.path : null],
          ]} links={d.links} />
        </div>
      </div>
    </div>
  )
}
