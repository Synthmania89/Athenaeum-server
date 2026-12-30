import { useQueryClient } from '@tanstack/react-query'
import { BookmarkPlus, BookOpenCheck, Download, Pencil, SquareCheckBig, Trash2, Undo2, X } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, ApiError, type SeriesCard } from '../api'
import { useMay } from '../auth'
import { ext, useExt } from '../ext'
import { num, t, tn } from '../i18n'
import { usePicks } from '../picks'
import { weigh } from '../size'
import { DotsMenu } from './Menu'
import { Modal, Spinner, Toast } from './Modal'
import { Svg } from './ExtSlots'

/** What can be done with everything that was chosen in a list. */
export function PickBar({ items }: { items: SeriesCard[] }) {
  useExt()
  const p = usePicks(), may = useMay(), qc = useQueryClient(), [asked, setAsked] = useState<'edit' | 'delete' | null>(null), [toast, setToast] = useState<{ text: string; tone?: 'ok' | 'error' } | null>(null)
  const flash = (text: string, tone?: 'ok' | 'error') => { setToast({ text, tone }); window.setTimeout(() => setToast(null), 3000) }
  useEffect(() => () => p.end(), [p])
  useEffect(() => { const key = (e: KeyboardEvent) => { if (e.key === 'Escape' && p.on() && !document.querySelector('[role=dialog]')) p.end() }; window.addEventListener('keydown', key); return () => window.removeEventListener('keydown', key) }, [p])
  const note = toast && <Toast tone={toast.tone} text={toast.text} />
  if (!p.on()) return note
  const all = p.all(), ids = all.map(s => s.id), again = () => { void qc.invalidateQueries({ queryKey: ['series-list'] }); void qc.invalidateQueries({ queryKey: ['find'] }); void qc.invalidateQueries({ queryKey: ['home'] }) }
  const act = async (what: string, said: string) => { try { await api.post('api/find/act', { series: ids, do: what }); again(); p.end(); flash(said) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } }
  const mine = ext.chosen({ series: ids, items: all.map(s => s.itemId).filter((i): i is number => !!i), close: () => p.end() }), none = ids.length === 0
  return <>
    <div className="pick-bar" role="toolbar" aria-label={t('Ce qui est choisi')}>
      <b className="tabular-nums">{num(ids.length)}</b><button className="btn btn-ghost h-10" onClick={() => p.set(ids.length === items.length ? [] : items)}><SquareCheckBig size={16} />{ids.length === items.length && !none ? t('Aucun') : t('Tous')}</button>
      <button className="btn btn-ghost h-10" disabled={none} onClick={() => void act('read', t('Marqués comme lus.'))}><BookOpenCheck size={16} />{t('Lu')}</button>
      <button className="btn btn-ghost h-10" disabled={none} onClick={() => void act('want', t('Dans votre liste à lire.'))}><BookmarkPlus size={16} />{t('À lire')}</button>
      {mine.map((a, i) => <button key={i} className="btn btn-ghost h-10" disabled={none} title={a.title} onClick={() => a.run()}>{a.icon && <Svg html={a.icon} className="ath-header-icon" />}{a.label}</button>)}
      {may('edit') && <button className="btn btn-ghost h-10" disabled={none} onClick={() => setAsked('edit')}><Pencil size={16} />{t('Modifier')}</button>}
      <DotsMenu className="btn btn-icon h-10 w-10 hover:bg-fg/10" groups={[[{ label: t('Pas lu'), Icon: Undo2, run: () => void act('unread', t('Marqués comme pas lus.')) }, { label: t('Retirer de ma liste à lire'), Icon: X, run: () => void act('unwant', t('Retirés de votre liste.')) }, may('download') && !none ? { label: t('Télécharger en un zip'), Icon: Download, run: () => { location.href = new URL(`api/find/zip?series=${ids.slice(0, 500).join(',')}`, document.baseURI).href } } : null], [may('delete') && !none ? { label: t('Supprimer'), Icon: Trash2, danger: true, run: () => setAsked('delete') } : null]]} />
      <button className="btn btn-icon h-10 w-10 hover:bg-fg/10" title={t('Terminé')} aria-label={t('Terminé')} onClick={() => p.end()}><X size={18} /></button>
    </div>
    {asked === 'edit' && <EditMany all={all} onClose={() => setAsked(null)} onDone={n => { setAsked(null); again(); p.end(); flash(tn('{n} fiche changée.', '{n} fiches changées.', n)) }} />}
    {asked === 'delete' && <DeleteMany all={all} onClose={() => setAsked(null)} onDone={n => { setAsked(null); again(); p.end(); flash(tn('{n} fichier supprimé.', '{n} fichiers supprimés.', n)) }} />}
    {note}
  </>
}

