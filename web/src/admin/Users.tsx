// The accounts: one line for each, that opens on what the person may do, what they may see, and where they are signed in. Invitations. Keys for apps and scripts.
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { BookPlus, Check, Copy, Download, Eye, EyeOff, HandHelping, Inbox, KeyRound, Link2, LockOpen, Mail, Pencil, Plus, ShieldAlert, ShieldCheck, Trash2, UserCog, UserPlus, UserRoundCheck, UserRoundX, X, type LucideIcon } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { api, ApiError } from '../api'
import { useMe } from '../auth'
import { Avatar } from '../components/Avatar'
import { Devices } from '../components/Devices'
import { Fold } from '../components/Fold'
import { DotsMenu } from '../components/Menu'
import { Confirm, Modal, Spinner } from '../components/Modal'
import { OwlPicker } from '../components/OwlPicker'
import { getLang, locale, t, tn } from '../i18n'
import { alertCount, PasswordDialog, SecurityCard, SecurityDialog } from './Security'
import { ago, Card, Page, Toggle, useFlash, type AdminLibrary } from './ui'

interface AdminUser { id: number; username: string; role: string; local: boolean; single: boolean; disabled: boolean; hiddenOnLogin: boolean; seesAdult: boolean; adultInBanner: boolean; avatar: string | null; lastSeenAt: string; lockedUntil: string | null; alerts: number; access: Record<string, boolean>
  rights: number; maxAge: number | null; unrated: boolean; hiddenGenres: string | null; email: string | null }
type Change = Partial<{ role: string; disabled: boolean; hiddenOnLogin: boolean; allowAdult: boolean; adultInBanner: boolean; rights: number; maxAge: number; unrated: boolean; hiddenGenres: string; email: string }>

/** The bits are those of the server (Auth/Rights.cs). */
const RIGHTS: { bit: number; name: string; help: string; Icon: LucideIcon }[] = [
  { bit: 1, name: 'Télécharger', help: 'Prendre le fichier d\'un livre, ici ou dans une autre application.', Icon: Download }, { bit: 2, name: 'Demander', help: 'Demander un livre qui manque.', Icon: HandHelping },
  { bit: 4, name: 'Ajouter', help: 'Envoyer des livres : ils attendent sur le quai.', Icon: BookPlus }, { bit: 8, name: 'Ranger', help: 'Mettre à leur place les livres du quai.', Icon: Inbox },
  { bit: 16, name: 'Modifier', help: 'Corriger les fiches et les images.', Icon: Pencil }, { bit: 32, name: 'Supprimer', help: 'Supprimer un livre et ses fichiers.', Icon: Trash2 },
]
const AGES = [6, 8, 10, 12, 14, 16]

function Rights({ value, onChange }: { value: number; onChange: (v: number) => void }) {
  return <div className="flex flex-wrap gap-2">{RIGHTS.map(({ bit, name, help, Icon }) => { const on = (value & bit) > 0; return <button key={bit} type="button" role="switch" aria-checked={on} title={t(help)} className={`chip h-9 gap-1.5 px-3 ${on ? 'chip-accent' : 'text-dim'}`} onClick={() => onChange(value ^ bit)}><Icon size={15} />{t(name)}</button> })}</div>
}
function Ages({ value, onChange }: { value: number | null; onChange: (v: number | null) => void }) {
  return <div className="flex flex-wrap gap-2">{[null, ...AGES].map(a => <button key={a ?? 0} type="button" aria-pressed={value === a} className={`chip h-9 px-3 ${value === a ? 'chip-accent' : ''}`} onClick={() => onChange(a)}>{a === null ? t('Aucune limite') : t('{n} ans', { n: a })}</button>)}</div>
}
function Doors({ libs, access, adult, onChange }: { libs: AdminLibrary[]; access: Record<string, boolean>; adult: boolean; onChange: (id: number, v: boolean | null) => void }) {
  return (
    <div className="flex flex-wrap gap-2">
      {libs.map(l => {
        const usual = !l.adult || adult, allowed = access[String(l.id)] ?? usual
        return <button key={l.id} type="button" role="switch" aria-checked={allowed} onClick={() => onChange(l.id, !allowed === usual ? null : !allowed)} title={allowed ? t('Ouverte : cliquez pour la fermer à ce compte') : t('Fermée : cliquez pour l\'ouvrir à ce compte')}
          className={`chip h-9 gap-1.5 px-3 ${allowed ? 'chip-accent' : 'text-dim line-through decoration-1 opacity-70'}`}>{allowed ? <Check size={14} strokeWidth={3} /> : <X size={14} strokeWidth={3} />}{l.name}{l.adult && <span className="rounded bg-well px-1 text-[10px] font-bold no-underline">18+</span>}</button>
      })}
    </div>
  )
}
const Part = ({ name, help, children }: { name: string; help?: string; children: ReactNode }) => <div><h3 className="label !mb-2">{name}</h3>{children}{help && <p className="mt-2 max-w-2xl text-sm text-dim">{help}</p>}</div>

