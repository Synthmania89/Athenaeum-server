import { Link } from '@tanstack/react-router'
import type { ItemCard, NumberKind } from '../api'
import { t, tn } from '../i18n'

export interface Gap { kind: NumberKind; numbers: number[] }

/** The volumes that are not there between two that are. Volumes are counted from the first, issues and chapters from where they begin here. */
export function gapOf(items: ItemCard[]): Gap | null {
  const by = new Map<NumberKind, Set<number>>()
  for (const i of items) if (!i.isSpecial && i.number != null && i.number >= 1 && ['volume', 'issue', 'chapter'].includes(i.numberKind)) (by.get(i.numberKind) ?? by.set(i.numberKind, new Set()).get(i.numberKind)!).add(Math.floor(i.number))
  const main = [...by.entries()].sort((a, b) => b[1].size - a[1].size)[0]
  if (!main) return null
  const [kind, have] = main, last = Math.max(...have), first = kind === 'volume' ? 1 : Math.min(...have), numbers: number[] = []
  for (let n = first; n < last && numbers.length < 2000; n++) if (!have.has(n)) numbers.push(n)
  // One book that calls itself the ninth is not a series with eight holes.
  return numbers.length > 0 && have.size > 1 ? { kind, numbers } : null
}

/** 4, 7, 12–15 */
export function ranges(n: number[]): string {
  const out: string[] = []
  for (let i = 0; i < n.length; i++) { let j = i; while (n[j + 1] === n[j] + 1) j++; out.push(j === i ? String(n[i]) : j === i + 1 ? `${n[i]}, ${n[j]}` : `${n[i]}–${n[j]}`); i = j }
  return out.length > 12 ? `${out.slice(0, 12).join(', ')}…` : out.join(', ')
}

/** A whole series at a glance: a small square for each volume or chapter, coloured by where this person is, and an empty one for each that is missing. */
export function Cells({ items, gap, onOpen, at }: { items: ItemCard[]; gap: Gap | null; at?: number; onOpen: (i: ItemCard) => void }) {
  const missing = new Set(gap?.numbers), out: ({ i: ItemCard } | { n: number })[] = []
  const holes = [...missing].sort((a, b) => a - b)
  for (const i of items) {
    while (holes.length && i.numberKind === gap?.kind && i.number != null && holes[0] < i.number) out.push({ n: holes.shift()! })
    out.push({ i })
  }
  holes.forEach(n => out.push({ n }))
  const read = items.filter(i => i.progress?.finished).length, now = items.filter(i => i.progress && !i.progress.finished && i.progress.percent > 0).length
  const legend = (cls: string, text: string) => <span><i className={`cell ${cls}`} />{text}</span>
  return (
    <div>
      <div className="cells">
        {out.map(x => ('n' in x ? <span key={`x${x.n}`} className="cell cell-gone" title={t('Il manque')}>{x.n}</span> : (
          <Link key={x.i.id} to="/item/$id" params={{ id: String(x.i.id) }} className={`cell ${x.i.progress?.finished ? 'cell-read' : (x.i.progress?.percent ?? 0) > 0 ? 'cell-now' : ''} ${x.i.id === at ? 'cell-at' : ''}`} style={{ '--p': x.i.progress?.percent ?? 0 } as React.CSSProperties}
            title={[x.i.numberLabel ?? x.i.number, x.i.title].filter(v => v != null && v !== '').join(' · ')} onDoubleClick={e => { e.preventDefault(); onOpen(x.i) }}>{x.i.number ?? x.i.numberLabel ?? '·'}</Link>)))}
      </div>
      <div className="cells-legend">{legend('cell-read', tn('{n} lu', '{n} lus', read))}{now > 0 && legend('cell-now', t('{n} en cours', { n: now }))}{legend('', t('{n} pas lus', { n: items.length - read - now }))}{missing.size > 0 && legend('cell-gone', tn('{n} manquant', '{n} manquants', missing.size))}</div>
    </div>
  )
}
