import type { ReactNode } from 'react'
import { img, isSquare, type LibraryKind } from '../api'
import { Wide } from '../pages/Series'

/**
 * The head of a collection: the card of the home page, as wide as the page. Its picture, its name, and its covers held like a hand of books,
 * that opens when it is pointed at. Each cover leads to its series.
 */
export function Deck({ name, over, backdrop, banner, poster, hand, kind, facts, children }: {
  name: string; over?: ReactNode; backdrop: string | null; banner?: string | null; poster?: string | null; hand: { cover: string; name: string; go?: () => void }[]; kind: LibraryKind; facts: ReactNode[]; children?: ReactNode
}) {
  // One, two, three or five: with four there would be none in the middle. The first one is on top, and the others on each side of it.
  const some = hand.slice(0, hand.length === 4 ? 3 : 5), two = some.length === 2, far = !backdrop && !banner && !poster
  return (
    <header className={`deal ${isSquare(kind) ? 'deal-square' : ''}`} data-n={some.length}>
      <div className="deal-back" aria-hidden>
        {far ? some[0] && <img src={img(some[0].cover, 400)} alt="" className="deal-far" /> : <Wide backdrop={backdrop} banner={banner} poster={poster} className="fade-in" />}
      </div>
      <div className="deal-said">
        {over}
        <h1>{name}</h1>
        <div className="facts">{facts.map((f, n) => f && <span key={n}>{f}</span>)}</div>
        {children}
      </div>
      <div className="deal-hand">
        {some.map((c, n) => {
const side = two ? n - .5 : Math.ceil(n / 2) * (n % 2 ? -1 : 1), at = { '--at': side, zIndex: 10 - n } as React.CSSProperties
          const cover = <img src={img(c.cover, 400)} alt="" loading="eager" />
          return c.go ? <button key={c.cover} type="button" style={at} title={c.name} aria-label={c.name} onClick={c.go}>{cover}</button> : <span key={c.cover} style={at}>{cover}</span>
        })}
      </div>
    </header>
  )
}
