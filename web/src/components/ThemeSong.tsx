import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Pause, Play, Trash2, Undo2, Upload, Volume2, VolumeX } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, ApiError } from '../api'
import { t } from '../i18n'
import { leaveThemeSong, playThemeSong, setThemeSong, stopThemeSong, themeSongOn, themeSongPlaying } from '../themeSong'
import { base, type Target } from './MetaDialogs'
import { Modal, Spinner } from './Modal'

function useThemeState(url: string | null) {
  const [, draw] = useState(0)
  useEffect(() => { const on = () => draw(n => n + 1); window.addEventListener('ath:theme', on); return () => window.removeEventListener('ath:theme', on) }, [])
  return { on: themeSongOn(), playing: !!url && themeSongPlaying(url) }
}

/** The music of the page starts with it, and stops when the page is left or when a book is played. The button turns it off for good, or on. */
export function ThemeSong({ url }: { url: string | null }) {
  const { on, playing } = useThemeState(url)
  useEffect(() => {
    if (!url) return
    playThemeSong(url)
    return leaveThemeSong
  }, [url])
  if (!url) return null
  const label = on ? t('Couper la musique des pages') : t('Remettre la musique des pages')
  return (
    <button className="btn btn-ghost btn-icon" aria-pressed={!on} title={label} aria-label={label} onClick={() => { setThemeSong(!on); if (!on) playThemeSong(url, true) }}>
      {on ? <Volume2 size={18} className={playing ? 'text-accent' : undefined} /> : <VolumeX size={18} />}
    </button>
  )
}

/** For an administrator: another music, none, or the one of the folder again. */
export function ThemeDialog({ target, onClose, onSaved }: { target: Target; onClose: () => void; onSaved: (text: string) => void }) {
  const url = `${base(target)}/theme`
  const { data } = useQuery({ queryKey: ['admin', 'theme', url], queryFn: () => api.get<{ theme: string | null; sent: boolean; file: string | null; inFolder: string | null }>(url), staleTime: 0, gcTime: 0 })
  const qc = useQueryClient()
  const { playing } = useThemeState(data?.theme ?? null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const run = async (what: () => Promise<unknown>, text: string) => {
    setBusy(true); setError(null); stopThemeSong(150)
    try { await what(); void qc.invalidateQueries({ queryKey: ['admin', 'theme'] }); onSaved(text); onClose() } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  const send = (f: File) => { const form = new FormData(); form.append('file', f); void run(() => api.post(url, form), t('Thème musical ajouté.')) }
  const name = data?.file?.split(/[\\/]/).pop()
  return (
    <Modal title={t('Thème musical')} onClose={onClose}>
      {!data || busy ? <Spinner label={busy ? t('Envoi…') : undefined} /> : (
        <>
          <p className="text-dim">{t('Une musique jouée doucement quand quelqu\'un ouvre la page. Chacun peut la couper dans son profil.')}</p>
          {data.theme && (
            <div className="surface mt-5 flex items-center gap-3.5 p-3.5">
              <button className="btn btn-primary btn-icon shrink-0" onClick={() => (playing ? stopThemeSong(200) : playThemeSong(data.theme!, true))} aria-label={playing ? t('Pause') : t('Écouter')}>{playing ? <Pause size={18} /> : <Play size={18} />}</button>
              <span className="min-w-0 flex-1"><b className="block truncate font-semibold">{data.sent ? t('Musique envoyée ici') : name}</b><span className="block truncate text-sm text-dim">{data.sent ? t('Gardée par le serveur') : t('Trouvée dans le dossier')}</span></span>
              <button className="btn btn-ghost btn-icon shrink-0" onClick={() => void run(() => api.del(url), t('Thème musical retiré.'))} title={t('Retirer')} aria-label={t('Retirer')}><Trash2 size={17} /></button>
            </div>
          )}
          <div className="mt-5 flex flex-wrap gap-2">
            <label className={`btn cursor-pointer ${data.theme ? 'btn-ghost' : 'btn-primary'}`}><Upload size={17} />{data.theme ? t('Choisir une autre musique') : t('Choisir une musique')}
              <input type="file" accept="audio/*,.mp3,.ogg,.opus,.wav,.flac,.m4a" className="hidden" onChange={e => { const f = e.target.files?.[0]; if (f) send(f); e.target.value = '' }} /></label>
            {data.inFolder && data.inFolder !== data.file && <button className="btn btn-ghost" onClick={() => void run(() => api.del(`${url}?folder=true`), t('Thème musical ajouté.'))}><Undo2 size={17} />{t('Reprendre celle du dossier')}</button>}
          </div>
          <p className="mt-4 text-sm text-dim">{t('Un fichier theme.mp3, theme.ogg, theme.wav ou theme.flac dans le dossier du média est aussi trouvé au prochain scan.')}</p>
          {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
        </>
      )}
    </Modal>
  )
}
