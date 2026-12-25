// What happened to the accounts: wrong passwords, locked accounts, new devices, changed rights. And a new password for somebody who lost theirs.
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Copy, KeyRound, LockKeyhole, LockOpen, MonitorSmartphone, ShieldAlert, ShieldCheck, UserCog, UserRoundX, Wand2, type LucideIcon } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, ApiError } from '../api'
import { Modal, Spinner } from '../components/Modal'
import { locale, t } from '../i18n'
import { ago, Card } from './ui'

interface Event { id: number; at: string; firstAt: string; userId: number | null; name: string; kind: string; from: string | null; device: string | null; count: number; by: string | null; alert: boolean; seen: boolean }
interface Security { alerts: number; events: Event[] }

export const alertCount = (n: number) => (n === 1 ? t('1 alerte') : t('{n} alertes', { n }))
export const useSecurity = (user?: number) => useQuery({ queryKey: ['admin', 'security', user ?? 0], queryFn: () => api.get<Security>(`api/admin/security${user ? `?user=${user}` : '?limit=60'}`), refetchInterval: 60_000 })

const ICONS: Record<string, LucideIcon> = { failed: KeyRound, locked: LockKeyhole, unknown: UserRoundX, device: MonitorSmartphone, password: KeyRound, reset: KeyRound, unlocked: LockOpen, key: KeyRound }
function said(e: Event) {
  const name = e.by ?? '?'
  switch (e.kind) {
    case 'failed': return t('Mauvais mot de passe')
    case 'locked': return t('Compte bloqué 15 minutes après 5 erreurs')
    case 'unknown': return t('Essais avec un nom qui n\'existe pas')
    case 'device': return t('Connexion depuis un appareil')
    case 'password': return t('Mot de passe changé par la personne')
    case 'reset': return t('Mot de passe changé par {name}', { name })
    case 'admin': return t('Devenu administrateur (par {name})', { name })
    case 'notAdmin': return t('N\'est plus administrateur (par {name})', { name })
    case 'disabled': return t('Compte désactivé (par {name})', { name })
    case 'enabled': return t('Compte réactivé (par {name})', { name })
    case 'key': return t('Clé API créée')
    case 'unlocked': return t('Débloqué par {name}', { name })
    default: return e.kind
  }
}

function Lines({ events, who }: { events: Event[]; who?: boolean }) {
  if (!events.length) return <p className="flex items-center gap-2 text-sm text-dim"><ShieldCheck size={18} className="text-accent" />{t('Rien à signaler.')}</p>
  return (
    <ul className="divide-y divide-line">
      {events.map(e => {
        const Icon = ICONS[e.kind] ?? UserCog
        return (
          <li key={e.id} className="flex items-start gap-3 py-2.5">
            <span className={`mt-0.5 grid h-8 w-8 shrink-0 place-items-center rounded-full ${e.alert ? 'bg-amber-500/25 text-amber-500' : 'bg-well text-dim'}`}><Icon size={16} /></span>
            <div className="min-w-0 flex-1">
              <p className="text-[.95rem] leading-snug">{who && <b>{e.userId ? e.name : t('Nom inconnu')}{locale().startsWith('fr') ? '\u00a0: ' : ': '}</b>}{said(e)}{e.count > 1 && <span className="ms-2 rounded bg-well px-1.5 py-0.5 text-xs font-semibold tabular-nums">{t('{n} fois', { n: e.count })}</span>}</p>
              <p className="mt-0.5 break-words text-[.84rem] text-dim" title={new Date(e.at).toLocaleString(locale())}>{[ago(e.at), e.device, e.from].filter(Boolean).join(', ')}</p>
            </div>
          </li>
        )
      })}
    </ul>
  )
}

