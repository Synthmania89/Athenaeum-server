import { useNavigate } from '@tanstack/react-router'
import { BookCheck, BookX, LoaderCircle, ScanBarcode, Search } from 'lucide-react'
import { useCallback, useEffect, useState } from 'react'
import { api, ApiError, img, type LibraryKind } from '../api'
import { barcode } from '../barcode'
import { ext } from '../ext'
import { t } from '../i18n'
import { Camera } from './Camera'
import { Modal } from './Modal'

interface Mine { id: number; title: string; authors: string | null; cover: string | null; kind: LibraryKind; library: string }
interface Answer { isbn: string; same: Mine[]; other: Mine[]; book?: { title: string; author: string | null; year: number | null; coverUrl: string | null } | null }

/** In a bookshop: is this one at home already? */
export default function Scan({ onClose }: { onClose: () => void }) {
  const go = useNavigate(), [n, setN] = useState<string | null>(null), [x, setX] = useState<Answer | null>(null), [wrong, setWrong] = useState<string | null>(null), [typed, setTyped] = useState('')
  const ask = useCallback((isbn: string) => { setN(isbn); setX(null); setWrong(null) }, [])
  useEffect(() => { if (!n) return; let off = false; api.get<Answer>(`api/isbn/${encodeURIComponent(n)}`).then(a => { if (!off) setX(a) }, e => { if (!off) { setWrong(e instanceof ApiError ? t(e.message) : t('Le serveur ne répond pas.')); setN(null) } }); return () => { off = true } }, [n])
  // A tin of soup has bars too.
  const watch = useCallback(async (v: HTMLVideoElement | ImageBitmap) => { const b = await barcode(v); if (!b || !/^97[89]/.test(b)) return false; navigator.vibrate?.(40); ask(b); return true }, [ask])
  const open = (to: string) => { onClose(); const [path, s] = to.split('?'); void go({ to: path, search: s ? Object.fromEntries(new URLSearchParams(s)) as never : undefined }) }
  const line = (b: Mine) => <button key={b.id} className="scan-book" onClick={() => open(`/item/${b.id}`)}>{b.cover ? <img src={img(b.cover, 200)} alt="" /> : <span />}<span className="min-w-0"><b>{b.title}</b><small>{[b.authors, b.library].filter(Boolean).join(' · ')}</small></span></button>
  return (
    <Modal title={t('Est-ce que je l\'ai déjà ?')} onClose={onClose}>
      {!n ? (
        <>
          <Camera watch={watch} frame="bars" />
          <form className="mt-4 flex gap-2" onSubmit={e => { e.preventDefault(); if (typed.trim()) ask(typed.trim()) }}><input className="input" inputMode="numeric" value={typed} onChange={e => setTyped(e.target.value)} placeholder={t('Ou tapez son ISBN')} aria-label="ISBN" /><button className="btn btn-ghost btn-icon shrink-0" aria-label={t('Chercher')}><Search size={17} /></button></form>
          {wrong && <p className="mt-2 text-sm text-red-400" role="alert">{wrong}</p>}
        </>
      ) : !x ? <p className="flex items-center justify-center gap-2 py-14 text-dim"><LoaderCircle size={18} className="animate-spin" />{n}</p> : (
        <div className="scan">
          <p className="scan-said" data-have={x.same.length + x.other.length > 0}>{x.same.length + x.other.length > 0 ? <BookCheck size={24} /> : <BookX size={24} />}<b>{x.same.length ? t('Oui, vous l\'avez.') : x.other.length ? t('Oui, dans une autre édition.') : t('Non, pas encore.')}</b></p>
          {[...x.same, ...x.other].map(line)}
          {x.same.length + x.other.length === 0 && x.book && <div className="scan-book">{x.book.coverUrl ? <img src={x.book.coverUrl} alt="" referrerPolicy="no-referrer" /> : <span />}<span className="min-w-0"><b>{x.book.title}</b><small>{[x.book.author, x.book.year].filter(Boolean).join(' · ')}</small></span></div>}
          {x.same.length + x.other.length === 0 && !x.book && <p className="text-center text-dim">{t('Personne ne connaît ce numéro : {n}.', { n: x.isbn })}</p>}
          <div className="mt-2 flex flex-wrap justify-center gap-2">
            {x.same.length + x.other.length === 0 && x.book && <button className="btn btn-primary" onClick={() => open(`/search?q=${encodeURIComponent([x.book!.title.split(/[:(]/)[0].trim(), x.book!.author?.split(',')[0]].filter(Boolean).join(' '))}`)}><Search size={17} />{ext.search().length ? t('Chercher ou demander') : t('Chercher')}</button>}
            <button className="btn btn-ghost" onClick={() => { setN(null); setX(null); setTyped('') }}><ScanBarcode size={17} />{t('Un autre livre')}</button>
          </div>
        </div>
      )}
    </Modal>
  )
}
