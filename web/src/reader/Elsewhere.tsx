import { useEffect, useRef, useState } from 'react'
import { MonitorSmartphone, X } from 'lucide-react'
import { api, type Progress } from '../api'
import { t } from '../i18n'
import { offlineState } from '../offline'
import { savedAt } from '../progress'

/** A book left open here, and read further on another device since: it says so, and goes there when asked. Nothing moves by itself under somebody's eyes. */
export function Elsewhere({ itemId, mine, onGo, say }: { itemId: number; mine: () => number; onGo: (p: Progress) => void; /** How the place is said; the share of the book when absent. */ say?: (p: Progress) => string }) {
  const [there, setThere] = useState<Progress | null>(null), refused = useRef(''), opened = useRef(new Date().toISOString())
  useEffect(() => {
    let last = 0, gone = false
    const ask = async () => {
      if (document.visibilityState !== 'visible' || offlineState().offline || Date.now() - last < 15_000) return
      last = Date.now()
      const p = (await api.get<Record<string, Progress>>(`api/me/progress?ids=${itemId}`).catch(() => null))?.[itemId]
      if (gone || !p) return
      const known = savedAt(itemId) ?? opened.current
      // Our own saves come back a moment after they are made.
      if (Date.parse(p.updatedAt) > Date.parse(known) + 2000 && p.updatedAt !== refused.current && Math.abs(p.percent - mine()) > .004) setThere(p); else setThere(null)
    }
    const shown = () => { if (document.visibilityState === 'visible') void ask() }
    const timer = window.setInterval(() => void ask(), 90_000)
    document.addEventListener('visibilitychange', shown); window.addEventListener('focus', shown)
    return () => { gone = true; window.clearInterval(timer); document.removeEventListener('visibilitychange', shown); window.removeEventListener('focus', shown) }
  }, [itemId, mine])
  if (!there) return null
  const where = say?.(there) ?? `${Math.round(there.percent * 100)} %`
  return (
    <div className="elsewhere glass text-fg fade-in" role="status">
      <MonitorSmartphone size={18} className="shrink-0 text-accent" /><span className="min-w-0">{there.percent > mine() ? t('Vous êtes plus loin sur un autre appareil : {where}.', { where }) : t('Vous êtes ailleurs sur un autre appareil : {where}.', { where })}</span>
      <button className="btn btn-primary h-8 shrink-0 px-3 text-sm" onClick={() => { onGo(there); refused.current = there.updatedAt; setThere(null) }}>{t('Y aller')}</button>
      <button className="grid h-8 w-8 shrink-0 place-items-center rounded-lg hover:bg-white/12" onClick={() => { refused.current = there.updatedAt; setThere(null) }} title={t('Rester ici')} aria-label={t('Rester ici')}><X size={16} /></button>
    </div>
  )
}
