import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Check, Pencil } from 'lucide-react'
import { useState } from 'react'
import type { OwnField } from '../admin/Care'
import { api, type ItemDetail } from '../api'
import { useMay } from '../auth'
import { locale, t } from '../i18n'
import { Modal } from './Modal'

/** The fields of the house, on the page of a book: lent to, signed, the shelf… */
export function OwnFields({ d }: { d: ItemDetail }) {
  const qc = useQueryClient(), may = useMay()('edit'), [open, setOpen] = useState(false), [v, setV] = useState<Record<string, string>>({})
  const all = (useQuery({ queryKey: ['fields'], queryFn: () => api.get<OwnField[]>('api/fields'), staleTime: 60_000 }).data ?? []).filter(f => !f.kinds?.length || f.kinds.includes(d.kind)), own = d.own ?? {}
  if (!all.length || !may && !all.some(f => own[f.key])) return null
  const say = (f: OwnField) => f.type === 'yes' ? own[f.key] === 'yes' ? <Check size={16} strokeWidth={3} className="text-accent" /> : null : f.type === 'date' && own[f.key] ? new Date(own[f.key]).toLocaleDateString(locale(), { dateStyle: 'medium' }) : own[f.key]
  const save = async () => { await api.put(`api/admin/items/${d.card.id}/fields`, v); setOpen(false); void qc.invalidateQueries({ queryKey: ['item', d.card.id] }) }
  const some = all.filter(f => own[f.key])
  return <>
    {some.map(f => <div key={f.key}><h3>{f.name}</h3><div>{say(f)}</div></div>)}
    {may && <div className="wide"><button className="chip" onClick={() => { setV(Object.fromEntries(all.map(f => [f.key, own[f.key] ?? '']))); setOpen(true) }}><Pencil size={13} />{some.length ? t('Mes champs') : all.slice(0, 3).map(f => f.name).join(', ')}</button></div>}
    {open && <Modal title={t('Mes champs')} onClose={() => setOpen(false)} footer={<><button className="btn btn-ghost" onClick={() => setOpen(false)}>{t('Annuler')}</button><button className="btn btn-primary" onClick={() => void save()}>{t('Enregistrer')}</button></>}>
      <div className="space-y-4">{all.map(f => <label key={f.key} className={f.type === 'yes' ? 'flex items-center gap-2.5 font-medium' : 'block'}>{f.type === 'yes' ? <><input type="checkbox" className="h-[1.15rem] w-[1.15rem] accent-[var(--accent)]" checked={v[f.key] === 'yes'} onChange={e => setV({ ...v, [f.key]: e.target.checked ? 'yes' : '' })} />{f.name}</> : <><span className="label">{f.name}</span>
        {f.type === 'choice' ? <select className="input" value={v[f.key]} onChange={e => setV({ ...v, [f.key]: e.target.value })}><option value="" />{(f.choices ?? []).map(c => <option key={c}>{c}</option>)}</select> : <input className="input" type={f.type === 'date' ? 'date' : f.type === 'number' ? 'number' : 'text'} step="any" value={v[f.key]} onChange={e => setV({ ...v, [f.key]: e.target.value })} />}</>}</label>)}</div></Modal>}
  </>
}
