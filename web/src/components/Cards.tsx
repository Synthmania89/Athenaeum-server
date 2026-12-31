import { Link } from '@tanstack/react-router'
import { useLayoutEffect, useRef, useState, type CSSProperties, type MouseEvent } from 'react'
import { BookOpen, Check, ChevronDown, Headphones, Play, Star } from 'lucide-react'
import { api, formatHours, img, itemLabel, type ContinueEntry, type ItemCard, type LibraryKind, type SeriesCard } from '../api'
import { seriesLabel, seriesParts, shelfName, titleParts } from '../titles'
import { Title } from './Title'
import { posterWidth, useCardSize } from '../cardSize'
import { blurUrl, Img } from './Img'
import { t, tn } from '../i18n'
import { languageName } from './About'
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

/** Dark letters mean a badge that was drawn on a plain bright colour: "new", "read". */
const dark = (c?: string) => !!c && /^(#0{3,6}|#1{3,6}|black)$/i.test(c)

/** A badge in coloured glass (styles.css). `bg`, from before there was a tint, gives the colour of the glass. */
function BadgeView({ b }: { b: Badge }) {
  const tint = b.tint ?? b.bg
  const lit = dark(b.color)
  return (
    <span className={`ath-badge ${b.icon && !b.text ? 'ath-badge-icon' : ''} ${b.label && !b.text ? 'ath-badge-more' : ''} ${lit ? 'ath-badge-lit' : ''} ${lit && tint === 'var(--accent)' ? 'ath-badge-accent' : ''} ${b.className ?? ''}`} title={b.title}
      style={{ '--tint': tint, color: lit || !b.color || b.tint ? undefined : b.color } as CSSProperties}>
      {b.icon && <span className="ath-badge-svg" dangerouslySetInnerHTML={{ __html: b.icon }} />}
      {b.text && <span>{b.text}</span>}
      {/* Opens to the left or right of the icon while the card is pointed at. */}
      {b.label && !b.text && <span className="ath-badge-name"><span>{b.label}</span></span>}
    </span>
  )
}

/** Small buttons a plugin adds on hover ("remove from Continue"). */
export function CardActions({ info }: { info: CardInfo }) {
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

/** A cover that is a book has a spine; an audiobook or a podcast is a square sleeve. Manga opens the other way. */
export const binding = (square: boolean, kind?: LibraryKind | null) => (square ? '' : kind === 'manga' ? 'bound bound-right' : 'bound')

/** Width of a poster in a row: styles.css, scaled by the size chosen in the profile. */
export const cardWidth = (square: boolean) => (square ? 'poster-square' : 'poster')

/** `hand`: the covers of its first volumes, which stand behind the first one on a shelf. `note`: said under its name, in the place of its author. */
export function SeriesPoster({ s, square, kind, context = 'library', hand, note }: { s: SeriesCard; square?: boolean; kind?: LibraryKind; context?: CardContext; hand?: string[] | null; note?: string }) {
  useExt()
  const px = posterWidth(useCardSize())
  const sq = square ?? (kind === 'audiobook' || kind === 'podcast')
  const info = seriesInfo(kind && !s.kind ? { ...s, kind } : s, context)
  const builtIn = !ext.hideBuiltInBadges()
  const name = seriesLabel(s)
  const behind = (hand ?? []).filter(k => k !== s.cover).slice(0, 2)
  // A book that belongs to no series has no page but its own.
  const to = s.itemId ? { to: '/item/$id', params: { id: String(s.itemId) } } as const : { to: '/series/$id', params: { id: String(s.id) } } as const
  return (
    <Link {...to} className={`card group block ${cardWidth(sq)} ${behind.length > 0 ? `stack stack-${behind.length}` : ''}`}>
      {behind.map((k, n) => <span key={k} className={`stack-back stack-back-${n + 1} ${binding(sq, info.kind)}`} aria-hidden><img src={img(k, 200)} alt="" loading="lazy" decoding="async" /></span>)}
      <div className={`card-img ${binding(sq, info.kind)}`} style={{ aspectRatio: sq ? '1' : '2 / 3' }}>
        <Img k={s.cover} hash={s.blurhash} width={px} alt={name} title={s.only?.title ?? s.name} className="h-full w-full" />
        <CardBadges info={info} />
        <CardActions info={info} />
        {(s.also?.length ?? 0) > 1 && <span className="card-also" title={t('Ici en plusieurs formes')}>{s.also!.includes('audiobook') && <Headphones size={14} />}{s.also!.some(k => k !== 'audiobook') && <BookOpen size={14} />}</span>}
        {(s.tongues?.length ?? 0) > 1 && <span className={`card-also card-tongues ${(s.also?.length ?? 0) > 1 ? 'card-over' : ''}`} title={s.tongues!.map(l => languageName(l)).join(', ')}>{s.tongues!.slice(0, 3).map(l => <span key={l}>{l}</span>)}{s.tongues!.length > 3 && <span>+{s.tongues!.length - 3}</span>}</span>}
        {builtIn && s.itemCount > 1 && (
          <span className="ath-badge !absolute end-2 top-2 z-[2]">{s.itemCount}</span>
        )}
        {builtIn && s.readPercent >= 0.999 && (
          <span className="absolute start-1.5 top-1.5 z-[2] grid h-6 w-6 place-items-center rounded-full bg-accent text-on-accent shadow"><Check size={14} strokeWidth={3} /></span>
        )}
        {s.readPercent > 0 && s.readPercent < 0.999 && (
          <div className="progress-track absolute inset-x-0 bottom-0"><div className="progress-bar" style={{ width: `${s.readPercent * 100}%` }} /></div>
        )}
      </div>
      <div className="cap">
        <div className={`${s.only ? 'line-clamp-3' : 'truncate'} text-[length:calc(.94rem*var(--card-type,1))] font-semibold leading-snug text-fg`} title={name}><Title parts={seriesParts(s)} /></div>
        <div className="flex gap-2 text-[length:calc(.82rem*var(--card-type,1))] text-dim"><span className="truncate">{note ?? (s.authors?.split(',')[0] || (s.year ? '' : '\u00a0'))}</span>{s.year && <span className="shrink-0 opacity-75">{s.year}</span>}</div>
      </div>
    </Link>
  )
}

/** `under`: said under the title, in the place of the length. `here`: on the page of its series; `alone`: the only book of its series. */
export function ItemPoster({ i, square, onOpen, kind, seriesName, seriesCover, under, here, alone, even }: { i: ItemCard; square: boolean; onOpen?: () => void; kind?: LibraryKind; seriesName?: string; seriesCover?: string | null; under?: string | null; here?: boolean; alone?: boolean; /** As high as its neighbours, whatever its shape. */ even?: boolean }) {
  useExt()
  const px = posterWidth(useCardSize())
  const pct = i.progress?.finished ? 1 : i.progress?.percent ?? 0
  const info = itemInfo(i, 'series', kind, seriesName)
  const builtIn = !ext.hideBuiltInBadges()
  const parts = titleParts(i, { series: seriesName, kind, here, alone })
  const name = parts.map(p => p.before + p.text).join('')
  const body = (
    <>
      <div className={`card-img ${binding(square, kind)}`} style={{ aspectRatio: square ? '1' : even ? '2 / 3' : `${Math.min(Math.max(i.aspect || 0.7, 0.5), 1)}` }}>
        <Img k={i.cover ?? (kind === 'podcast' ? seriesCover : null)} hash={i.blurhash} width={px} title={i.title || seriesName || name} className="h-full w-full" />
        <CardBadges info={info} />
        <CardActions info={info} />
        {builtIn && i.progress?.finished && <span className="absolute start-1.5 top-1.5 z-[2] grid h-6 w-6 place-items-center rounded-full bg-accent text-on-accent shadow"><Check size={14} strokeWidth={3} /></span>}
        {pct > 0 && pct < 1 && <div className="progress-track absolute inset-x-0 bottom-0"><div className="progress-bar" style={{ width: `${pct * 100}%` }} /></div>}
      </div>
      <div className="cap">
        <div className={`${parts.length > 2 ? 'line-clamp-3' : 'line-clamp-2'} text-[length:calc(.94rem*var(--card-type,1))] font-semibold leading-snug text-fg`} title={name}><Title parts={parts} /></div>
        <div className="truncate text-[length:calc(.82rem*var(--card-type,1))] text-dim">{under ? under : i.format === 'audio' ? formatHours(i.duration) : i.pageCount ? tn('{n} page', '{n} pages', i.pageCount) : i.format.toUpperCase()}</div>
      </div>
    </>
  )
  return onOpen
    ? <button onClick={onOpen} className={`card block text-start ${cardWidth(square)}`}>{body}</button>
    : <Link to="/item/$id" params={{ id: String(i.id) }} className={`card block ${cardWidth(square)}`}>{body}</Link>
}

/** "Mature 17+" is said "17+", in a small frame. The whole of it when it is pointed at. */
export function Age({ value }: { value: string }) {
  const adult = /18|adult|xxx|hentai|r\+|rx/i.test(value), n = /\d+/.exec(value)?.[0]
  const short = adult ? '18+' : n ? `${n}+` : /mature/i.test(value) ? '17+' : /teen/i.test(value) ? '13+' : /every|all ages|kid|tous|general/i.test(value) ? '0+' : value.slice(0, 6)
  return <span className="age" data-adult={adult} title={value}>{short}</span>
}

/** As many whole lines as the place holds. "cut": there is more. */
function Lines({ text, whole, onCut }: { text: string; whole: boolean; onCut: (cut: boolean) => void }) {
  const box = useRef<HTMLDivElement>(null)
  const [lines, setLines] = useState(3)
  useLayoutEffect(() => {
    const el = box.current, p = el?.firstElementChild
    if (!el || !p || whole) return
    const look = () => {
      const n = Math.floor((el.clientHeight + 2) / parseFloat(getComputedStyle(p).lineHeight))
      setLines(n); requestAnimationFrame(() => onCut(p.scrollHeight > p.clientHeight + 4))
    }
    const o = new ResizeObserver(look); look(); o.observe(el)
    return () => o.disconnect()
  }, [text, whole, onCut])
  return <div ref={box} className="resume-words"><p style={whole ? undefined : { WebkitLineClamp: Math.max(1, lines), visibility: lines < 1 ? 'hidden' : undefined }}>{text}</p></div>
}

/** The card of a book that was begun, or that comes next: what it is, what it is about, and how far it was read. Its text opens where it stands. */
export function ContinueCard({ c, context = 'continue' }: { c: ContinueEntry; context?: CardContext }) {
  useExt()
  const info = itemInfo(c.item, context, c.kind, c.seriesName)
  const sq = c.kind === 'audiobook' || c.kind === 'podcast'
  const pct = c.item.progress?.percent ?? 0
  const audio = c.item.format === 'audio'
  const left = audio ? t('{time} restantes', { time: formatHours(Math.max(0, c.item.duration - (c.item.progress?.position ?? 0))) }) : pct > 0 || c.item.pageCount === 0 ? `${Math.round(pct * 100)} %` : tn('{n} page', '{n} pages', c.item.pageCount)
  const name = itemLabel(c.item, { series: c.seriesName, kind: c.kind, alone: c.alone })
  const wash = blurUrl(c.item.blurhash)
  const [whole, setWhole] = useState(false), [cut, setCut] = useState(false), [all, setAll] = useState<string | null>(null)
  // The card has the first words; the rest is asked when somebody wants it.
  const more = !!c.summary && (cut || c.summary.endsWith('…'))
  const open = (e: MouseEvent) => {
    e.preventDefault(); e.stopPropagation(); setWhole(v => !v)
    if (!all && c.summary?.endsWith('…')) void api.get<{ summary: string | null; about?: string | null }>(`api/peek/item/${c.item.id}`).then(x => setAll(x.summary ?? x.about ?? null)).catch(() => {})
  }
  const by = (c.authors ?? '').split(',').map(x => x.trim()).filter(Boolean), facts = [c.year, by.length > 0 && by.slice(0, 2).join(', ')].filter(Boolean)
  return (
    <Link to="/item/$id" params={{ id: String(c.item.id) }} className="card group block poster-wide">
      <div className="card-img resume poster-wide-img" data-whole={whole}>
        <div className="resume-wash" aria-hidden><i style={{ background: wash ? `url(${wash}) center / cover` : c.seriesCover ? `url(${img(c.seriesCover, 200)}) center / cover` : 'linear-gradient(120deg, var(--accent-dark), var(--bg2))' }} /></div>
        <div className={`relative ${whole ? 'resume-cover' : 'h-full'} shrink-0 overflow-hidden shadow-[0_10px_18px_-8px_rgba(0,0,0,.7)] ${sq ? 'aspect-square rounded-lg' : `aspect-[2/3] ${binding(false, c.kind)}`}`}>
          <Img k={c.item.cover ?? (c.kind === 'podcast' ? c.seriesCover : null)} hash={c.item.blurhash} width={400} title={c.item.title || c.seriesName} className="h-full w-full" />
        </div>
        <div className="flex min-w-0 flex-1 flex-col py-0.5 pe-1">
          <div className="resume-title line-clamp-2 shrink-0 text-[1.02rem] font-bold leading-snug" title={name}>{name}</div>
          {!name.includes(shelfName(c.seriesName, c.kind)) && !(c.alone && c.item.saga) && <div className="mt-0.5 truncate text-[.84rem] text-white/75">{c.seriesName}</div>}
          {(!!c.rating || c.ageRating || facts.length > 0) && <div className="resume-facts">
            {!!c.rating && <span className="resume-stars" title={t('Note')}><Star size={13} className="fill-current" />{c.rating.toFixed(1)}</span>}
            {c.ageRating && <Age value={c.ageRating} />}
            {facts.map((f, n) => <span key={n}>{f}</span>)}
          </div>}
          {c.summary ? <Lines text={whole && all ? all : c.summary} whole={whole} onCut={setCut} /> : <div className="flex-1" />}
          <div className="mt-2 flex items-end justify-between gap-3">
            <div className="min-w-0 flex-1">
              <div className="mb-1.5 flex items-center gap-1.5 truncate text-[.82rem] font-medium text-white/85">{audio ? <Headphones size={14} /> : <BookOpen size={14} />}{left}</div>
              <div className="meter"><span style={{ width: `${pct * 100}%` }} /></div>
            </div>
            {(more || whole) && <button type="button" className="resume-more -me-2" onClick={open} aria-expanded={whole} title={whole ? t('Réduire') : t('Tout lire')} aria-label={whole ? t('Réduire') : t('Tout lire')}><ChevronDown size={19} /></button>}
            <span className="resume-go">{audio ? <Play size={16} className="ms-0.5 fill-current" /> : <BookOpen size={17} />}</span>
          </div>
        </div>
        <CardActions info={info} />
      </div>
    </Link>
  )
}
