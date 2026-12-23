import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from '@tanstack/react-router'
import { BookOpen, Check, ExternalLink, Headphones, Play, RotateCcw, Star } from 'lucide-react'
import { useState } from 'react'
import { api, formatHours, img, isSquare, type ItemCard, type SeriesDetail } from '../api'
import { useMe } from '../auth'
import { useCardSize } from '../cardSize'
import { ItemPoster } from '../components/Cards'
import { ExtActions, ExtSections, Svg, useExtDetails } from '../components/ExtSlots'
import { CompanionSection, useReadAndListen } from '../components/ReadListen'
import type { DetailInfo } from '../ext'
import { Img } from '../components/Img'
import { AdminMenu } from '../components/MetaDialogs'
import { Spinner } from '../components/Modal'
import { playItem, usePlayer } from '../player/Player'
import { locale, t } from '../i18n'

const STATUS: Record<string, string> = { ongoing: 'En cours', ended: 'Terminée', completed: 'Terminée', hiatus: 'En pause', cancelled: 'Annulée' }

export function SeriesPage() {
  const { id } = useParams({ strict: false }) as { id: string }
  const me = useMe()
  const qc = useQueryClient()
  const navigate = useNavigate()
  const player = usePlayer()
  const together = useReadAndListen()
  const { data: s, isLoading } = useQuery({ queryKey: ['series', Number(id)], queryFn: () => api.get<SeriesDetail>(`api/series/${id}`) })
  const [more, setMore] = useState(false)
  if (isLoading || !s) return <div className="pt-24"><Spinner /></div>

  const detail: DetailInfo = { ...s, type: 'series' }
  const square = isSquare(s.kind)
  const audio = s.kind === 'audiobook' || s.kind === 'podcast'
  const main = s.items.filter(i => !i.isSpecial)
  const specials = s.items.filter(i => i.isSpecial)
  const cont = s.items.find(i => i.id === s.continueItemId) ?? main[0] ?? s.items[0]
  const finishedAll = s.items.length > 0 && s.items.every(i => i.progress?.finished)
  const paired = cont ? s.companions[cont.id] ?? [] : []
  const started = s.items.some(i => (i.progress?.percent ?? 0) > 0)
  const unit = t(s.kind === 'podcast' ? 'épisodes' : audio || s.kind === 'book' ? 'livres' : main.some(i => i.numberKind === 'chapter') ? 'chapitres' : 'tomes')

  const unitOne = t(s.kind === 'podcast' ? 'épisode' : audio || s.kind === 'book' ? 'livre' : main.some(i => i.numberKind === 'chapter') ? 'chapitre' : 'tome')

  const open = (i: ItemCard) => {
    if (i.format === 'audio') void playItem(player, i.id)
    else void navigate({ to: '/read/$id', params: { id: String(i.id) } })
  }
  const markAll = async (finished: boolean) => {
    await api.post(`api/series/${s.id}/read-state?finished=${finished}`)
    void qc.invalidateQueries({ queryKey: ['series', s.id] }); void qc.invalidateQueries({ queryKey: ['home'] })
  }

  return (
    <div className="pb-12">
      <Backdrop backdrop={s.backdrop} cover={s.cover} />
      <div className="relative mx-auto -mt-[22vh] max-w-[1600px] px-4 sm:px-8">
        <div className="flex flex-col gap-6 md:flex-row md:items-end">
          <div className={`mx-auto shrink-0 md:mx-0 ${square ? 'w-56 md:w-64' : 'w-44 md:w-60'}`}>
            <div className="card-img" style={{ aspectRatio: square ? '1' : '2 / 3' }}><Img k={s.cover} hash={s.blurhash} width={400} eager title={s.name} className="h-full w-full" /></div>
          </div>
          <div className="min-w-0 flex-1 pb-1 text-center md:text-left">
            <Link to="/library/$id" params={{ id: String(s.libraryId) }} className="text-xs font-semibold uppercase tracking-wider text-accent hover:underline">{s.libraryName}</Link>
            <h1 className="mt-1 text-3xl font-extrabold leading-tight text-white drop-shadow sm:text-4xl lg:text-5xl">{s.name}</h1>
            {s.originalName && s.originalName !== s.name && <div className="mt-1 text-sm text-dim">{s.originalName}</div>}
            <div className="mt-3 flex flex-wrap items-center justify-center gap-x-3 gap-y-1 text-sm text-fg/85 md:justify-start">
              {s.year && <span>{s.year}</span>}
              {s.status && <span>{STATUS[s.status] ? t(STATUS[s.status]) : s.status}</span>}
              {s.rating != null && <span className="flex items-center gap-1"><Star size={14} className="fill-accent text-accent" />{s.rating.toFixed(1)}</span>}
              <span>{s.itemCount} {s.itemCount === 1 ? unitOne : unit}</span>
              {audio ? s.totalDuration > 0 && <span>{formatHours(s.totalDuration)}</span> : s.totalPages > 0 && <span>{t('{n} pages', { n: s.totalPages.toLocaleString(locale()) })}</span>}
              {s.ageRating && <span className="rounded border border-white/30 px-1.5 text-xs">{s.ageRating}</span>}
            </div>
            <div className="mt-5 flex flex-wrap items-center justify-center gap-2 md:justify-start">
              {cont && audio && paired.length > 0 && (
                <button className="btn btn-primary" onClick={() => void together(cont.id, paired[0].card.id)}>
                  <BookOpen size={18} />{started ? t('Reprendre avec le livre') : t('Écouter avec le livre')}
                  {s.items.length > 1 && <span className="font-normal opacity-75">· {cont.numberLabel ?? cont.number ?? cont.title}</span>}
                </button>
              )}
              {cont && audio && paired.length > 0 ? (
                <button className="btn btn-ghost" onClick={() => open(cont)}><Headphones size={18} />{t('Audio seulement')}</button>
              ) : cont && (
                <button className="btn btn-primary" onClick={() => open(cont)}>
                  {audio ? <Headphones size={18} /> : cont.format === 'epub' ? <BookOpen size={18} /> : <Play size={18} />}
                  {started ? t('Reprendre') : audio ? t('Écouter') : t('Lire')}
                  {s.items.length > 1 && <span className="font-normal opacity-75">· {cont.numberLabel ?? cont.number ?? cont.title}</span>}
                </button>
              )}
              {cont && !audio && paired.length > 0 && <button className="btn btn-ghost" onClick={() => void together(paired[0].card.id, cont.id)}><Headphones size={18} />{t('Lire et écouter')}</button>}
              <button className="btn btn-ghost btn-icon" title={finishedAll ? t('Marquer non lu') : t('Marquer comme lu')} onClick={() => void markAll(!finishedAll)}>
                {finishedAll ? <RotateCcw size={18} /> : <Check size={18} />}
              </button>
              <ExtActions detail={detail} />
              {me.isAdmin && <AdminMenu target={{ type: 'series', data: s }} />}
            </div>
          </div>
        </div>

        <div className="mt-8 grid gap-8 lg:grid-cols-[1fr_20rem]">
          <div>
            {s.genres && <div className="mb-4 flex flex-wrap gap-1.5">{s.genres.split(',').map(g => <span key={g} className="chip">{g.trim()}</span>)}</div>}
            {s.summary ? (
              <div>
                <p className={`prose-summary ${more ? '' : 'line-clamp-4'}`}>{s.summary}</p>
                {s.summary.length > 300 && <button className="mt-1 text-sm font-semibold text-accent" onClick={() => setMore(v => !v)}>{more ? t('Moins') : t('Plus')}</button>}
              </div>
            ) : <p className="text-dim">{t('Aucun résumé.')}</p>}
            {/* A single book: link it from here. In a series each book has its own page for it. */}
            {s.items.length === 1 && (s.kind === 'book' || s.kind === 'audiobook') && <CompanionSection item={{ card: s.items[0], seriesName: s.name }} companions={s.companions[s.items[0].id] ?? []} />}
            {s.items.length < 2 && <ExtSections detail={detail} />}
          </div>
          <Details detail={detail} rows={[
            [t('Auteurs'), s.authors], [t('Narrateurs'), s.narrators], [t('Éditeur'), s.publisher], [t('Langue'), s.language], [t('Étiquettes'), s.tags],
          ]} links={s.links} />
        </div>

        <ItemSection title={`${unit[0].toUpperCase()}${unit.slice(1)}`} items={main} square={square} kind={s.kind} seriesName={s.name} seriesCover={s.cover} />
        {specials.length > 0 && <ItemSection title={t('Hors-série')} items={specials} square={square} kind={s.kind} seriesName={s.name} seriesCover={s.cover} />}
        {/* The volumes first, then what plugins add (reviews, bookmarks). */}
        {s.items.length > 1 && <ExtSections detail={detail} />}
      </div>
    </div>
  )
}