/** On top of the accounts: what deserves a look, for all of them. */
export function SecurityCard({ onSeen }: { onSeen: () => void }) {
  const qc = useQueryClient()
  const { data } = useSecurity()
  const [all, setAll] = useState(false)
  if (!data) return null
  const alerts = data.events.filter(e => e.alert && !e.seen)
  const seen = async () => { await api.post('api/admin/security/seen'); void qc.invalidateQueries({ queryKey: ['admin', 'security'] }); onSeen() }
  return (
    <Card title={t('Sécurité')} actions={<div className="flex flex-wrap gap-2">
      {data.alerts > 0 && <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => void seen()}>{t('Tout marquer comme vu')}</button>}
      {data.events.length > 0 && <button className="btn btn-ghost h-9 px-3.5 text-sm" aria-expanded={all} onClick={() => setAll(!all)}>{all ? t('Réduire') : t('Tout voir')}</button>}</div>}>
      <p className="mb-2 text-sm text-dim">{t('Mauvais mots de passe, comptes bloqués, appareils et changements de droits des 90 derniers jours.')}</p>
      <div className={all ? 'max-h-[26rem] overflow-y-auto' : ''}><Lines events={all ? data.events : alerts.slice(0, 6)} who /></div>
    </Card>
  )
}

export function SecurityDialog({ id, name, onClose }: { id: number; name: string; onClose: () => void }) {
  const qc = useQueryClient()
  const { data } = useSecurity(id)
  // Looked at: the mark next to the name goes away.
  useEffect(() => { if (data?.alerts) void api.post(`api/admin/security/seen?user=${id}`).then(() => qc.invalidateQueries({ queryKey: ['admin', 'security', 0] })) }, [data?.alerts, id, qc])
  return (
    <Modal title={t('Sécurité de {name}', { name })} onClose={onClose} footer={<button className="btn btn-primary" onClick={onClose}>{t('Fermer')}</button>}>
      {data ? <Lines events={data.events} /> : <Spinner />}
    </Modal>
  )
}

/** Easy to read out on the phone: no 0 O 1 l I. */
function propose() {
  // Thirty-two of them: five bits choose one, each as likely as the others.
  const letters = 'abcdefghijkmnpqrstuvwxyz23456789', part = () => [...crypto.getRandomValues(new Uint8Array(4))].map(x => letters[x >> 3]).join('')
  return `${part()}-${part()}-${part()}`
}

export function PasswordDialog({ id, name, onClose, onSaved }: { id: number; name: string; onClose: () => void; onSaved: () => void }) {
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const save = async () => {
    setBusy(true); setError(null)
    try { await api.put(`api/admin/accounts/${id}/password`, { password }); onSaved(); onClose() }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  return (
    <Modal title={t('Nouveau mot de passe pour {name}', { name })} onClose={onClose}
      footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" disabled={busy || password.length < 6} onClick={() => void save()}>{t('Enregistrer')}</button></>}>
      <form className="space-y-4" onSubmit={e => { e.preventDefault(); if (password.length >= 6) void save() }}>
        <div>
          <label className="label" htmlFor="new-pass">{t('Mot de passe')}</label>
          <div className="flex gap-2">
            <input id="new-pass" className="input min-w-0 flex-1" autoFocus autoComplete="off" spellCheck={false} value={password} onChange={e => setPassword(e.target.value)} />
            {password && navigator.clipboard && <button type="button" className="btn btn-ghost btn-icon shrink-0" title={t('Copier')} aria-label={t('Copier')} onClick={() => void navigator.clipboard.writeText(password)}><Copy size={16} /></button>}
          </div>
        </div>
        <button type="button" className="btn btn-ghost" onClick={() => setPassword(propose())}><Wand2 size={16} />{t('Proposer un mot de passe')}</button>
        <p className="text-sm text-dim">{t('Le compte est débloqué s\'il était bloqué, et ses appareils devront se reconnecter. Donnez ce mot de passe à la personne : il ne sera plus affiché.')}</p>
        {error && <p className="flex items-center gap-2 text-sm text-red-400"><ShieldAlert size={16} />{error}</p>}
      </form>
    </Modal>
  )
}
