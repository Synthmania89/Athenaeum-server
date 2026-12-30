import { Cast, Gauge, Moon, SlidersHorizontal } from 'lucide-react'
import { useEffect, useRef, useState, type ReactNode } from 'react'
import { formatHours, type ItemDetail } from '../api'
import { locale, t } from '../i18n'
import { keepRate, longer, RATE_MAX, RATE_MIN, rateOf, setWays, SKIPS, sleep, sleepAfter, sleepIn, useRates, wake, ways } from './listen'
import { usePlayer } from './Player'

/** A button of the player and what it opens, just above it. */
export function Tool({ icon, label, name, on, children, className = '', wide }: { icon: ReactNode; /** Beside the picture. */ label?: ReactNode; name: string; on?: boolean; children: (close: () => void) => ReactNode; className?: string; wide?: boolean }) {
  const [open, setOpen] = useState(false), box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const out = (e: PointerEvent) => { if (!box.current?.contains(e.target as Node)) setOpen(false) }, esc = (e: KeyboardEvent) => { if (e.key === 'Escape') { e.stopPropagation(); setOpen(false) } }
    document.addEventListener('pointerdown', out); window.addEventListener('keydown', esc, true)
    return () => { document.removeEventListener('pointerdown', out); window.removeEventListener('keydown', esc, true) }
  }, [open])
  return (
    <div ref={box} className={`play-tool ${className}`}>
      <button type="button" className={`btn h-9 ${label ? 'gap-1 px-2 text-xs' : 'btn-icon w-9'} tabular-nums hover:bg-fg/10 ${on ? 'text-accent' : ''}`} aria-expanded={open} aria-haspopup="dialog" title={name} aria-label={name} onClick={() => setOpen(v => !v)}>{icon}{label}</button>
      {open && <div role="dialog" aria-label={name} className={`pop play-pop ${wide ? 'play-pop-wide' : ''}`}>{children(() => setOpen(false))}</div>}
    </div>
  )
}

const at = (ms: number) => new Date(ms).toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' })
/** When what is on will be over, at the speed it goes. */
export function EndsAt({ left, rate }: { left: number; rate: number }) {
  if (!(left > 0)) return null
  return <span>{t('fini vers {time}', { time: at(Date.now() + left / rate * 1000) })}</span>
}

const NICE = [.8, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4]
export function SpeedTool({ item, className }: { item: ItemDetail; className?: string }) {
  const { rate, setRate, position, total } = usePlayer(); useRates()
  const own = rateOf(item) != null, left = Math.max(0, total - position)
  const put = (r: number) => { const v = Math.round(Math.min(RATE_MAX, Math.max(RATE_MIN, r)) * 100) / 100; setRate(v) }
  return (
    <Tool className={className} icon={<Gauge size={17} />} label={<b className="font-semibold">{rate}×</b>} name={t('Vitesse')} on={rate !== 1}>{() => (
      <div className="space-y-3">
        <div className="flex items-baseline justify-between"><b className="text-lg tabular-nums">{rate.toFixed(2).replace(/0$/, '')}×</b><span className="text-xs text-dim">{left > 0 && <span className="inline-flex gap-3">{formatHours(left / rate)}<EndsAt left={left} rate={rate} /></span>}</span></div>
        <input type="range" dir="ltr" className="slider w-full" min={RATE_MIN} max={RATE_MAX} step={.05} value={rate} aria-label={t('Vitesse')} style={{ ['--fill' as string]: `${(rate - RATE_MIN) / (RATE_MAX - RATE_MIN) * 100}%` }} onChange={e => put(Number(e.target.value))} />
        <div className="flex flex-wrap gap-1.5">{NICE.map(r => <button key={r} className={`chip fopt ${Math.abs(r - rate) < .001 ? 'chip-accent' : ''}`} onClick={() => put(r)}>{r}×</button>)}</div>
        <p className="text-xs leading-relaxed text-dim">{own ? <>{t('Retenue pour cette série.')} <button className="font-semibold text-accent hover:underline" onClick={() => { keepRate(item, null); setRate(rate, true) }}>{t('La garder pour tout')}</button></> : t('La même pour tout. En la changeant ici, elle est retenue pour cette série.')}</p>
      </div>)}
    </Tool>
  )
}

