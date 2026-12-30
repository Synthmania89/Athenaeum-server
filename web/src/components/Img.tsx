import { decode } from 'blurhash'
import { useMemo, useState } from 'react'
import { img } from '../api'

const cache = new Map<string, string>()

/** Blurhash -> tiny data URL, decoded once per hash. */
export function blurUrl(hash: string | null | undefined) {
  if (!hash) return undefined
  const hit = cache.get(hash)
  if (hit) return hit
  try {
    const w = 24, h = 32
    const pixels = decode(hash, w, h)
    const canvas = document.createElement('canvas')
    canvas.width = w; canvas.height = h
    const ctx = canvas.getContext('2d')!
    const data = ctx.createImageData(w, h)
    data.data.set(pixels)
    ctx.putImageData(data, 0, 0)
    const url = canvas.toDataURL()
    cache.set(hash, url)
    return url
  } catch { return undefined }
}

/** The same number for the same title, on every device. */
const seedOf = (s: string) => { let n = 2166136261; for (let i = 0; i < s.length; i++) n = Math.imul(n ^ s.charCodeAt(i), 16777619); return n >>> 0 }
/** A cover for a book that has none: cloth in a colour of its own, a drawing that belongs to its title, and a binding. */
export function NoCover({ title }: { title: string }) {
  const n = seedOf(title), hue = n % 360, kind = (n >>> 9) % 5, turn = (n >>> 13) % 360, k = 6 + (n >>> 17) % 5
  const line = { fill: 'none', stroke: `hsl(${(hue + 28) % 360} 60% 78% / .5)`, strokeWidth: 1.1 }
  const art = kind === 0 ? Array.from({ length: k }, (_, i) => <circle key={i} cx="50" cy="96" r={6 + i * 5.2} {...line} />)
    : kind === 1 ? Array.from({ length: k * 2 }, (_, i) => <path key={i} d={`M50 96 L50 ${62 - (i % 2) * 9}`} transform={`rotate(${i * 180 / k} 50 96)`} {...line} />)
      : kind === 2 ? Array.from({ length: k }, (_, i) => <rect key={i} x={50 - 5 - i * 3.6} y={96 - 5 - i * 3.6} width={10 + i * 7.2} height={10 + i * 7.2} rx="2" transform={`rotate(${turn / 8 + i * 9} 50 96)`} {...line} />)
        : kind === 3 ? Array.from({ length: k }, (_, i) => <path key={i} d={`M14 ${76 + i * 6} q9 -9 18 0 t18 0 t18 0 t18 0`} {...line} />)
          : Array.from({ length: k }, (_, i) => <ellipse key={i} cx="50" cy="96" rx="30" ry={5 + i * 4.6} transform={`rotate(${i * 180 / k} 50 96)`} {...line} />)
  return (
    <div className="no-cover" style={{ '--hue': hue } as React.CSSProperties}>
      <svg viewBox="0 0 100 150" preserveAspectRatio="xMidYMax slice" aria-hidden>{art}</svg>
      <span>{title}</span>
    </div>
  )
}

interface Props {
  k: string | null | undefined
  hash?: string | null
  width: number
  alt?: string
  className?: string
  eager?: boolean
  fit?: 'cover' | 'contain'
  /** Written on the card when there is no cover. */
  title?: string
}

/**
 * Cover image: blurred placeholder at once, the real WebP fades in. srcset asks for 1x/2x of the
 * layout width; the server snaps to its pre-built sizes and the browser caches it for a year.
 */
export function Img({ k, hash, width, alt = '', className = '', eager, fit = 'cover', title }: Props) {
  const [loaded, setLoaded] = useState(false)
  // The picture of a filmed episode, in the square of a podcast: whole, with its own colours above and below.
  const [wide, setWide] = useState(false)
  const placeholder = useMemo(() => blurUrl(hash), [hash])
  return (
    <div className={`relative overflow-hidden ${className}`} style={placeholder ? { backgroundImage: `url(${placeholder})`, backgroundSize: 'cover' } : undefined}>
      {!k && title && <NoCover title={title} />}
      {k && (
        <img
          src={img(k, width)}
          srcSet={`${img(k, width)} 1x, ${img(k, width * 2)} 2x`}
          alt={alt}
          loading={eager ? 'eager' : 'lazy'}
          decoding="async"
          onLoad={e => {
            const { naturalWidth: w, naturalHeight: h, clientWidth: cw, clientHeight: ch } = e.currentTarget
            setWide(h > 0 && ch > 0 && w / h > 1.3 && cw / ch > .9 && cw / ch < 1.15)
            setLoaded(true)
          }}
          className={`absolute inset-0 h-full w-full transition-opacity duration-300 ${fit === 'cover' && !wide ? 'object-cover' : 'object-contain'} ${loaded ? 'opacity-100' : 'opacity-0'}`}
        />
      )}
    </div>
  )
}