const FIELDS: [string, string, string?][] = [['authors', 'Auteurs'], ['genres', 'Genres', 'Fantasy, Aventure'], ['tags', 'Mots-clés'], ['publisher', 'Éditeur'], ['language', 'Langue', 'fr'], ['ageRating', 'Âge conseillé', '12+']]
/** The same thing written on several entries. An empty line is left as it is on each. */
function EditMany({ all, onClose, onDone }: { all: SeriesCard[]; onClose: () => void; onDone: (n: number) => void }) {
  const [v, setV] = useState<Record<string, string>>({}), [add, setAdd] = useState(true), [at, setAt] = useState<number | null>(null), [error, setError] = useState<string | null>(null), said = Object.entries(v).filter(([, x]) => x.trim())
  const join = (now: string | null | undefined, more: string) => [...new Set([...(now ?? '').split(','), ...more.split(',')].map(x => x.trim()).filter(Boolean))].join(', ')
  const save = async () => {
    setError(null)
    try {
      for (let i = 0; i < all.length; i++) {
        setAt(i); const s = all[i], body = Object.fromEntries(said)
        if (add && (body.genres || body.tags)) { const d = await api.get<{ genres?: string | null; tags?: string | null }>(`api/series/${s.id}`); if (body.genres) body.genres = join(d.genres, body.genres); if (body.tags) body.tags = join(d.tags, body.tags) }
        await api.put(`api/admin/${s.itemId ? `items/${s.itemId}` : `series/${s.id}`}`, body)
      }
      onDone(all.length)
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setAt(null) }
  }
  return (
    <Modal title={tn('Modifier {n} fiche', 'Modifier {n} fiches', all.length)} onClose={onClose} footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" disabled={!said.length || at !== null} onClick={() => void save()}>{at !== null ? `${at + 1} / ${all.length}` : t('Enregistrer')}</button></>}>
      <p className="mb-4 text-sm text-dim">{t('Remplissez seulement ce qui doit changer. Le reste ne bouge pas.')}</p>
      <div className="space-y-4">{FIELDS.map(([k, name, hint]) => <label key={k} className="block"><span className="label">{t(name)}</span><input className="input" value={v[k] ?? ''} placeholder={hint} onChange={e => setV({ ...v, [k]: e.target.value })} /></label>)}</div>
      {(v.genres || v.tags) && <label className="mt-4 flex items-center gap-2.5 text-sm"><input type="checkbox" className="h-[1.1rem] w-[1.1rem] accent-[var(--accent)]" checked={add} onChange={e => setAdd(e.target.checked)} />{t('Ajouter à ce qui est déjà écrit')}</label>}
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}

interface Going { files: number; bytes: number; problem: string | null }
function DeleteMany({ all, onClose, onDone }: { all: SeriesCard[]; onClose: () => void; onDone: (n: number) => void }) {
  const [plan, setPlan] = useState<{ s: SeriesCard; to: string; f: Going }[] | null>(null), [sure, setSure] = useState(false), [at, setAt] = useState<number | null>(null), [error, setError] = useState<string | null>(null)
  useEffect(() => { let gone = false; void (async () => { const out = []; for (const s of all) { const to = s.itemId ? `items/${s.itemId}` : `series/${s.id}`; out.push({ s, to, f: await api.get<Going>(`api/admin/${to}/files`) }) } if (!gone) setPlan(out) })().catch(e => setError(e instanceof ApiError ? e.message : t('Erreur'))); return () => { gone = true } }, [all])
  const good = plan?.filter(x => !x.f.problem) ?? [], files = good.reduce((a, x) => a + x.f.files, 0)
  const run = async () => { let n = 0; try { for (let i = 0; i < good.length; i++) { setAt(i); const r = await api.del<{ deleted: number }>(`api/admin/${good[i].to}?expect=${good[i].f.files}`); n += r?.deleted ?? 0 } onDone(n) } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setAt(null) } }
  return (
    <Modal title={tn('Supprimer {n} titre ?', 'Supprimer {n} titres ?', all.length)} onClose={onClose} footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-danger" disabled={!sure || !good.length || at !== null} onClick={() => void run()}><Trash2 size={16} />{at !== null ? `${at + 1} / ${good.length}` : t('Supprimer')}</button></>}>
      {!plan ? error ? <p className="text-sm text-red-400">{error}</p> : <Spinner /> : <>
        <p>{tn('{n} fichier sera effacé du disque, pour {size}.', '{n} fichiers seront effacés du disque, pour {size}.', files, { size: weigh(good.reduce((a, x) => a + x.f.bytes, 0)) })} <b>{t('On ne peut pas revenir en arrière.')}</b></p>
        <ul className="my-4 max-h-56 divide-y divide-line overflow-y-auto rounded-xl bg-well px-4 text-sm">{plan.map(x => <li key={x.to} className="flex justify-between gap-4 py-2"><span className="truncate">{x.s.name}</span><span className="shrink-0 text-dim">{x.f.problem ? t(x.f.problem) : weigh(x.f.bytes)}</span></li>)}</ul>
        <label className="flex items-center gap-2.5 text-sm"><input type="checkbox" className="h-[1.1rem] w-[1.1rem] accent-[var(--accent)]" checked={sure} onChange={e => setSure(e.target.checked)} />{t('Oui, effacer ces fichiers')}</label>
        {error && <p className="mt-3 text-sm text-red-400">{error}</p>}</>}
    </Modal>
  )
}
