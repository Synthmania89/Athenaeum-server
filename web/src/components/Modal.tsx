import { X } from 'lucide-react'
import { useEffect, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { t } from '../i18n'

export function Modal({ title, onClose, children, wide, head, footer }: { title: string; onClose: () => void; children: ReactNode; wide?: boolean; head?: ReactNode; footer?: ReactNode }) {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', onKey)
    const prev = document.body.style.overflow
    document.body.style.overflow = 'hidden'
    return () => { window.removeEventListener('keydown', onKey); document.body.style.overflow = prev }
  }, [onClose])
  // On the body: a bar with a blurred background would otherwise trap the window inside itself.
  return createPortal(
    <div data-modal className="fixed inset-0 z-[60] flex text-fg items-end justify-center bg-black/60 backdrop-blur-sm sm:items-center sm:p-6 fade-in" onMouseDown={e => { if (e.target === e.currentTarget) onClose() }}>
      <div className={`flex max-h-[92vh] w-full flex-col overflow-hidden rounded-t-2xl border border-line-dark shadow-2xl sm:rounded-2xl ${wide ? 'sm:max-w-5xl' : 'sm:max-w-xl'}`} style={{ background: 'var(--drawer)' }}>
        <div className="flex items-center justify-between border-b border-line-dark px-5 py-3.5">
          <h2 className="text-base font-bold">{title}</h2>
          <button className="btn btn-icon h-8 w-8 hover:bg-fg/10" onClick={onClose} aria-label={t('Fermer')}><X size={18} /></button>
        </div>
        {head && <div className="border-b border-line-dark px-5 py-4">{head}</div>}
        <div className="flex-1 overflow-y-auto p-5">{children}</div>
        {footer && <div className="flex flex-wrap justify-end gap-2 border-t border-line-dark px-5 py-3">{footer}</div>}
      </div>
    </div>,
    document.body,
  )
}

export function Spinner({ label = t('Chargement…') }: { label?: string }) {
  return <div data-spinner className="flex items-center justify-center gap-3 py-16 text-dim"><span className="h-5 w-5 animate-spin rounded-full border-2 border-accent border-t-transparent" />{label}</div>
}

export function Toast({ text, tone = 'ok' }: { text: string; tone?: 'ok' | 'error' }) {
  return <div className={`fixed bottom-24 left-1/2 z-[70] -translate-x-1/2 rounded-xl px-4 py-2.5 text-sm font-semibold shadow-2xl fade-in ${tone === 'ok' ? 'bg-accent text-on-accent' : 'bg-red-600 text-white'}`}>{text}</div>
}
