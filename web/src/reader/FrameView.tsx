import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { t } from '../i18n'
import { framesOf, type Frame } from './frames'

/** The page of a comic, frame by frame: the page itself moves and grows, so that one never loses where one is on it. */
export function FrameView({ src, alt, rtl, at, frames, onFrames, onImage }: { src: string; alt: string; rtl: boolean; /** Which frame; -1: the whole page. */ at: number; frames: Frame[]; onFrames: (all: Frame[]) => void; onImage: (im: HTMLImageElement) => void }) {
  const box = useRef<HTMLDivElement>(null), [size, setSize] = useState<{ w: number; h: number } | null>(null), [room, setRoom] = useState({ w: innerWidth, h: innerHeight }), [still, setStill] = useState(true), [lost, setLost] = useState(false)
  useLayoutEffect(() => { const el = box.current!, look = () => setRoom({ w: el.clientWidth, h: el.clientHeight }), o = new ResizeObserver(look); look(); o.observe(el); return () => o.disconnect() }, [])
  // The first place of a page is taken at once; one moves from there.
  useEffect(() => { if (!size) return; const h = requestAnimationFrame(() => requestAnimationFrame(() => setStill(false))); return () => cancelAnimationFrame(h) }, [size])
  const arrived = useCallback((im: HTMLImageElement) => { onImage(im); onFrames(framesOf(im, rtl)); setSize({ w: im.naturalWidth, h: im.naturalHeight }) }, [onImage, onFrames, rtl])
  const f = frames[at] ?? { x: 0, y: 0, w: 1, h: 1 }, whole = !frames[at]
  let style: React.CSSProperties = { opacity: 0 }
  if (size) {
    const pad = whole ? 0 : Math.min(28, room.w * .04), s = Math.min((room.w - pad * 2) / (f.w * size.w), (room.h - pad * 2) / (f.h * size.h))
    style = { width: size.w, height: size.h, transform: `translate(${room.w / 2 - (f.x + f.w / 2) * size.w * s}px, ${room.h / 2 - (f.y + f.h / 2) * size.h * s}px) scale(${s})`, transition: still ? 'none' : undefined }
  }
  return (
    <div ref={box} className="frames-box" data-whole={whole}>
      <div className="frames-page" style={style}>
        <img key={src} src={src} alt={alt} draggable={false} onLoad={e => arrived(e.currentTarget)} onError={() => setLost(true)} />
        <i aria-hidden style={{ left: `${f.x * 100}%`, top: `${f.y * 100}%`, width: `${f.w * 100}%`, height: `${f.h * 100}%`, transition: still ? 'none' : undefined }} />
      </div>
      {!size && !lost && <span className="reader-wait pointer-events-none absolute inset-0 grid place-items-center"><span className="h-8 w-8 animate-spin rounded-full border-[3px] border-white/70 border-t-transparent" /></span>}
      {lost && <p className="absolute inset-0 grid place-items-center p-6 text-white/75">{t('Cette page n\'est pas arrivée.')}</p>}
      {frames.length > 1 && <span className="frames-dots" aria-hidden dir={rtl ? 'rtl' : 'ltr'}>{frames.map((_, i) => <b key={i} data-on={i === at} />)}</span>}
      {frames.length > 1 && at >= 0 && <span className="sr-only" aria-live="polite">{t('Case {n} sur {total}', { n: at + 1, total: frames.length })}</span>}
    </div>
  )
}