export function Backdrop({ backdrop, cover }: { backdrop: string | null; cover: string | null }) {
  return (
    <div className="relative h-[52vh] min-h-[320px] w-full overflow-hidden">
      {backdrop
        ? <img src={img(backdrop, 1920)} alt="" className="absolute inset-0 h-full w-full object-cover fade-in" />
        : cover && <img src={img(cover, 400)} alt="" className="absolute inset-0 h-full w-full scale-125 object-cover opacity-60 blur-3xl" />}
      <div className="scrim-bottom absolute inset-0" />
      <div className="absolute inset-0 bg-gradient-to-b from-black/40 to-transparent" />
    </div>
  )
}

export function Details({ rows, links, detail }: { rows: [string, string | null | undefined][]; links: { provider: string; name: string; url: string }[]; detail: DetailInfo }) {
  // Plugins add rows (file size, end time) and links (other sites, where to borrow or buy), grouped.
  const extra = useExtDetails(detail)
  const shown = rows.filter(([, v]) => v)
  const groups = new Map<string, typeof extra.links>()
  for (const l of extra.links) { const g = l.group ?? t('Liens'); if (!groups.has(g)) groups.set(g, []); groups.get(g)!.push(l) }
  const ownLinks = links.filter(l => !extra.links.some(x => x.url === l.url))
  if (shown.length === 0 && ownLinks.length === 0 && extra.rows.length === 0 && extra.links.length === 0) return null
  return (
    <div className="surface h-fit space-y-3 rounded-xl p-4 text-sm">
      {shown.map(([k, v]) => <div key={k}><div className="text-xs font-semibold uppercase tracking-wide text-muted">{k}</div><div className="mt-0.5 [overflow-wrap:anywhere]">{v}</div></div>)}
      {extra.rows.map(r => (
        <div key={r.label} title={r.title}><div className="flex items-center gap-1 text-xs font-semibold uppercase tracking-wide text-muted"><Svg html={r.icon} />{r.label}</div><div className="mt-0.5">{r.value}</div></div>
      ))}
      {ownLinks.length > 0 && (
        <div>
          <div className="text-xs font-semibold uppercase tracking-wide text-muted">{t('Liens')}</div>
          <div className="mt-1.5 flex flex-wrap gap-1.5">
            {ownLinks.map(l => <a key={l.provider} href={l.url} target="_blank" rel="noreferrer" className="chip hover:bg-white/15"><ExternalLink size={12} />{l.name}</a>)}
          </div>
        </div>
      )}
      {[...groups.entries()].map(([g, list]) => (
        <div key={g}>
          <div className="text-xs font-semibold uppercase tracking-wide text-muted">{g}</div>
          <div className="mt-1.5 flex flex-wrap gap-1.5">
            {list.map(l => <a key={l.url} href={l.url} target="_blank" rel="noreferrer" title={l.title} className="chip hover:bg-white/15">{l.icon ? <Svg html={l.icon} /> : <ExternalLink size={12} />}{l.label}</a>)}
          </div>
        </div>
      ))}
    </div>
  )
}

function ItemSection({ title, items, square, kind, seriesName, seriesCover }: { title: string; items: ItemCard[]; square: boolean; kind: SeriesDetail['kind']; seriesName: string; seriesCover: string | null }) {
  const scale = useCardSize()
  if (items.length === 0) return null
  return (
    <section className="mt-10">
      <h2 className="mb-4 text-xl font-bold">{title} <span className="text-base font-normal text-dim">{items.length}</span></h2>
      <div className="grid gap-x-4 gap-y-6" style={{ gridTemplateColumns: `repeat(auto-fill, minmax(min(100%, ${(square ? 168 : 144) * scale}px), 1fr))` }}>
        {items.map(i => <div key={i.id} className="[&>*]:w-full"><ItemPoster i={i} square={square} kind={kind} seriesName={seriesName} seriesCover={seriesCover} /></div>)}
      </div>
    </section>
  )
}
