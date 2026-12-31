import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useNavigate } from '@tanstack/react-router'
import { BookOpen, Headphones, Languages, Link2Off, ListFilter, MapPinCheckInside, Sparkles } from 'lucide-react'
import { useDeferredValue, useState } from 'react'
import { api, ApiError, isSquare, type ItemDetail, type LibraryKind, type SeriesDetail, type WayToHave as Way, type WaysInfo } from '../api'
import { t } from '../i18n'
import { playItem, useNow } from '../player/Player'
import { savePref } from '../userPrefs'
import { languageName } from './About'
import { Img } from './Img'
import { Modal, Spinner } from './Modal'
import { countBooks } from './Shelf'

/** A language in its own words: who looks for theirs finds it at once. */
export function ownName(code: string) {
  try { const n = new Intl.DisplayNames([code], { type: 'language' }).of(code) ?? code; return n.charAt(0).toLocaleUpperCase(code) + n.slice(1) } catch { return code }
}
/** Which page to open for this family the next time, on every device. */
const keep = (family: number | null, way: Way) => { if (family) savePref(`tongue:${family}`, way.seriesId) }

/** To read or to listen to, and in which language: one page, all the ways to have the book. */
function Switch({ ways, on, onPick, small }: { ways: WaysInfo; on: (w: Way) => boolean; onPick: (w: Way) => void; small?: boolean }) {
  const groups: [string, typeof BookOpen, Way[]][] = [[t('Lire'), BookOpen, ways.list.filter(w => w.kind !== 'audiobook')], [t('Écouter'), Headphones, ways.list.filter(w => w.kind === 'audiobook')]]
  return (
    <div className={`ways ${small ? 'ways-small' : ''}`} role="group" aria-label={t('Langues et formes')}>
      {groups.filter(g => g[2].length > 0).map(([name, Icon, list]) => (
        <div key={name} className="ways-group">
          <span className="ways-what" title={name}><Icon size={17} aria-hidden />{groups.every(g => g[2].length > 0) && <span>{name}</span>}</span>
          {list.map((w, n) => {
            // Two recordings in the same language: who reads tells them apart.
            const twin = list.some((o, k) => k !== n && o.language === w.language), label = w.language ? ownName(w.language) : name
            return (
              <button key={`${w.id}-${w.language}`} aria-pressed={on(w)} onClick={() => onPick(w)} lang={w.language ?? undefined} title={[w.name, w.narrators, w.count > 1 ? countBooks(w.count, w.kind) : null, w.finished ? t('Terminé') : w.percent > 0 ? `${Math.max(1, Math.round(w.percent * 100))} %` : null].filter(Boolean).join(', ')}>
                {label}{twin && w.narrators && <small>{w.narrators.split(',')[0]}</small>}
                {w.percent > 0 && <i style={{ width: `${(w.finished ? 1 : w.percent) * 100}%` }} />}
              </button>
            )
          })}
        </div>
      ))}
    </div>
  )
}

export function SeriesWays({ s, tongue, onTongue }: { s: SeriesDetail; tongue: string | null; onTongue: (l: string) => void }) {
  const navigate = useNavigate()
  if (!s.ways) return null
  const several = s.ways.list.filter(w => w.seriesId === s.id).length > 1
  const pick = (w: Way) => {
    keep(s.ways!.family, w)
    if (w.language && s.ways!.list.filter(o => o.seriesId === w.seriesId).length > 1) { savePref(`tongue:s${w.seriesId}`, w.language); if (w.seriesId === s.id) return onTongue(w.language) }
    if (w.seriesId !== s.id) void navigate({ to: '/series/$id', params: { id: String(w.seriesId) }, replace: true })
  }
  return <Switch ways={s.ways} on={w => w.seriesId === s.id && (!several || w.language === (tongue ?? s.language))} onPick={pick} />
}

export function ItemWays({ d }: { d: ItemDetail }) {
  const navigate = useNavigate(), qc = useQueryClient(), player = useNow()
  if (!d.ways) return null
  const mine = d.card.progress, begun = !!mine && (mine.finished || mine.percent > .002)
  // The place they had in the other one, the last that was opened.
  const other = begun ? undefined : [...d.ways.list].filter(w => w.id !== d.card.id && !w.finished && w.percent > .005 && w.openedAt).sort((a, b) => (b.openedAt! > a.openedAt! ? 1 : -1))[0]
  const go = async () => {
    const audio = d.card.format === 'audio', percent = other!.percent
    await api.put(`api/items/${d.card.id}/progress`, { percent, ...(audio ? { position: d.card.duration * percent } : { page: Math.min(Math.max(0, d.card.pageCount - 1), Math.floor(d.card.pageCount * percent)) }) })
    keep(d.ways!.family, d.ways!.list.find(w => w.id === d.card.id)!)
    void qc.invalidateQueries({ queryKey: ['item', d.card.id] })
    if (audio) void playItem(player, d.card.id); else void navigate({ to: '/read/$id', params: { id: String(d.card.id) } })
  }
  return (
    <div>
      <Switch ways={d.ways} on={w => w.id === d.card.id} onPick={w => { keep(d.ways!.family, w); if (w.id !== d.card.id) void navigate({ to: '/item/$id', params: { id: String(w.id) }, replace: true }) }} />
      {other && <p className="ways-place"><MapPinCheckInside size={16} aria-hidden /><span>{other.kind === 'audiobook'
        ? t('Vous en êtes à {n} % de l\'écoute ({language}).', { n: Math.round(other.percent * 100), language: other.language ? languageName(other.language)! : '?' })
        : t('Vous en êtes à {n} % de la lecture ({language}).', { n: Math.round(other.percent * 100), language: other.language ? languageName(other.language)! : '?' })}</span>
        <button onClick={() => void go()}>{t('Reprendre ici, vers le même endroit')}</button></p>}
    </div>
  )
}

