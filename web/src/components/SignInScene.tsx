import { useMemo } from 'react'

/** What is behind the sign-in page. "glass" is the window of the owls, as it always was. */
export const SCENES: [id: string, name: string][] = [['glass', 'Le vitrail'], ['stars', 'Le ciel étoilé'], ['shelves', 'La bibliothèque, le soir'], ['aurora', 'Les aurores'], ['rain', 'La pluie sur la vitre'], ['none', 'Rien']]

/** Numbers that look thrown and are the same each time: nothing moves when the page is drawn again. */
const dice = (seed: number) => () => { seed = Math.imul(seed ^ seed >>> 15, 0x2c1b3c6d) + 0x9e3779b9 | 0; return ((seed ^ seed >>> 13) >>> 0) / 4294967296 }

function Stars() {
  const { sky, line } = useMemo(() => {
    const r = dice(7), sky = Array.from({ length: 170 }, () => ({ x: r() * 100, y: r() * 100, s: r() ** 3 * 1.7 + .35, d: r() * 7, w: r() < .3 }))
    // An owl among the stars: two eyes, a beak, the ears and the wings.
    const owl = [[72, 22], [76, 27], [82, 24.5], [88, 27], [92, 22], [90.5, 34], [92, 47], [86, 58], [82, 62], [78, 58], [72, 47], [73.5, 34], [72, 22]]
    return { sky, line: owl.map(([x, y]) => [x * .8 + 24, y * .8 + 4]) }
  }, [])
  return (
    <svg viewBox="0 0 100 100" preserveAspectRatio="xMidYMid slice" className="scene-stars">
      <polyline points={line.map(p => p.join(',')).join(' ')} className="scene-owl" /><polyline points="86.4,31.2 89.6,36 92.8,31.2" className="scene-owl" />
      {[...line.slice(1), [86.4, 30.4], [92.8, 30.4], [89.6, 36]].map(([x, y], i) => <circle key={`o${i}`} cx={x} cy={y} r=".42" className="scene-star" style={{ animationDelay: `${-i * .7}s` }} />)}
      {sky.map((s, i) => <circle key={i} cx={s.x} cy={s.y} r={s.s * .16} className={s.w ? 'scene-star' : 'scene-dot'} style={s.w ? { animationDelay: `${-s.d}s` } : undefined} />)}
    </svg>
  )
}

function Shelves() {
  const rows = useMemo(() => { const r = dice(21); return Array.from({ length: 6 }, () => { const books: { x: number; w: number; h: number; c: number; lean: number }[] = []; let x = 1; while (x < 99) { const w = .9 + r() * 1.7; if (r() < .07) { x += 2 + r() * 4; continue } books.push({ x, w, h: 8.4 + r() * 4.2, c: Math.floor(r() * 4), lean: r() < .05 ? -9 : 0 }); x += w + .1 } return books }) }, [])
  return (
    <svg viewBox="0 0 100 96" preserveAspectRatio="xMidYMid slice" className="scene-shelves">
      {rows.map((books, i) => <g key={i} transform={`translate(0 ${i * 16})`}>{books.map((b, k) => <rect key={k} x={b.x} y={15 - b.h} width={b.w} height={b.h} rx=".18" className={`scene-book scene-book-${b.c}`} transform={b.lean ? `rotate(${b.lean} ${b.x + b.w} 15)` : undefined} />)}<rect x="0" y="15" width="100" height=".8" className="scene-board" /></g>)}
    </svg>
  )
}

function Rain() {
  const drops = useMemo(() => { const r = dice(3); return Array.from({ length: 46 }, () => ({ x: r() * 100, l: 5 + r() * 11, t: 1.1 + r() * 1.3, d: r() * 4, o: .3 + r() * .5 })) }, [])
  return <div className="scene-rain">{drops.map((d, i) => <i key={i} style={{ insetInlineStart: `${d.x}%`, height: `${d.l}vh`, opacity: d.o, animationDuration: `${d.t}s`, animationDelay: `${-d.d}s` }} />)}</div>
}

export function SignInScene({ scene }: { scene?: string }) {
  if (scene === 'none') return null
  if (!scene || scene === 'glass') return <div className="window-light" aria-hidden><img src="avatars/back-violet.webp" alt="" /></div>
  return <div className="scene" data-scene={scene} aria-hidden>{scene === 'stars' ? <Stars /> : scene === 'shelves' ? <Shelves /> : scene === 'rain' ? <Rain /> : <><b /><b /><b /></>}<span /></div>
}
