import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Check, Copy, Download } from 'lucide-react'
import { useState } from 'react'
import { api, ApiError } from '../api'
import { t } from '../i18n'

interface Apps { on: boolean; name: string; koreader: boolean }

/** Where to point the reading apps that are not ours. */
export function OtherApps() {
  const qc = useQueryClient()
  const apps = useQuery({ queryKey: ['me', 'apps'], queryFn: () => api.get<Apps>('api/me/apps') }).data
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  if (!apps) return null
  if (!apps.on) return <p className="text-sm text-dim">{t('L\'administrateur a fermé cet accès.')}</p>
  const server = document.baseURI.replace(/\/$/, '')
  const enable = async () => {
    try { await api.post('api/me/apps/koreader', { password }); setPassword(''); setError(null); await qc.invalidateQueries({ queryKey: ['me', 'apps'] }) }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) }
  }
  return (
    <>
      <p className="mb-5 max-w-[60ch] text-[.95rem] text-dim">{t('Vos livres s\'ouvrent aussi dans d\'autres applications. Connectez-vous-y avec votre nom ({name}) et votre mot de passe d\'ici.', { name: apps.name })}</p>
      <div className="space-y-5">
        <Where title={t('Mihon, pour les mangas et les BD')} address={server}
          how={t('Installez l\'extension « Komga », ouvrez ses réglages et donnez cette adresse. Vos chapitres lus reviennent ici.')} />
        <Where title={t('Moon+ Reader, Librera, KOReader, Panels et les autres lecteurs OPDS')} address={`${server}/opds`}
          how={t('Ajoutez un catalogue OPDS avec cette adresse, pour parcourir la bibliothèque et télécharger les livres.')} />
        <Where title={t('KOReader, avec notre plugin')} address={`${server}/koreader`}
          how={t('Vos étagères et vos livres sur la liseuse, et dans les deux sens : la page, les passages et les notes, le temps de lecture et les étoiles. Décompressez le plugin dans le dossier « plugins » de KOReader, redémarrez-le, puis ouvrez Outils, Athenaeum.')} note={t('Sans le plugin, seulement la page : Outils, Synchronisation de la progression, Serveur personnalisé, avec cette adresse.')}>
          <a className="btn btn-ghost mt-3" href="api/me/apps/koreader/plugin" download><Download size={16} />{t('Télécharger le plugin')}</a>
          {!apps.koreader && (
            <form className="mt-3" onSubmit={e => { e.preventDefault(); void enable() }}>
              <label className="label" htmlFor="ko">{t('Tapez votre mot de passe une fois pour ouvrir cet accès')}</label>
              <div className="flex max-w-md gap-2"><input id="ko" className="input" type="password" autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} /><button className="btn btn-primary shrink-0" disabled={!password}>{t('Ouvrir')}</button></div>
              {error && <p className="mt-2 text-sm text-red-400" role="alert">{t(error)}</p>}
            </form>
          )}
        </Where>
      </div>
    </>
  )
}

function Where({ title, how, note, address, children }: { title: string; how: string; note?: string; address: string; children?: React.ReactNode }) {
  const [copied, setCopied] = useState(false)
  const copy = async () => {
    try { await navigator.clipboard.writeText(address) }
    catch { // Not allowed on a plain http address.
      const a = document.createElement('textarea'); a.value = address; document.body.append(a); a.select(); document.execCommand('copy'); a.remove()
    }
    setCopied(true); setTimeout(() => setCopied(false), 2000)
  }
  return (
    <div className="border-t border-line-dark pt-5 first:border-0 first:pt-0">
      <h3 className="font-semibold">{title}</h3>
      <p className="mt-1 max-w-[62ch] text-sm text-dim">{how}</p>
      <div className="mt-3 flex max-w-md items-center gap-2">
        <code dir="ltr" className="min-w-0 flex-1 select-all truncate rounded-lg bg-[var(--well)] px-3 py-2 text-sm">{address}</code>
        <button type="button" className="btn btn-ghost shrink-0 px-3" onClick={() => void copy()} aria-label={t('Copier l\'adresse')} title={t('Copier l\'adresse')}>{copied ? <Check size={17} /> : <Copy size={17} />}</button>
      </div>
      {note && <p className="mt-2 max-w-[62ch] text-xs text-dim">{note}</p>}
      {children}
    </div>
  )
}