export function AdminUsers() {
  const me = useMe(), qc = useQueryClient(), { flash, node } = useFlash()
  const users = useQuery({ queryKey: ['admin', 'users'], queryFn: () => api.get<AdminUser[]>('api/admin/users') }), libs = useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') })
  const [adding, setAdding] = useState(false), [inviting, setInviting] = useState(false), [picking, setPicking] = useState<AdminUser | null>(null), [changing, setChanging] = useState<AdminUser | null>(null), [watching, setWatching] = useState<AdminUser | null>(null), [leaving, setLeaving] = useState<AdminUser | null>(null)
  const reload = () => { void qc.invalidateQueries({ queryKey: ['admin', 'users'] }); void qc.invalidateQueries({ queryKey: ['me'] }) }
  const run = async (what: () => Promise<unknown>, said = t('Enregistré.')) => { try { await what(); reload(); flash(said) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } }
  const update = (u: AdminUser, body: Change) => void run(() => api.put(`api/admin/accounts/${u.id}`, body))
  const photo = (u: AdminUser, file: File) => { const form = new FormData(); form.append('file', file); return run(() => api.post(`api/admin/accounts/${u.id}/avatar`, form), t('Avatar enregistré.')) }
  return (
    <Page title={t('Utilisateurs')} subtitle={t('Chaque ligne s\'ouvre sur ce que la personne peut faire, ce qu\'elle peut voir et ses appareils.')}
      actions={<><button className="btn btn-primary" onClick={() => setInviting(true)}><UserPlus size={17} />{t('Inviter')}</button><button className="btn btn-ghost" onClick={() => setAdding(true)}><Plus size={16} />{t('Compte local')}</button></>}>
      <SecurityCard onSeen={reload} />
      {users.isLoading || !libs.data ? <Spinner /> : users.data?.map(u => {
        const admin = u.role === 'admin', kind = u.local ? t('compte local') : u.single ? t('compte unique') : t('portail')
        return (
          <div key={u.id} className={`relative ${u.disabled ? 'opacity-65' : ''}`}>
            <Fold id={`user-${u.id}`} icon={<Avatar name={u.username} k={u.avatar} size={38} />}
              title={<span className="flex flex-wrap items-center gap-x-2 gap-y-1">{u.username}{admin && <span className="chip chip-accent h-6 text-xs">{t('Administrateur')}</span>}{u.maxAge !== null && !admin && <span className="chip h-6 text-xs">{t('jusqu\'à {n} ans', { n: u.maxAge })}</span>}{u.disabled && <span className="chip h-6 text-xs">{t('Désactivé')}</span>}
                {u.lockedUntil && <span className="chip h-6 bg-red-500/20 text-xs">{t('Bloqué jusqu\'à {time}', { time: new Date(u.lockedUntil).toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' }) })}</span>}{u.alerts > 0 && <span className="chip h-6 gap-1 bg-amber-500/25 text-xs"><ShieldAlert size={13} />{alertCount(u.alerts)}</span>}</span>}
              value={<span className="me-10 hidden sm:inline">{kind}, {t('vu {when}', { when: ago(u.lastSeenAt) })}</span>}>
              <div className="space-y-6 pt-2">
                {admin ? <p className="max-w-2xl text-sm text-dim">{t('Un administrateur peut tout faire et tout voir. Les bibliothèques qu\'on ferme ici ne sont plus montrées dans ses pages.')}</p>
                  : <Part name={t('Ce qu\'il peut faire')}><Rights value={u.rights} onChange={rights => update(u, { rights })} /></Part>}
                <Part name={t('Bibliothèques')}><Doors libs={libs.data} access={u.access} adult={u.seesAdult} onChange={(id, v) => void run(() => api.put(`api/admin/users/${u.id}/access`, { [id]: v }))} /></Part>
                <Part name={t('Ce qu\'il peut voir')}>
                  <div className="space-y-3">
                    {!admin && <><Ages value={u.maxAge} onChange={a => update(u, { maxAge: a ?? -1 })} />
                      {u.maxAge !== null && <Toggle checked={u.unrated} onChange={unrated => update(u, { unrated })} label={t('Montrer aussi ce qui ne dit aucun âge')} help={t('Beaucoup de livres ne le disent pas. Sans cela, seuls ceux qui sont classés pour son âge se voient.')} />}
                      <Kept label={t('Genres cachés, avec des virgules')} value={u.hiddenGenres ?? ''} placeholder={t('Horreur, Policier')} onSave={v => update(u, { hiddenGenres: v })} /></>}
                    {u.maxAge === null && <Toggle checked={u.seesAdult} onChange={v => update(u, { allowAdult: v })} label={t('Peut voir le contenu 18+')} help={t('Séries classées 18+ dans toutes les bibliothèques, et bibliothèques adultes. Sans ce droit, elles n\'apparaissent nulle part.')} />}
                    {u.seesAdult && u.maxAge === null && <Toggle checked={u.adultInBanner} onChange={v => update(u, { adultInBanner: v })} label={t('18+ aussi dans le carrousel de l\'accueil')} />}
                  </div>
                </Part>
                <Part name={t('Compte')}><Kept label={t('Courriel')} type="email" value={u.email ?? ''} placeholder="nom@exemple.com" onSave={v => update(u, { email: v })} help={t('Pour un mot de passe oublié, ou envoyer un livre à sa liseuse.')} /></Part>
                <Part name={t('Appareils connectés')}><Devices path={`api/admin/accounts/${u.id}/devices`} /></Part>
              </div>
            </Fold>
            <div className="absolute end-11 top-[.95rem]"><DotsMenu className="btn btn-icon h-9 w-9 hover:bg-fg/10" groups={[
              [u.lockedUntil ? { label: t('Débloquer'), Icon: LockOpen, run: () => void run(() => api.post(`api/admin/accounts/${u.id}/unlock`), t('Compte débloqué.')) } : null, { label: t('Sécurité'), Icon: ShieldCheck, run: () => setWatching(u) }, u.local ? { label: t('Mot de passe'), Icon: KeyRound, run: () => setChanging(u) } : null, { label: t('Changer l\'avatar'), Icon: UserCog, run: () => setPicking(u) }],
              [u.id !== me.id ? { label: admin ? t('Retirer admin') : t('Rendre admin'), Icon: UserCog, run: () => update(u, { role: admin ? 'user' : 'admin' }) } : null, { label: u.hiddenOnLogin ? t('Montrer sur la page de connexion') : t('Cacher de la page de connexion'), Icon: u.hiddenOnLogin ? Eye : EyeOff, run: () => update(u, { hiddenOnLogin: !u.hiddenOnLogin }) }, u.id !== me.id ? { label: u.disabled ? t('Activer') : t('Désactiver'), Icon: u.disabled ? UserRoundCheck : UserRoundX, run: () => update(u, { disabled: !u.disabled }) } : null],
              [(u.local || u.single) && u.id !== me.id ? { label: t('Supprimer'), Icon: Trash2, danger: true, run: () => setLeaving(u) } : null]]} /></div>
          </div>
        )
      })}
      <Invites libs={libs.data ?? []} flash={flash} open={inviting} onClose={() => setInviting(false)} />
      {picking && <OwlPicker value={picking.avatar} onPick={owl => run(() => api.put(`api/admin/accounts/${picking.id}/avatar`, { owl }), t('Avatar enregistré.'))} onPhoto={f => photo(picking, f)} onClose={() => setPicking(null)} />}
      {changing && <PasswordDialog id={changing.id} name={changing.username} onClose={() => setChanging(null)} onSaved={() => { reload(); flash(t('Mot de passe changé.')) }} />}
      {watching && <SecurityDialog id={watching.id} name={watching.username} onClose={() => { setWatching(null); reload() }} />}
      {leaving && <Confirm title={t('Supprimer {name} ?', { name: leaving.username })} text={t('Ses lectures, ses notes et ses passages sont effacés aussi. On ne peut pas revenir en arrière.')} yes={t('Supprimer')} onYes={() => { const u = leaving; setLeaving(null); void run(() => api.del(`api/admin/accounts/${u.id}`), t('Compte supprimé.')) }} onClose={() => setLeaving(null)} />}
      {adding && <NewUserDialog onClose={() => setAdding(false)} onSaved={() => { reload(); flash(t('Compte créé.')) }} />}
      {node}
    </Page>
  )
}

/** A line that is saved when it is left, or with Enter. */
function Kept({ label, value, placeholder, help, type = 'text', onSave }: { label: string; value: string; placeholder?: string; help?: string; type?: string; onSave: (v: string) => void }) {
  const [v, setV] = useState(value)
  return <label className="block max-w-md"><span className="mb-1 block text-sm font-medium">{label}</span><input className="input" type={type} value={v} placeholder={placeholder} onChange={e => setV(e.target.value)} onKeyDown={e => { if (e.key === 'Enter') e.currentTarget.blur() }} onBlur={() => { if (v.trim() !== value) onSave(v.trim()) }} />{help && <span className="mt-1 block text-sm text-dim">{help}</span>}</label>
}

function NewUserDialog({ onClose, onSaved }: { onClose: () => void; onSaved: () => void }) {
  const [username, setUsername] = useState(''), [password, setPassword] = useState(''), [admin, setAdmin] = useState(false), [error, setError] = useState<string | null>(null)
  const save = async () => { try { await api.post('api/admin/accounts', { username, password, role: admin ? 'admin' : 'user' }); onSaved(); onClose() } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) } }
  return (
    <Modal title={t('Nouveau compte local')} onClose={onClose} footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" onClick={() => void save()}>{t('Créer')}</button></>}>
      <div className="space-y-4">
        <div><label className="label" htmlFor="nu-name">{t('Nom d\'utilisateur')}</label><input id="nu-name" className="input" value={username} onChange={e => setUsername(e.target.value)} /></div>
        <div><label className="label" htmlFor="nu-pass">{t('Mot de passe')}</label><input id="nu-pass" className="input" type="password" autoComplete="new-password" value={password} onChange={e => setPassword(e.target.value)} /></div>
        <Toggle checked={admin} onChange={setAdmin} label={t('Administrateur')} />
        {error && <p className="text-sm text-red-400">{error}</p>}
      </div>
    </Modal>
  )
}

interface Invite { id: number; note: string | null; rights: number; maxAge: number | null; uses: number; maxUses: number; expiresAt: string; by: string; over: boolean }
/** Links that let somebody make their own account, with what they may do chosen beforehand. */
function Invites({ libs, open, onClose, flash }: { libs: AdminLibrary[]; open: boolean; onClose: () => void; flash: (s: string, tone?: 'ok' | 'error') => void }) {
  const qc = useQueryClient(), { data } = useQuery({ queryKey: ['admin', 'invites'], queryFn: () => api.get<Invite[]>('api/admin/invites') })
  const [note, setNote] = useState(''), [rights, setRights] = useState(3), [access, setAccess] = useState<Record<string, boolean>>({}), [age, setAge] = useState<number | null>(null), [uses, setUses] = useState(1), [days, setDays] = useState(7), [link, setLink] = useState<string | null>(null)
  const make = async () => { try { const r = await api.post<{ link: string }>('api/admin/invites', { note, rights, access, maxAge: age, maxUses: uses, days }); setLink(r.link); void qc.invalidateQueries({ queryKey: ['admin', 'invites'] }) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } }
  const close = () => { setLink(null); setNote(''); onClose() }
  const drop = async (i: Invite) => { await api.del(`api/admin/invites/${i.id}`); void qc.invalidateQueries({ queryKey: ['admin', 'invites'] }) }
  return <>
    {(data?.length ?? 0) > 0 && <Card id="invites" title={t('Invitations')}>
      <ul className="divide-y divide-line">{data!.map(i => (
        <li key={i.id} className={`flex items-center gap-3 py-2.5 ${i.over ? 'opacity-60' : ''}`}><Link2 size={18} className="shrink-0 text-accent" />
          <div className="min-w-0 flex-1"><b className="font-semibold">{i.note ?? t('Sans nom')}</b><p className="text-sm text-dim">{i.uses >= i.maxUses ? t('Utilisée') : i.over ? t('Trop tard') : t('Jusqu\'au {date}', { date: new Date(i.expiresAt).toLocaleDateString(locale(), { day: 'numeric', month: 'long' }) })}{i.maxUses > 1 && `, ${i.uses}/${i.maxUses}`}</p></div>
          <button className="btn btn-icon h-9 w-9 hover:bg-fg/10" title={t('Retirer')} aria-label={t('Retirer')} onClick={() => void drop(i)}><Trash2 size={16} /></button></li>))}</ul></Card>}
    {open && <Modal title={t('Inviter quelqu\'un')} onClose={close} footer={link ? <button className="btn btn-primary" onClick={close}>{t('Terminé')}</button> : <><button className="btn btn-ghost" onClick={close}>{t('Annuler')}</button><button className="btn btn-primary" onClick={() => void make()}><Link2 size={16} />{t('Créer le lien')}</button></>}>
      {link ? <Once text={link} help={t('Envoyez ce lien à la personne : elle choisit son nom et son mot de passe. Il ne sera plus affiché.')} flash={flash} /> : (
        <div className="space-y-5">
          <label className="block"><span className="label">{t('Pour qui (vous seul le voyez)')}</span><input className="input" autoFocus value={note} onChange={e => setNote(e.target.value)} placeholder={t('Léa')} /></label>
          <Part name={t('Ce qu\'il peut faire')}><Rights value={rights} onChange={setRights} /></Part>
          <Part name={t('Bibliothèques')}><Doors libs={libs} access={access} adult={false} onChange={(id, v) => setAccess(a => { const next = { ...a }; if (v === null) delete next[id]; else next[id] = v; return next })} /></Part>
          <Part name={t('Âge')}><Ages value={age} onChange={setAge} /></Part>
          <div className="grid gap-4 sm:grid-cols-2">
            <label className="block"><span className="label">{t('Combien de personnes')}</span><input className="input" type="number" min={1} max={50} value={uses} onChange={e => setUses(Number(e.target.value))} /></label>
            <label className="block"><span className="label">{t('Valable (jours)')}</span><input className="input" type="number" min={1} max={90} value={days} onChange={e => setDays(Number(e.target.value))} /></label>
          </div>
        </div>)}
    </Modal>}
  </>
}

/** Something shown a single time: to be copied now. */
function Once({ text, help, flash }: { text: string; help: string; flash: (s: string) => void }) {
  return <><p className="mb-3 text-sm text-dim">{help}</p><div className="flex items-center gap-2 rounded-lg bg-well p-3"><code className="flex-1 break-all text-sm">{text}</code><button className="btn btn-ghost btn-icon h-9 w-9 shrink-0" title={t('Copier')} aria-label={t('Copier')} onClick={() => { void navigator.clipboard?.writeText(text); flash(t('Copié.')) }}><Copy size={16} /></button></div></>
}

interface KeyRow { id: number; name: string; prefix: string; owner: string | null; createdAt: string; lastUsedAt: string | null; readOnly: boolean; libraries: string | null; expiresAt: string | null }
export function AdminApiKeys() {
  const qc = useQueryClient(), { flash, node } = useFlash(), again = () => void qc.invalidateQueries({ queryKey: ['admin', 'apikeys'] })
  const keys = useQuery({ queryKey: ['admin', 'apikeys'], queryFn: () => api.get<KeyRow[]>('api/admin/apikeys') }), libs = useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') })
  const [name, setName] = useState(''), [way, setWay] = useState<'look' | 'full'>('look'), [only, setOnly] = useState<number[]>([]), [days, setDays] = useState(0), [made, setMade] = useState<{ name: string; key: string } | null>(null), [gone, setGone] = useState<KeyRow | null>(null)
  const create = async () => { try { setMade(await api.post('api/admin/apikeys', { name, readOnly: way === 'look', libraries: only, days: days || null })); setName(''); again() } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } }
  const base = new URL(document.baseURI)
  return (
    <Page title={t('Clés API')} subtitle={t('Pour les applications et les scripts : en-tête X-Api-Key, ou ?api_key= dans l\'adresse.')}>
      <Card title={t('Nouvelle clé')}>
        <div className="space-y-5">
          <input className="input max-w-md" placeholder={t('Nom de l\'application')} aria-label={t('Nom de l\'application')} value={name} onChange={e => setName(e.target.value)} />
          <Part name={t('Ce qu\'elle peut faire')} help={way === 'look' ? t('Elle voit et lit les livres, et ne change rien.') : only.length ? t('Tout ce que vous faites avec ces livres, sans l\'administration.') : t('Tout ce que vous pouvez faire, administration comprise.')}>
            <div className="segments" role="tablist"><button role="tab" aria-selected={way === 'look'} onClick={() => setWay('look')}><Eye size={16} />{t('Regarder seulement')}</button><button role="tab" aria-selected={way === 'full'} onClick={() => setWay('full')}><KeyRound size={16} />{t('Comme moi')}</button></div></Part>
          <Part name={t('Bibliothèques')}><div className="flex flex-wrap gap-2"><button className={`chip h-9 px-3 ${only.length ? '' : 'chip-accent'}`} aria-pressed={!only.length} onClick={() => setOnly([])}>{t('Toutes')}</button>{libs.data?.map(l => <button key={l.id} className={`chip h-9 px-3 ${only.includes(l.id) ? 'chip-accent' : ''}`} aria-pressed={only.includes(l.id)} onClick={() => setOnly(o => o.includes(l.id) ? o.filter(x => x !== l.id) : [...o, l.id])}>{l.name}</button>)}</div></Part>
          <Part name={t('Durée')}><div className="flex flex-wrap gap-2">{[[0, t('Sans fin')], [30, t('1 mois')], [90, t('3 mois')], [365, t('1 an')]].map(([d, n]) => <button key={d} className={`chip h-9 px-3 ${days === d ? 'chip-accent' : ''}`} aria-pressed={days === d} onClick={() => setDays(d as number)}>{n}</button>)}</div></Part>
          <button className="btn btn-primary" disabled={!name.trim()} onClick={() => void create()}><Plus size={16} />{t('Créer')}</button>
        </div>
        <p className="mt-5 break-all font-mono text-xs text-dim">curl -H "X-Api-Key: …" {base.origin}{base.pathname}api/libraries</p>
      </Card>
      {keys.isLoading ? <Spinner /> : (keys.data?.length ?? 0) === 0 ? <p className="py-8 text-center text-dim">{t('Aucune clé.')}</p> : <Card><ul className="divide-y divide-line">{keys.data!.map(k => (
        <li key={k.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 py-3 first:pt-0 last:pb-0"><KeyRound size={18} className="text-accent" />
          <div className="min-w-0 flex-1"><b className="font-semibold">{k.name}</b><p className="text-sm text-dim"><span className="font-mono">{k.prefix}…</span>, {k.owner}, {t('utilisée {when}', { when: ago(k.lastUsedAt) })}</p></div>
          <span className="chip">{k.readOnly ? t('Regarder seulement') : k.libraries ? t('Sans administration') : t('Comme moi')}</span>{k.libraries && <span className="chip">{tn('{n} bibliothèque', '{n} bibliothèques', k.libraries.split(',').length)}</span>}{k.expiresAt && <span className="chip">{new Date(k.expiresAt) < new Date() ? t('Expirée') : t('Jusqu\'au {date}', { date: new Date(k.expiresAt).toLocaleDateString(locale(), { day: 'numeric', month: 'long' }) })}</span>}
          <button className="btn btn-ghost h-9 px-3.5 text-sm" onClick={() => setGone(k)}>{t('Révoquer')}</button></li>))}</ul></Card>}
      {made && <Modal title={t('Clé créée : {name}', { name: made.name })} onClose={() => setMade(null)} footer={<button className="btn btn-primary" onClick={() => setMade(null)}>{t('Terminé')}</button>}><Once text={made.key} help={t('Copiez-la maintenant : elle ne sera plus affichée.')} flash={flash} /></Modal>}
      {gone && <Confirm title={t('Révoquer {name} ?', { name: gone.name })} text={t('Les applications qui utilisent cette clé n\'auront plus accès.')} yes={t('Révoquer')} onYes={() => { const k = gone; setGone(null); void api.del(`api/admin/apikeys/${k.id}`).then(() => { again(); flash(t('Clé révoquée.')) }) }} onClose={() => setGone(null)} />}
      {node}
    </Page>
  )
}

/** Under the settings of the mail: does it work? */
export function MailTry({ flash }: { flash: (s: string, tone?: 'ok' | 'error') => void }) {
  const [to, setTo] = useState(''), [busy, setBusy] = useState(false)
  const send = async () => { setBusy(true); try { await api.post('api/admin/mail/try', { email: to, language: getLang() }); flash(t('Envoyé. Regardez vos courriels.')) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } finally { setBusy(false) } }
  return <form className="mt-5 flex flex-wrap gap-2 border-t border-line pt-5" onSubmit={e => { e.preventDefault(); void send() }}><input className="input max-w-xs flex-1" type="email" required placeholder="nom@exemple.com" aria-label={t('Courriel')} value={to} onChange={e => setTo(e.target.value)} /><button className="btn btn-ghost" disabled={busy || !to}><Mail size={16} />{t('Envoyer un essai')}</button></form>
}
