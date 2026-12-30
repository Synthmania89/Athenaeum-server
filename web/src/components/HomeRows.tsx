import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Eye, EyeOff, RotateCcw } from 'lucide-react'
import { useState } from 'react'
import { api, type Home } from '../api'
import { ext, HOME_ROWS, homeOrder, useExt } from '../ext'
import { t } from '../i18n'
import { savePref } from '../userPrefs'
import { useLibraries } from './Layout'
import { OrderList } from './OrderList'

const read = (k: string) => { try { return localStorage.getItem(k) || null } catch { return null } }
/** The rows of the home page as this person arranged them; null: as the administrator did. */
export const homeRows = () => read('ath.home.rows')?.split(',').filter(Boolean) ?? null
export const homeHidden = () => (read('ath.home.without') ?? '').split(',').filter(Boolean).map(Number)

export const RowsValue = () => <>{homeRows() || homeHidden().length ? t('À votre façon') : t('Comme le serveur')}</>

/** What the home page shows to this person, and in which order. */
export function HomeRows() {
  useExt()
  const qc = useQueryClient(), libs = useLibraries()
  const { data } = useQuery({ queryKey: ['home', ''], queryFn: () => api.get<Home>('api/home'), staleTime: 60_000 })
  const [mine, setMine] = useState(homeRows), [without, setWithout] = useState(homeHidden)
  if (!data) return null
  const saved = mine ?? data.sections ?? ['continue', 'upNext', 'recentlyAdded', 'recentlyUpdated'], names = new Map([...HOME_ROWS.map(([k, n]) => [k, t(n)] as const), ...ext.home().map(s => [s.id, s.title] as const)])
  const on = homeOrder(saved).filter(k => names.has(k)), off = [...names.keys()].filter(k => !on.includes(k)), all = [...on, ...off]
  const keep = (order: string[], shown: Set<string>) => { const v = order.map(k => (shown.has(k) ? k : `-${k}`)); setMine(v); savePref('ath.home.rows', v.join(',')); void qc.invalidateQueries({ queryKey: ['home'] }) }
  const turn = (k: string) => { const s = new Set(on); if (s.has(k)) s.delete(k); else s.add(k); keep(all, s) }
  const hide = (id: number) => { const n = without.includes(id) ? without.filter(x => x !== id) : [...without, id]; setWithout(n); savePref('ath.home.without', n.join(',')); void qc.invalidateQueries({ queryKey: ['home'] }) }
  return (
    <div className="grid gap-6 lg:grid-cols-2">
      <div>
        <div className="label">{t('Rangées, dans l\'ordre')}</div>
        <OrderList items={all.map(k => ({ key: k, name: names.get(k)!, label: names.get(k), dim: !on.includes(k), end: <button type="button" className="btn btn-icon h-8 w-8" aria-pressed={on.includes(k)} onClick={() => turn(k)} title={on.includes(k) ? t('Cacher') : t('Montrer')} aria-label={`${names.get(k)} : ${on.includes(k) ? t('Cacher') : t('Montrer')}`}>{on.includes(k) ? <Eye size={16} /> : <EyeOff size={16} />}</button> }))} onOrder={k => keep(k, new Set(on))} />
        {mine && <button className="mt-3 inline-flex items-center gap-1.5 text-sm font-semibold text-accent hover:underline" onClick={() => { setMine(null); savePref('ath.home.rows', ''); void qc.invalidateQueries({ queryKey: ['home'] }) }}><RotateCcw size={14} />{t('Comme le serveur')}</button>}
      </div>
      {(libs.data?.length ?? 0) > 1 && <div>
        <div className="label">{t('Bibliothèques sur l\'accueil')}</div>
        <div className="flex flex-wrap gap-1.5">{libs.data!.map(({ library: l }) => { const shown = !without.includes(l.id); return <button key={l.id} type="button" className={`chip h-8 ${shown ? 'chip-accent' : ''}`} aria-pressed={shown} onClick={() => hide(l.id)}>{shown ? <Eye size={14} /> : <EyeOff size={14} />}{l.name}</button> })}</div>
        <p className="mt-2 text-sm text-dim">{t('Une bibliothèque cachée d\'ici reste ouverte dans le menu.')}</p>
      </div>}
    </div>
  )
}
