import { useEffect, useRef, useState } from 'react'
import { img } from '../api'

/** How much of a picture to show, from 0 to 1: a white page would turn the colours of the theme to grey, a coloured cover gives them its light. */
function strength(im: HTMLImageElement) {
  try {
    const c = document.createElement('canvas'); c.width = c.height = 8
    const g = c.getContext('2d', { willReadFrequently: true })!
    g.drawImage(im, 0, 0, 8, 8)
    const d = g.getImageData(0, 0, 8, 8).data
    let light = 0, colour = 0
    for (let i = 0; i < d.length; i += 4) { const a = Math.max(d[i], d[i + 1], d[i + 2]), b = Math.min(d[i], d[i + 1], d[i + 2]); light += (a + b) / 510; colour += (a - b) / 255 }
    const n = d.length / 4, pale = Math.max(0, light / n - .6) / .4
    return Math.round(100 * (1 - .82 * pale * (1 - Math.min(1, 2.2 * colour / n)))) / 100
  } catch { return 1 }
}

/**
 * The picture of what is looked at, very much out of focus, behind the whole page. It follows the shelf in view: the next picture is loaded first, and
 * then takes the place of the one before. A small one is enough, and is most often there already.
 */
export function Atmosphere({ k }: { k: string | null | undefined }) {
  const [layers, setLayers] = useState<{ k: string; s: number }[]>([])
  const wanted = useRef(k)
  useEffect(() => {
    wanted.current = k
    if (!k) return
    // Somebody who scrolls fast does not make the page flicker.
    const h = setTimeout(() => {
      const next = new Image()
      next.onload = () => { if (wanted.current === k) setLayers(l => [...l.filter(x => x.k !== k), { k, s: strength(next) }].slice(-2)) }
      next.src = img(k, 200)!
    }, 180)
    return () => clearTimeout(h)
  }, [k])
  return (
    <div className="atmosphere" aria-hidden>
      <div>{layers.map((x, n) => <img key={x.k} src={img(x.k, 200)} alt="" data-on={n === layers.length - 1} style={{ '--s': x.s } as React.CSSProperties} />)}</div>
    </div>
  )
}