interface Candidate { id: number; name: string; authors: string | null; cover: string | null; count: number; language: string | null; library: string; kind: LibraryKind; joined: boolean }

/** An administrator says which pages are the same series, in another language or to listen to; or that they are not. */
export function FamilyDialog({ s, onClose, onDone }: { s: SeriesDetail; onClose: () => void; onDone: (said: string) => void }) {
  const [text, setText] = useState(''), q = useDeferredValue(text.trim()), [busy, setBusy] = useState(false), [error, setError] = useState<string | null>(null), qc = useQueryClient()
  const list = useQuery({ queryKey: ['admin', 'family', s.id, q], queryFn: () => api.get<Candidate[]>(`api/admin/series/${s.id}/family/candidates?${new URLSearchParams(q ? { q } : {})}`) })
  const act = async (what: () => Promise<unknown>, said: string) => {
    setBusy(true); setError(null)
    try { await what(); void qc.invalidateQueries({ queryKey: ['admin', 'family'] }); onDone(said) } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')) } finally { setBusy(false) }
  }
  const joined = (list.data ?? []).filter(c => c.joined), others = (list.data ?? []).filter(c => !c.joined)
  const line = (c: Candidate) => (
    <div key={c.id} className="flex items-center gap-3 rounded-xl px-2 py-2">
      <span className={`shrink-0 overflow-hidden rounded ${isSquare(c.kind) ? 'h-12 w-12' : 'h-14 w-10'}`}><Img k={c.cover} width={200} className="h-full w-full" /></span>
      <span className="min-w-0 flex-1"><b className="block truncate font-semibold">{c.name}</b><span className="text-sm text-dim">{[c.language ? languageName(c.language) : t('Langue inconnue'), c.library, countBooks(c.count, c.kind)].join(', ')}</span></span>
      {c.joined ? <button className="btn btn-ghost shrink-0" disabled={busy} onClick={() => void act(() => api.del(`api/admin/series/${c.id}/family`), t('Cette page est de nouveau seule.'))}><Link2Off size={16} />{t('Séparer')}</button>
        : <button className="btn btn-ghost shrink-0" disabled={busy} onClick={() => void act(() => api.put(`api/admin/series/${s.id}/family`, { with: c.id }), t('Une seule page, avec le choix de la langue.'))}><Languages size={16} />{t('Réunir')}</button>}
    </div>
  )
  return (
    <Modal title={t('Les autres langues de « {name} »', { name: s.name })} onClose={onClose}
      head={<div className="find"><ListFilter size={16} /><input className="input" autoFocus value={text} onChange={e => setText(e.target.value)} placeholder={t('Une série, un auteur…')} aria-label={t('Une série, un auteur…')} /></div>}
      footer={<><button className="btn btn-ghost" disabled={busy} title={t('Le serveur reconnaît les langues par les titres, les sources et les dossiers « (FR) », « (EN) ».')} onClick={() => void act(() => api.post(`api/admin/series/${s.id}/family/auto`), t('Le serveur a cherché de nouveau.'))}><Sparkles size={16} />{t('Laisser le serveur trouver')}</button><button className="btn btn-primary" onClick={onClose}>{t('Fermer')}</button></>}>
      <p className="mb-4 text-sm text-dim">{t('Les pages réunies n\'en font qu\'une dans les bibliothèques. On y choisit de lire ou d\'écouter, et dans quelle langue. Chacune garde ses fichiers, sa fiche et la place de chaque personne.')}</p>
      {list.isLoading ? <Spinner /> : <>
        {joined.length > 0 && <div className="mb-3 rounded-2xl bg-fg/5 p-1.5">{joined.map(line)}</div>}
        {others.length === 0 ? <p className="py-6 text-center text-dim">{q ? t('Aucun résultat.') : t('Rien qui ressemble à cette série. Cherchez son titre dans l\'autre langue.')}</p> : <div className="grid gap-1">{others.map(line)}</div>}
      </>}
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}