export function SleepTool({ item, className }: { item: ItemDetail; className?: string }) {
  const { position, rate } = usePlayer(), s = sleep.use(), w = ways.use(), [free, setFree] = useState(25), [, turn] = useState(0)
  const on = s.until != null || s.end != null
  useEffect(() => { if (s.until == null) return; const h = window.setInterval(() => turn(n => n + 1), 10_000); return () => window.clearInterval(h) }, [s.until])
  const left = s.until != null ? Math.max(0, s.until - Date.now()) / 1000 : s.end != null ? Math.max(0, s.end - position) / rate : 0
  const motion = async (yes: boolean) => {
    // An iPhone asks its owner first.
    const ask = (window as unknown as { DeviceMotionEvent?: { requestPermission?: () => Promise<string> } }).DeviceMotionEvent?.requestPermission
    if (yes && ask) { try { if (await ask() !== 'granted') return } catch { return } }
    setWays({ shake: yes })
  }
  return (
    <Tool className={className} icon={<Moon size={18} className={on ? 'fill-current' : ''} />} label={on ? <b className="font-semibold">{left < 60 ? `${Math.ceil(left)} s` : `${Math.round(left / 60)} min`}</b> : undefined} name={t('Minuterie de sommeil')} on={on}>{() => (
      <div className="space-y-3.5">
        <div className="flex items-baseline justify-between gap-3"><b>{t('S’endormir en écoutant')}</b>{on && <button className="text-sm font-semibold text-accent hover:underline" onClick={wake}>{t('Arrêter la minuterie')}</button>}</div>
        <div className="flex flex-wrap gap-1.5">{[10, 15, 20, 30, 45, 60, 90].map(m => <button key={m} className={`chip fopt ${s.until != null && s.minutes === m ? 'chip-accent' : ''}`} onClick={() => sleepIn(m)}>{t('{n} min', { n: m })}</button>)}</div>
        <label className="flex items-center gap-3 text-sm"><input type="range" dir="ltr" className="slider flex-1" min={5} max={240} step={5} value={free} aria-label={t('Durée libre')} style={{ ['--fill' as string]: `${(free - 5) / 2.35}%` }} onChange={e => setFree(Number(e.target.value))} onPointerUp={() => sleepIn(free)} onKeyUp={() => sleepIn(free)} /><span className="w-16 text-end tabular-nums">{formatHours(free * 60)}</span></label>
        {item.chapters.length > 1 && <div className="flex flex-wrap gap-1.5">{[1, 2, 3].map(n => <button key={n} className={`chip fopt ${s.end != null && s.chapters === n ? 'chip-accent' : ''}`} onClick={() => sleepAfter(n, item, position)}>{n === 1 ? t('Fin du chapitre') : t('Dans {n} chapitres', { n })}</button>)}</div>}
        {on && <p className="text-xs text-dim">{t('Le son baisse, puis s’arrête vers {time}.', { time: at(Date.now() + left * 1000) })} <button className="font-semibold text-accent hover:underline" onClick={() => longer(item)}>{t('Encore un peu')}</button></p>}
        <div className="space-y-2.5 border-t border-hair pt-3 text-sm">
          <label className="flex cursor-pointer items-center gap-2.5"><input type="checkbox" className="h-4 w-4 accent-[var(--accent)]" checked={w.shake} onChange={e => void motion(e.target.checked)} />{t('Secouer le téléphone pour prolonger')}</label>
          <label className="flex items-center justify-between gap-3">{t('Demander si je suis toujours là')}<select className="input h-8 w-auto text-xs" value={w.still} onChange={e => setWays({ still: Number(e.target.value) })}><option value={0}>{t('Jamais')}</option>{[1, 2, 3, 4].map(h => <option key={h} value={h}>{t('après {n} h', { n: h })}</option>)}</select></label>
        </div>
      </div>)}
    </Tool>
  )
}

/** What one sets once: how far the arrows go, what happens after a pause, the moving bars. */
export function WaysTool({ className }: { className?: string }) {
  const w = ways.use(), { visualizer, setVisualizer } = usePlayer()
  const pick = (name: string, v: number, set: (n: number) => void) => <div><div className="label">{name}</div><div className="read-few">{SKIPS.map(s => <button key={s} aria-checked={s === v} role="radio" onClick={() => set(s)}>{s}</button>)}</div></div>
  return (
    <Tool className={className} icon={<SlidersHorizontal size={17} />} name={t('Réglages du lecteur')}>{() => (
      <div className="space-y-3.5 text-sm">
        {pick(t('Reculer de (secondes)'), w.back, n => setWays({ back: n }))}{pick(t('Avancer de (secondes)'), w.fwd, n => setWays({ fwd: n }))}
        <label className="flex cursor-pointer items-center gap-2.5"><input type="checkbox" className="h-4 w-4 accent-[var(--accent)]" checked={w.rewind} onChange={e => setWays({ rewind: e.target.checked })} /><span>{t('Après une pause, reprendre un peu avant')}</span></label>
        <label className="flex cursor-pointer items-center gap-2.5"><input type="checkbox" className="h-4 w-4 accent-[var(--accent)]" checked={visualizer} onChange={e => setVisualizer(e.target.checked)} />{t('Visualiseur')}</label>
      </div>)}
    </Tool>
  )
}

export function CastButton({ className = '' }: { className?: string }) {
  const { cast } = usePlayer()
  if (!cast.can) return null
  return <button type="button" className={`btn btn-icon h-9 w-9 hover:bg-fg/10 ${cast.on ? 'text-accent' : ''} ${className}`} onClick={() => void cast.ask()} title={cast.on ? t('Sur une enceinte ou une télé') : t('Envoyer vers une enceinte ou une télé')} aria-label={t('Envoyer vers une enceinte ou une télé')} aria-pressed={cast.on}><Cast size={18} /></button>
}

/** An arrow that goes round, with how many seconds in its middle. */
export function SkipIcon({ n, back, size = 22 }: { n: number; back?: boolean; size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      <g transform={back ? undefined : 'matrix(-1 0 0 1 24 0)'}><path d="M3.2 12a8.8 8.8 0 1 0 2.9-6.5L3.2 8.1" /><path d="M3.2 3.4v4.7h4.7" /></g>
      <text x="12" y="15.3" textAnchor="middle" fontSize="8.6" fontWeight="700" fill="currentColor" stroke="none">{n}</text>
    </svg>
  )
}
