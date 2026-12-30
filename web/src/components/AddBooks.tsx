import { useQueryClient } from '@tanstack/react-query'
import { BookPlus, Check, FolderUp, TriangleAlert, Upload } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { useMay } from '../auth'
import { t, tn } from '../i18n'
import { weigh } from '../size'
import { Modal } from './Modal'

interface One { name: string; file: File; sent: number; state: 'wait' | 'send' | 'done' | 'error'; error?: string }
const BOOK = /\.(epub|kepub|pdf|cbz|cbr|cb7|zip|rar|7z|mobi|azw3?|prc|fb2|fbz|txt|djvu?|mp3|m4a|m4b|mp4|aac|flac|ogg|oga|opus|wma|jpe?g|png|webp|opf|json|nfo|cue|xml)$/i

/** What was dropped, folders included: the names keep their folder, a recording in thirty files is one thing. */
async function gather(items: DataTransferItemList): Promise<{ name: string; file: File }[]> {
  const out: { name: string; file: File }[] = []
  const walk = async (e: FileSystemEntry, path: string): Promise<void> => {
    if (out.length > 3000) return
    if (e.isFile) { const file = await new Promise<File>((ok, no) => (e as FileSystemFileEntry).file(ok, no)); out.push({ name: path + e.name, file }); return }
    const r = (e as FileSystemDirectoryEntry).createReader()
    for (;;) { const some = await new Promise<FileSystemEntry[]>((ok, no) => r.readEntries(ok, no)); if (!some.length) break; for (const x of some) await walk(x, `${path}${e.name}/`) }
  }
  const roots = [...items].map(i => i.webkitGetAsEntry()).filter((x): x is FileSystemEntry => !!x)
  for (const e of roots) await walk(e, '').catch(() => {})
  return out
}

