import { Link } from '@tanstack/react-router'
import { BookOpen, Check, Headphones } from 'lucide-react'
import { formatHours, itemLabel, type ContinueEntry, type ItemCard, type LibraryKind, type SeriesCard } from '../api'
import { posterWidth, useCardSize } from '../cardSize'
import { Img } from './Img'
import { t } from '../i18n'
import { ext, useExt, type Badge, type BadgePos, type CardContext, type CardInfo } from '../ext'

const CORNERS: BadgePos[] = ['tl', 'tr', 'bl', 'br']

/** Plugin badges in the four corners of a poster (Athenaeum Enhanced's format, genre, language, rating tags). */
export function CardBadges({ info }: { info: CardInfo }) {
  useExt()
  const list = ext.badges(info)
  if (list.length === 0) return null
  return (
    <>
      {CORNERS.map(p => {
        const here = list.filter(b => b.pos === p)
        return here.length > 0 && <div key={p} className={`ath-badges ath-badges-${p}`}>{here.map((b, i) => <BadgeView key={i} b={b} />)}</div>
      })}
    </>
  )
}

function BadgeView({ b }: { b: Badge }) {
  return (
    <span className={`ath-badge ${b.icon && !b.text ? 'ath-badge-icon' : ''} ${b.label && !b.text ? 'ath-badge-more' : ''} ${b.className ?? ''}`} title={b.title} style={{ color: b.color, background: b.bg }}>
      {b.icon && <span className="ath-badge-svg" dangerouslySetInnerHTML={{ __html: b.icon }} />}
      {b.text && <span>{b.text}</span>}
      {/* Opens to the left or right of the icon while the card is pointed at. */}
      {b.label && !b.text && <span className="ath-badge-name"><span>{b.label}</span></span>}
    </span>
  )
}

/** Small buttons a plugin adds on hover ("remove from Continue"). */
function CardActions({ info }: { info: CardInfo }) {
  useExt()
  const list = ext.cardActions(info)
  if (list.length === 0) return null
  return (
    <div className="ath-card-actions">
      {list.map((a, i) => (
        <button key={i} type="button" title={a.title ?? a.label} aria-label={a.label} className="ath-card-action"
          onClick={e => { e.preventDefault(); e.stopPropagation(); a.run() }}>
          {a.icon ? <span className="ath-badge-svg" dangerouslySetInnerHTML={{ __html: a.icon }} /> : a.label}
        </button>
      ))}
    </div>
  )
}

/** Plugins may hide some cards (Enhanced's hidden content). */
export function useVisible() {
  useExt()
  return (info: CardInfo) => ext.visible(info)
}
export const seriesInfo = (s: SeriesCard, context: CardContext): CardInfo => ({ ...s, type: 'series', context })
export const itemInfo = (i: ItemCard, context: CardContext, kind?: LibraryKind, seriesName?: string): CardInfo => ({ ...i, type: 'item', context, kind, seriesName })

/** Width of a poster in a row: styles.css, scaled by the size chosen in the profile. */
export const cardWidth = (square: boolean) => (square ? 'poster-square' : 'poster')

export function SeriesPoster({ s, square, kind, context = 'library' }: { s: SeriesCard; square?: boolean; kind?: LibraryKind; context?: CardContext }) {
  useExt()
  const px = posterWidth(useCardSize())
  const sq = square ?? (kind === 'audiobook' || kind === 'podcast')
  const info = seriesInfo(kind && !s.kind ? { ...s, kind } : s, context)
  const builtIn = !ext.hideBuiltInBadges()
  return (
    <Link to="/series/$id" params={{ id: String(s.id) }} className={`card group block ${cardWidth(sq)}`}>
      <div className="card-img" style={{ aspectRatio: sq ? '1' : '2 / 3' }}>
        <Img k={s.cover} hash={s.blurhash} width={px} alt={s.name} title={s.name} className="h-full w-full" />
        <CardBadges info={info} />
        <CardActions info={info} />
        {builtIn && s.itemCount > 1 && (
          <span className="absolute right-1.5 top-1.5 rounded-md bg-black/70 px-1.5 py-0.5 text-[11px] font-bold text-white backdrop-blur">{s.itemCount}</span>
        )}
        {builtIn && s.readPercent >= 0.999 && (
          <span className="absolute left-1.5 top-1.5 grid h-6 w-6 place-items-center rounded-full bg-accent text-black"><Check size={14} strokeWidth={3} /></span>
        )}
        {s.readPercent > 0 && s.readPercent < 0.999 && (
          <div className="progress-track absolute inset-x-0 bottom-0"><div className="progress-bar" style={{ width: `${s.readPercent * 100}%` }} /></div>
        )}
      </div>
      <div className="mt-2 px-0.5">
        <div className="truncate text-sm font-semibold text-fg" title={s.name}>{s.name}</div>
        <div className="truncate text-xs text-dim">{[s.year, s.authors?.split(',')[0]].filter(Boolean).join(' · ') || '\u00a0'}</div>
      </div>
    </Link>
  )
}

