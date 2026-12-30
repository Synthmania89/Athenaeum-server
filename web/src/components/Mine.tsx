import { useNavigate } from '@tanstack/react-router'
import { Highlighter } from 'lucide-react'
import { useEffect, useRef } from 'react'
import { ext, useExt } from '../ext'
import { t } from '../i18n'
import { STATES, type BookState } from '../journal'
import { Svg } from './ExtSlots'
import { STATE_ICONS } from './ReadState'

export type ReadingsTab = BookState | 'passages'
export const MINE: BookState[] = ['want', 'reading', 'finished', 'paused', 'dropped']

/** Everything of one person's reading under one name: their books, their passages, and the pages that plugins add about it (a journal, their words). */
export function MineTabs({ now }: { now: string }) {
  useExt()
  const go = useNavigate(), box = useRef<HTMLDivElement>(null)
  useEffect(() => { const b = box.current, on = b?.querySelector<HTMLElement>('[aria-selected=true]'); if (b && on) b.scrollLeft = on.offsetLeft - (b.clientWidth - on.offsetWidth) / 2 }, [now])
  const tab = (id: string, icon: React.ReactNode, name: string, run: () => void) => <button key={id} role="tab" aria-selected={id === now} onClick={run}>{icon}{name}</button>
  const to = (tab: ReadingsTab) => () => void go({ to: '/history', search: { tab }, replace: true })
  return (
    <>
      <h1 className="page-title mb-4">{t('Mes lectures')}</h1>
      <div ref={box} className="segments relative mb-6" role="tablist" aria-label={t('Mes lectures')}>
        {MINE.map(s => { const I = STATE_ICONS[s]; return tab(s, <I size={16} />, t(s === 'finished' ? 'Terminés' : s === 'dropped' ? 'Abandonnés' : STATES[s]), to(s)) })}
        {tab('passages', <Highlighter size={16} />, t('Passages'), to('passages'))}
        {ext.pages().filter(p => p.mine).map(p => tab(p.path, <Svg html={p.icon} />, p.title, () => void go({ to: p.path, replace: true })))}
      </div>
    </>
  )
}