/** Books are dropped or chosen here, and go to the quay one after the other, with how far they are. */
export function AddBooks({ onDone, big, first }: { onDone?: () => void; big?: boolean; first?: { name: string; file: File }[] }) {
  const qc = useQueryClient(), [all, setAll] = useState<One[]>([]), [over, setOver] = useState(false), [landed, setLanded] = useState(0), busy = useRef(false), files = useRef<HTMLInputElement>(null), folder = useRef<HTMLInputElement>(null)
  const change = (i: number, c: Partial<One>) => setAll(a => a.map((x, k) => k === i ? { ...x, ...c } : x))
  const send = async (some: { name: string; file: File }[]) => {
    const good = some.filter(x => BOOK.test(x.name) && !/(^|\/)\._/.test(x.name)); if (!good.length || busy.current) return
    busy.current = true; const batch = Date.now().toString(36) + Math.floor(Math.random() * 1e9).toString(36), from = 0; setLanded(0); setAll(good.map(x => ({ ...x, sent: 0, state: 'wait' })))
    for (let i = from; i < good.length; i++) {
      change(i, { state: 'send' })
      const error = await new Promise<string | null>(done => {
        const x = new XMLHttpRequest(); x.open('PUT', `api/quay/file?batch=${batch}&name=${encodeURIComponent(good[i].name)}`); x.upload.onprogress = e => change(i, { sent: e.loaded })
        x.onload = () => { if (x.status < 300) return done(null); try { done((JSON.parse(x.responseText) as { error?: string }).error ?? t('Erreur')) } catch { done(x.status === 413 ? t('Ce fichier est trop gros pour le chemin jusqu\'au serveur.') : t('Erreur')) } }
        x.onerror = () => done(t('Erreur réseau')); x.send(good[i].file)
      })
      change(i, error ? { state: 'error', error: t(error) } : { state: 'done', sent: good[i].file.size })
    }
    try { const r = await (await fetch(`api/quay/land?batch=${batch}`, { method: 'POST' })).json() as { ids: number[] }; setLanded(r.ids.length) } catch { /* said by the lines */ }
    busy.current = false; void qc.invalidateQueries({ queryKey: ['quay'] }); onDone?.()
  }
  const started = useRef(false)
  useEffect(() => { if (first?.length && !started.current) { started.current = true; void send(first) } /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [])
  const total = all.reduce((a, x) => a + x.file.size, 0), sent = all.reduce((a, x) => a + (x.state === 'done' ? x.file.size : x.sent), 0), bad = all.filter(x => x.state === 'error'), going = all.some(x => x.state === 'wait' || x.state === 'send')
  const chosen = (e: React.ChangeEvent<HTMLInputElement>) => { void send([...(e.target.files ?? [])].map(f => ({ name: f.webkitRelativePath || f.name, file: f }))); e.target.value = '' }
  return (
    <div data-over={over} className={`dropzone ${big ? 'py-9' : 'py-7'}`} onDragOver={e => { e.preventDefault(); e.stopPropagation(); setOver(true) }} onDragLeave={() => setOver(false)} onDrop={e => { e.preventDefault(); e.stopPropagation(); setOver(false); void gather(e.dataTransfer.items).then(send) }}>
      {all.length === 0 ? <><Upload size={28} className="mx-auto mb-3 text-accent" /><p className="font-semibold">{t('Glissez des livres ou des dossiers ici')}</p><p className="mt-1 text-sm text-dim">{t('EPUB, PDF, Kindle, BD, livres audio… Un dossier reste ensemble.')}</p></> : (
        <div className="mx-auto max-w-lg text-start"><div className="mb-2 flex justify-between gap-4 text-sm"><b>{going ? tn('Envoi de {n} fichier', 'Envoi de {n} fichiers', all.length) : bad.length === all.length ? t('Rien n\'est arrivé') : landed ? tn('{n} livre attend sur le quai', '{n} livres attendent sur le quai', landed) : t('Arrivé')}</b><span className="tabular-nums text-dim">{weigh(sent)} / {weigh(total)}</span></div>
          <div className="h-2 overflow-hidden rounded-full bg-fg/10"><div className="h-full rounded-full bg-accent transition-[width]" style={{ width: `${total ? Math.min(100, sent / total * 100) : 0}%` }} /></div>
          {!going && bad.length === 0 && <p className="mt-2 flex items-center gap-2 text-sm text-dim"><Check size={16} className="text-accent" />{t('Un administrateur les rangera à leur place.')}</p>}
          {bad.slice(0, 6).map(x => <p key={x.name} className="mt-2 flex items-start gap-2 text-sm"><TriangleAlert size={16} className="mt-0.5 shrink-0 text-amber-500" /><span className="[overflow-wrap:anywhere]">{x.name} : {x.error}</span></p>)}</div>)}
      {!going && <div className="mt-4 flex flex-wrap justify-center gap-2"><button className="btn btn-ghost" onClick={() => files.current!.click()}><BookPlus size={17} />{t('Choisir des fichiers')}</button><button className="btn btn-ghost max-sm:hidden" onClick={() => folder.current!.click()}><FolderUp size={17} />{t('Un dossier')}</button></div>}
      <input ref={files} type="file" multiple hidden onChange={chosen} /><input ref={folder} type="file" multiple hidden {...{ webkitdirectory: '' }} onChange={chosen} />
    </div>
  )
}

/** Files dropped anywhere on a page: the same window opens with them. */
export function DropAnywhere() {
  const may = useMay()('add'), [some, setSome] = useState<{ name: string; file: File }[] | null>(null), [over, setOver] = useState(false), depth = useRef(0)
  useEffect(() => {
    if (!may) return
    const files = (e: DragEvent) => [...(e.dataTransfer?.types ?? [])].includes('Files') && !document.querySelector('[data-modal]')
    const enter = (e: DragEvent) => { if (files(e)) { depth.current++; setOver(true) } }, leave = (e: DragEvent) => { if (files(e) && --depth.current <= 0) { depth.current = 0; setOver(false) } }
    const move = (e: DragEvent) => { if (files(e)) e.preventDefault() }, drop = (e: DragEvent) => { depth.current = 0; setOver(false); if (!files(e) || e.defaultPrevented) return; e.preventDefault(); void gather(e.dataTransfer!.items).then(x => { if (x.length) setSome(x) }) }
    window.addEventListener('dragenter', enter); window.addEventListener('dragleave', leave); window.addEventListener('dragover', move); window.addEventListener('drop', drop)
    return () => { window.removeEventListener('dragenter', enter); window.removeEventListener('dragleave', leave); window.removeEventListener('dragover', move); window.removeEventListener('drop', drop) }
  }, [may])
  const [open, setOpen] = useState(false)
  useEffect(() => { const on = () => setOpen(true); window.addEventListener('ath:add-books', on); return () => window.removeEventListener('ath:add-books', on) }, [])
  return <>{over && <div className="drop-veil" aria-hidden><p><Upload size={30} />{t('Déposez-les : ils iront sur le quai')}</p></div>}
    {(some || open) && <Modal title={t('Ajouter des livres')} onClose={() => { setSome(null); setOpen(false) }}><AddBooks key={some ? 'dropped' : 'chosen'} first={some ?? undefined} /></Modal>}</>
}
