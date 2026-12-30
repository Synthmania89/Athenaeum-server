import { BookOpen, LoaderCircle, RotateCcw } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import type { Worker } from 'tesseract.js'
import { api } from '../api'
import { Camera } from '../components/Camera'
import { Modal } from '../components/Modal'
import { getLang, t } from '../i18n'

export interface PaperPlace { percent: number; pointer: string | null; page: number | null; said: string; sure: number }
const THREE: Record<string, string> = { fr: 'fra', en: 'eng', es: 'spa', it: 'ita', pt: 'por', de: 'deu', ru: 'rus', ja: 'jpn', ar: 'ara' }

/** Big enough to read, small enough for a phone, and in grey: what a photo has of colour is noise here. */
function ready(p: ImageBitmap) {
  const k = Math.min(1, 1900 / Math.max(p.width, p.height)), c = document.createElement('canvas'); c.width = Math.round(p.width * k); c.height = Math.round(p.height * k); const g = c.getContext('2d')!; g.filter = 'grayscale(1) contrast(1.25)'; g.drawImage(p, 0, 0, c.width, c.height); return c
}

/** The page of paper that is open on the table: its photo is read here, on this device, and the book opens at the same words. */
export default function Paper({ item, language, onGo, onClose }: { item: number; language: string | null; onGo: (p: PaperPlace) => void; onClose: () => void }) {
  const [part, setPart] = useState<number | null>(null), [found, setFound] = useState<PaperPlace | null>(null), [wrong, setWrong] = useState<string | null>(null), [typed, setTyped] = useState(''), worker = useRef<Worker | null>(null), off = useRef(false)
  useEffect(() => { off.current = false; return () => { off.current = true; void worker.current?.terminate() } }, [])
  const ask = async (text: string) => {
    setWrong(null); try { const p = await api.post<Partial<PaperPlace>>(`api/items/${item}/paper`, { text }); if (off.current) return; if (p?.percent == null) setWrong(t('Je ne retrouve pas ces mots dans ce livre. Une photo bien droite, ou une phrase entière, aide beaucoup.')); else setFound(p as PaperPlace) }
    catch { setWrong(t('Le serveur ne répond pas.')) } finally { setPart(null) }
  }
  const read = async (p: ImageBitmap) => {
    setPart(.02); setWrong(null)
    let fail: (e: unknown) => void = () => {}; const broken = new Promise<never>((_, no) => { fail = no }); broken.catch(() => {})
    try {
      if (!worker.current) {
        const [{ createWorker, OEM }, run, core] = await Promise.all([import('tesseract.js'), import('tesseract.js/dist/worker.min.js?url'), import('tesseract.js-core/tesseract-core-simd-lstm.wasm.js?url')])
        const at = (u: string) => new URL(u, document.baseURI).href, lang = THREE[(language ?? getLang()).slice(0, 2)] ?? 'eng'
        worker.current = await Promise.race([broken, createWorker(lang, OEM.LSTM_ONLY, { workerPath: at(run.default), corePath: at(core.default), langPath: at('api/letters').replace(/\/$/, ''), gzip: false, workerBlobURL: false, logger: m => { if (m.status === 'recognizing text' && !off.current) setPart(.1 + m.progress * .85) }, errorHandler: e => fail(e) })])
      }
      const { data } = await Promise.race([broken, worker.current.recognize(ready(p))]); if (off.current) return
      if ((data.text ?? '').replace(/\s/g, '').length < 12) { setPart(null); setWrong(t('Je n\'arrive pas à lire cette photo. Plus près, bien droite et avec de la lumière, elle ira mieux.')); return }
      await ask(data.text)
    } catch { if (!off.current) { setPart(null); setWrong(t('La lecture de photos n\'est pas arrivée jusqu\'ici. Tapez une phrase de la page : cela suffit.')) } }
  }
  return (
    <Modal title={t('Ma page de papier')} onClose={onClose}>
      {found ? (
        <div className="grid gap-4 py-2 text-center">
          <p className="text-dim">{found.page != null ? t('Page {n}, {p} % du livre', { n: found.page + 1, p: Math.round(found.percent * 100) }) : t('À {p} % du livre', { p: Math.round(found.percent * 100) })}</p>
          <blockquote className="mx-auto max-w-prose text-[1.05rem] leading-relaxed">« {found.said.trim()}… »</blockquote>
          <div className="flex justify-center gap-2"><button className="btn btn-ghost" onClick={() => setFound(null)}><RotateCcw size={16} />{t('Ce n\'est pas là')}</button><button className="btn btn-primary" onClick={() => { onGo(found); onClose() }}><BookOpen size={17} />{t('Continuer ici')}</button></div>
        </div>
      ) : part != null ? <div className="grid justify-items-center gap-4 py-12"><LoaderCircle size={26} className="animate-spin text-accent" /><p>{t('Je lis votre page…')}</p><div className="meter w-full max-w-xs"><span style={{ width: `${part * 100}%` }} /></div></div> : (
        <>
          <Camera shot={p => void read(p)} frame="page" />
          <p className="mt-3 text-center text-sm text-dim">{t('La photo est lue sur cet appareil : elle n\'est envoyée nulle part.')}</p>
          <form className="mt-4 flex gap-2" onSubmit={e => { e.preventDefault(); if (typed.trim().split(/\s+/).length > 2) { setPart(.5); void ask(typed) } }}><input className="input" value={typed} onChange={e => setTyped(e.target.value)} placeholder={t('Ou tapez quelques mots de la page')} aria-label={t('Ou tapez quelques mots de la page')} /><button className="btn btn-ghost shrink-0">{t('Trouver')}</button></form>
          {wrong && <p className="mt-3 text-sm text-red-400" role="alert">{wrong}</p>}
        </>
      )}
    </Modal>
  )
}
