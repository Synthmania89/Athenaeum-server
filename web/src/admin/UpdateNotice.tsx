import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Copy, Download, RefreshCw, Sparkles } from 'lucide-react'
import { useState } from 'react'
import { api, ApiError } from '../api'
import { t, tm } from '../i18n'

export interface ServerUpdate { current: string; latest: string | null; newer: boolean; url: string | null; notes: string | null; publishedAt: string | null; fileName: string | null; fileUrl: string | null; fileSize: number; command: string | null; checkedAt: string; error: string | null }
const KEY = ['admin', 'system', 'update']
const useServerUpdate = () => useQuery({ queryKey: KEY, queryFn: () => api.get<ServerUpdate | null>('api/admin/system/update'), staleTime: 600_000 })

/** The notes of a release, from the changelog: headings, lists, bold and links, which is all it has. */
function Notes({ text }: { text: string }) {
  const inline = (s: string) => s.split(/(\*\*[^*]+\*\*|\[[^\]]+\]\([^)]+\)|`[^`]+`)/).map((p, i) => {
    const link = /^\[([^\]]+)\]\((https?:[^)]+)\)$/.exec(p)
    return link ? <a key={i} href={link[2]} target="_blank" rel="noreferrer" className="text-accent underline-offset-2 hover:underline">{link[1]}</a> : p.startsWith('**') ? <b key={i}>{p.slice(2, -2)}</b> : p.startsWith('`') ? <code key={i}>{p.slice(1, -1)}</code> : p
  })
  // A line that goes on, indented under its bullet, belongs to it.
  const lines = text.replace(/\r/g, '').replace(/\n {2,}(?=\S)/g, ' ').split('\n').filter(l => l.trim())
  return <div className="space-y-1.5">{lines.map((l, i) => (l.startsWith('- ') ? <p key={i} className="relative ps-4 before:absolute before:start-0 before:content-['•']">{inline(l.slice(2))}</p> : <p key={i} className="pt-1.5">{inline(l.replace(/^#+ /, ''))}</p>))}</div>
}

/** Top of the dashboard: a newer Athenaeum Server is out. */
export function UpdateNotice() {
  const u = useServerUpdate().data
  const [open, setOpen] = useState(false)
  const [copied, setCopied] = useState(false)
  if (!u?.newer) return null
  return (
    <section className="mb-5 rounded-[1.1rem] border border-accent bg-accent-soft p-5 sm:p-6">
      <div className="flex flex-wrap items-center gap-x-4 gap-y-3">
        <Sparkles size={22} className="text-accent" />
        <div className="min-w-0 flex-1">
          <h2 className="sect-title">{t('Athenaeum Server {v} est sorti', { v: u.latest ?? '' })}</h2>
          <p className="text-sm text-dim">{t('Ce serveur est en version {v}.', { v: u.current })} {u.fileName ? t('Téléchargez le fichier et lancez-le sur le serveur : les bibliothèques, les comptes et les réglages restent.') : u.command ? t('À taper dans le dossier de compose.yaml :') : ''}</p>
        </div>
        <div className="flex flex-wrap gap-2">
          {u.notes && <button className="btn btn-ghost" aria-expanded={open} onClick={() => setOpen(v => !v)}>{t('Nouveautés')}</button>}
          {u.fileUrl ? <a className="btn btn-primary" href={u.fileUrl} title={u.fileName ?? ''}><Download size={16} />{t('Télécharger')} ({Math.round(u.fileSize / 1048576)} {t('Mo')})</a>
            : u.url && <a className="btn btn-primary" href={u.url} target="_blank" rel="noreferrer">{t('Voir la page')}</a>}
        </div>
      </div>
      {u.command && <div className="mt-3 flex items-center gap-2"><code className="min-w-0 flex-1 overflow-x-auto whitespace-nowrap rounded-lg bg-well px-3 py-2 text-sm">{u.command}</code>
        <button className="btn btn-ghost btn-icon" title={t('Copier')} aria-label={t('Copier')} onClick={() => void navigator.clipboard?.writeText(u.command!).then(() => { setCopied(true); setTimeout(() => setCopied(false), 1500) })}><Copy size={16} className={copied ? 'text-accent' : ''} /></button></div>}
      {open && u.notes && <div className="mt-4 max-h-96 overflow-y-auto border-t border-line-dark pt-4 text-sm"><Notes text={u.notes} /></div>}
    </section>
  )
}

/** Next to the version in the Server card: up to date, or not known. */
export function VersionState() {
  const qc = useQueryClient()
  const q = useServerUpdate()
  const [busy, setBusy] = useState(false)
  const [failed, setFailed] = useState<string | null>(null)
  const check = async () => {
    setBusy(true); setFailed(null)
    try { qc.setQueryData(KEY, await api.get<ServerUpdate | null>('api/admin/system/update?refresh=true')) } catch (e) { setFailed(e instanceof ApiError ? e.message : t('Erreur')) } finally { setBusy(false) }
  }
  const u = q.data
  return (
    <span className="inline-flex flex-wrap items-center gap-x-2">
      <span className="text-dim">{failed ?? (u?.error ? tm(u.error) : u?.newer ? t('{v} est sorti', { v: u.latest ?? '' }) : u?.latest ? t('à jour') : '')}</span>
      <button className="inline-flex items-center gap-1 text-accent hover:underline" disabled={busy} onClick={() => void check()}><RefreshCw size={13} className={busy ? 'animate-spin' : ''} />{t('Vérifier')}</button>
    </span>
  )
}
