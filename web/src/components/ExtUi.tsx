import { useEffect, useRef, useSyncExternalStore, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { isSquare, type ContinueEntry, type SeriesCard } from '../api'
import { useCardSize } from '../cardSize'
import { bindUi, type UiCard, type UiDialog } from '../ext'
import { t } from '../i18n'
import { playItem, useNow } from '../player/Player'
import { cardWidth, ItemPoster, SeriesPoster } from './Cards'
import { EpisodeRow } from './Episodes'
import { Modal } from './Modal'
import { Row } from './Row'
import { ShelfParts } from './Shelf'

// The interface lends its own covers, rows, episodes and windows to plugins (window.Athenaeum.ui). They are drawn as portals out of the page itself,
// so that they have its links, its player and its theme.

const mounts = new Map<HTMLElement, ReactNode>()
let version = 0
const subs = new Set<() => void>()
const changed = () => { version++; subs.forEach(s => s()) }

function mount(el: HTMLElement, what: ReactNode) {
  // A box of our own: the plugin may empty its element without a warning.
  for (const m of mounts.keys()) if (!m.isConnected) mounts.delete(m)
  const box = document.createElement('div')
  box.className = 'ath-ui'
  el.appendChild(box)
  mounts.set(box, what)
  changed()
  return () => { if (mounts.delete(box)) changed(); queueMicrotask(() => box.remove()) }
}

const dialogs = new Map<number, UiDialog>()
let last = 0
function dialog(x: UiDialog) {
  const id = ++last
  dialogs.set(id, x); changed()
  return { close: () => { if (dialogs.delete(id)) { x.onClose?.(); changed() } } }
}

/** Where what plugins draw with the tools of the interface lives; once, in the frame of the pages. */
export function ExtOutlet() {
  useSyncExternalStore(cb => { subs.add(cb); return () => { subs.delete(cb) } }, () => version)
  return (
    <>
      {[...mounts.entries()].map(([el, what], i) => createPortal(what, el, `m${keyOf(el, i)}`))}
      {[...dialogs.entries()].map(([id, x]) => <ExtDialog key={`d${id}`} x={x} close={() => { if (dialogs.delete(id)) { x.onClose?.(); changed() } }} />)}
    </>
  )
}
const keys = new WeakMap<HTMLElement, number>()
let nextKey = 0
const keyOf = (el: HTMLElement, _: number) => { let k = keys.get(el); if (k === undefined) { k = nextKey++; keys.set(el, k) } return k }

function ExtDialog({ x, close }: { x: UiDialog; close: () => void }) {
  return (
    <Modal title={x.title} onClose={close} wide={x.wide} footer={x.foot ? <Drawn draw={el => x.foot!(el, close)} className="flex w-full flex-wrap items-center justify-end gap-2" /> : undefined}>
      <Drawn draw={el => x.render(el, close)} />
    </Modal>
  )
}
function Drawn({ draw, className }: { draw: (el: HTMLElement) => void | (() => void); className?: string }) {
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!ref.current) return
    ref.current.innerHTML = ''
    let done: void | (() => void)
    try { done = draw(ref.current) } catch (e) { console.warn('[Athenaeum plugin] dialog', e) }
    return () => { if (typeof done === 'function') done() }
    // Drawn once: the plugin changes it from then on.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  return <div ref={ref} className={className} />
}

const isItem = (c: UiCard): c is ContinueEntry & UiCard => 'item' in c
const wide = (c: UiCard) => 'episode' in c || (isItem(c) ? isSquare(c.kind) : 'el' in c ? false : isSquare((c as SeriesCard).kind ?? 'book'))
const cardKey = (c: UiCard) => ('el' in c ? `x${c.key}` : 'episode' in c ? `i${c.episode.item.id}` : isItem(c) ? `i${c.item.id}` : `s${(c as SeriesCard).id}`)

function Card({ c }: { c: UiCard }) {
  if ('el' in c) return <Holder el={c.el} />
  if ('episode' in c) return <ItemPoster i={c.episode.item} square kind="podcast" seriesName={c.show.name} seriesCover={c.show.cover} under={c.under} />
  if (isItem(c)) return <ItemPoster i={c.item} square={isSquare(c.kind)} kind={c.kind} seriesName={c.seriesName} seriesCover={c.seriesCover} alone={c.alone} here={c.here} under={c.under} />
  return <SeriesPoster s={c as SeriesCard} context="home" />
}
/** An element made by the plugin. */
function Holder({ el }: { el: HTMLElement }) {
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => { ref.current?.replaceChildren(el) }, [el])
  return <div ref={ref} className="h-full" />
}

function Grid({ cards, square }: { cards: UiCard[]; square?: boolean }) {
  const scale = useCardSize()
  // Tall and square ones together: the narrower column, so that none is cut.
  const sq = square ?? cards.every(wide)
  return (
    <div className="grid items-start gap-x-5 gap-y-7" style={{ gridTemplateColumns: `repeat(auto-fill, minmax(min(100%, ${(sq ? 168 : 144) * scale}px), 1fr))` }}>
      {cards.map(c => <div key={cardKey(c)} className="ath-cell"><Card c={c} /></div>)}
    </div>
  )
}

function Episodes({ cards, named }: { cards: Extract<UiCard, { episode: unknown }>[]; named?: boolean }) {
  const player = useNow()
  return <ul className="episodes surface">{cards.map(c => <EpisodeRow key={c.episode.item.id} e={c.episode} s={c.show} named={named} onPlay={i => void playItem(player, i.id)} />)}</ul>
}

const Heading = ({ title, note }: { title: string; note?: string }) => <span>{title}{note && <small>{note}</small>}</span>

bindUi({
  row: (el, x) => mount(el, (
    <Row title={x.title ? <Heading title={x.title} note={x.note} /> : null} to={x.to} inside={x.inside}>
      {x.cards.map(c => <div key={cardKey(c)} className={'el' in c ? '' : `${cardWidth(wide(c))} ath-cell`}><Card c={c} /></div>)}
    </Row>
  )),
  grid: (el, x) => mount(el, <Grid cards={x.cards} square={x.square} />),
  shelf: (el, x) => mount(el, <ShelfParts parts={x.parts.map(p => ({ ...p, total: p.total ?? p.cards.length }))} kind={x.kind} rows={x.rows ?? 1} label={x.label} bare={x.bare} />),
  episodes: (el, x) => mount(el, <Episodes cards={x.cards} named={x.named} />),
  dialog,
  confirm: x => new Promise(done => {
    let said = false
    dialog({
      title: x.title, onClose: () => done(said),
      render: el => { const p = document.createElement('p'); p.className = 'text-[.95rem] leading-relaxed'; p.textContent = x.text ?? ''; el.append(p) },
      foot: (el, close) => {
        for (const [name, look, yes] of [[t('Annuler'), 'btn-ghost', false], [x.yes, x.danger ? 'btn-danger' : 'btn-primary', true]] as const) {
          const b = document.createElement('button'); b.type = 'button'; b.className = `btn ${look}`; b.textContent = name; b.onclick = () => { said = yes; close() }; el.append(b)
        }
      },
    })
  }),
})

