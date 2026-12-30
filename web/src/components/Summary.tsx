import { useLayoutEffect, useRef, useState } from 'react'
import { t } from '../i18n'

/** A summary, open. "short": its first lines, when something else is what people come for. A long one is folded and unfolded. */
export function Summary({ text, short }: { text: string; short?: boolean }) {
  const [whole, setWhole] = useState(!short)
  return (
    <div>
      <p className={`prose-summary ${whole ? '' : 'line-clamp-4'}`}>{text}</p>
      {(text.length > 300 || text.split('\n').length > 4) && <button className="mt-2 text-[.95rem] font-semibold text-accent hover:underline" aria-expanded={whole} onClick={() => setWhole(v => !v)}>{whole ? t('Réduire') : t('Tout lire')}</button>}
    </div>
  )
}

/** At the top of a page, under the name: the first lines of what it is about. The rest of them opens there, and the button is there only when lines are missing. */
export function Lead({ text }: { text: string }) {
  const box = useRef<HTMLParagraphElement>(null)
  const [whole, setWhole] = useState(false), [cut, setCut] = useState(false)
  useLayoutEffect(() => {
    const p = box.current
    if (!p || whole) return
    const look = () => setCut(p.scrollHeight > p.clientHeight + 3), o = new ResizeObserver(look)
    look(); o.observe(p)
    return () => o.disconnect()
  }, [text, whole])
  return (
    <div className="lead">
      <p ref={box} data-whole={whole}>{text}</p>
      {(cut || whole) && <button type="button" aria-expanded={whole} onClick={() => setWhole(v => !v)}>{whole ? t('Réduire') : t('Tout lire')}</button>}
    </div>
  )
}
