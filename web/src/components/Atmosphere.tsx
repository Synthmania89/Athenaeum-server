import { useEffect, useRef, useState } from 'react'
import { img } from '../api'

/**
 * The picture of what is looked at, very much out of focus, behind the whole page. It follows the shelf in view: the next picture is loaded first, and
 * then takes the place of the one before. A small one is enough, and is most often there already.
 */
export function Atmosphere({ k }: { k: string | null | undefined }) {
  const [layers, setLayers] = useState<string[]>([])
  const wanted = useRef(k)
  useEffect(() => {
    wanted.current = k
    if (!k) return
    // Somebody who scrolls fast does not make the page flicker.
    const h = setTimeout(() => {
      const next = new Image()
      next.onload = () => { if (wanted.current === k) setLayers(l => [...l.filter(x => x !== k), k].slice(-2)) }
      next.src = img(k, 200)!
    }, 180)
    return () => clearTimeout(h)
  }, [k])
  return (
    <div className="atmosphere" aria-hidden>
      <div>{layers.map((x, n) => <img key={x} src={img(x, 200)} alt="" data-on={n === layers.length - 1} />)}</div>
    </div>
  )
}
