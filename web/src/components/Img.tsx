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
      {!k && title && <div className="no-cover"><span>{title}</span></div>}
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
