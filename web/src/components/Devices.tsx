import { useQuery, useQueryClient } from '@tanstack/react-query'
import { LogOut, Monitor, Smartphone, TabletSmartphone, Tv } from 'lucide-react'
import { api } from '../api'
import { locale, t, tn } from '../i18n'
import { ago } from '../admin/ui'

interface Device { id: string; name: string; country: string | null; createdAt: string; seenAt: string; here: boolean }
const icon = (name: string) => /iPhone|Android$/.test(name) ? Smartphone : /iPad/.test(name) ? TabletSmartphone : /TV/.test(name) ? Tv : Monitor
const land = (code: string | null) => { if (!code) return null; try { return new Intl.DisplayNames([locale()], { type: 'region' }).of(code) ?? null } catch { return null } }

/** Where an account is signed in. One can be signed out from here, or all of them but this one. `path`: its own devices, or those of somebody else for an administrator. */
export function Devices({ path = 'api/me/devices' }: { path?: string }) {
  const qc = useQueryClient(), key = ['devices', path], { data } = useQuery({ queryKey: key, queryFn: () => api.get<Device[]>(path) }), again = () => qc.invalidateQueries({ queryKey: key })
  if (!data) return null
  if (!data.length) return <p className="text-sm text-dim">{t('Aucun appareil.')}</p>
  const others = data.filter(d => !d.here).length
  return <>
    <ul className="divide-y divide-line">{data.map(d => { const Icon = icon(d.name); return (
      <li key={d.id} className="flex items-center gap-3 py-2.5 first:pt-0"><span className="grid h-10 w-10 shrink-0 place-items-center rounded-xl bg-well text-dim"><Icon size={19} /></span>
        <div className="min-w-0 flex-1"><p className="font-medium">{d.name === '?' ? t('Appareil inconnu') : d.name}{d.here && <span className="chip chip-accent ms-2 h-6 text-xs">{t('Celui-ci')}</span>}</p><p className="text-sm text-dim">{[t('vu {when}', { when: ago(d.seenAt) }), land(d.country)].filter(Boolean).join(', ')}</p></div>
        {!d.here && <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => void api.del(`${path}/${d.id}`).then(again)}><LogOut size={15} />{t('Déconnecter')}</button>}</li>) })}</ul>
    {others > 1 && path === 'api/me/devices' && <button className="btn btn-ghost mt-3" onClick={() => void api.del(path).then(again)}><LogOut size={16} />{tn('Déconnecter l\'autre', 'Déconnecter les {n} autres', others)}</button>}
  </>
}