export function ItemPoster({ i, square, onOpen, kind, seriesName, seriesCover }: { i: ItemCard; square: boolean; onOpen?: () => void; kind?: LibraryKind; seriesName?: string; seriesCover?: string | null }) {
  useExt()
  const px = posterWidth(useCardSize())
  const pct = i.progress?.finished ? 1 : i.progress?.percent ?? 0
  const info = itemInfo(i, 'series', kind, seriesName)
  const builtIn = !ext.hideBuiltInBadges()
  const body = (
    <>
      <div className="card-img" style={{ aspectRatio: square ? '1' : `${Math.min(Math.max(i.aspect || 0.7, 0.5), 1)}` }}>
        <Img k={i.cover ?? (kind === 'podcast' ? seriesCover : null)} hash={i.blurhash} width={px} title={i.title || seriesName || itemLabel(i)} className="h-full w-full" />
        <CardBadges info={info} />
        <CardActions info={info} />
        {builtIn && i.progress?.finished && <span className="absolute left-1.5 top-1.5 grid h-6 w-6 place-items-center rounded-full bg-accent text-black"><Check size={14} strokeWidth={3} /></span>}
        {pct > 0 && pct < 1 && <div className="progress-track absolute inset-x-0 bottom-0"><div className="progress-bar" style={{ width: `${pct * 100}%` }} /></div>}
      </div>
      <div className="mt-2 px-0.5">
        <div className="line-clamp-2 text-sm font-semibold leading-snug text-fg">{itemLabel(i)}</div>
        <div className="truncate text-xs text-dim">{i.format === 'audio' ? formatHours(i.duration) : i.pageCount ? t('{n} pages', { n: i.pageCount }) : i.format.toUpperCase()}</div>
      </div>
    </>
  )
  return onOpen
    ? <button onClick={onOpen} className={`card block text-left ${cardWidth(square)}`}>{body}</button>
    : <Link to="/item/$id" params={{ id: String(i.id) }} className={`card block ${cardWidth(square)}`}>{body}</Link>
}

/** Wide "continue" card with the series name and a progress bar. */
export function ContinueCard({ c, context = 'continue' }: { c: ContinueEntry; context?: CardContext }) {
  useExt()
  const info = itemInfo(c.item, context, c.kind, c.seriesName)
  const sq = c.kind === 'audiobook' || c.kind === 'podcast'
  const pct = c.item.progress?.percent ?? 0
  const Icon = c.item.format === 'audio' ? Headphones : BookOpen
  return (
    <Link to="/item/$id" params={{ id: String(c.item.id) }} className="card group block poster-wide">
      <div className="card-img poster-wide-img flex">
        <Img k={c.item.cover} hash={c.item.blurhash} width={400} title={c.item.title || c.seriesName} className={`h-full shrink-0 ${sq ? 'aspect-square' : 'aspect-[2/3]'}`} />
        <div className="flex min-w-0 flex-1 flex-col justify-between p-3" style={{ background: 'var(--card-gradient)' }}>
          <div>
            <div className="truncate text-xs font-semibold uppercase tracking-wide text-accent">{c.seriesName}</div>
            <div className="mt-1 line-clamp-2 text-sm font-semibold text-fg">{itemLabel(c.item)}</div>
          </div>
          <div className="flex items-center gap-2 text-xs text-dim">
            <Icon size={14} />
            {c.item.format === 'audio' ? t('{time} restantes', { time: formatHours(Math.max(0, c.item.duration - (c.item.progress?.position ?? 0))) }) : `${Math.round(pct * 100)} %`}
          </div>
        </div>
        <div className="progress-track absolute inset-x-0 bottom-0"><div className="progress-bar" style={{ width: `${pct * 100}%` }} /></div>
        <CardActions info={info} />
      </div>
    </Link>
  )
}
