import { Check, Copy, MessageSquareText, Search, Trash2, Volume2, X } from 'lucide-react'
import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { ext, useExt, type SelectionInfo } from '../ext'
import { isRtl, t } from '../i18n'
import { Svg } from '../components/ExtSlots'
import { COLOR_NAMES, COLORS, INKS, STYLE_NAMES, STYLES, type Color, type Passage, type Style } from './passages'

export interface Picked { text: string; rect: DOMRect; info: SelectionInfo; /** One that is already marked. */ passage?: Passage }
const last = (k: string, d: string) => { try { return localStorage.getItem(k) ?? d } catch { return d } }
const keep = (k: string, v: string) => { try { localStorage.setItem(k, v) } catch { /* off */ } }
export const lastColor = () => (COLORS.find(c => c === last('ath.mark.color', 'yellow')) ?? 'yellow')
export const lastStyle = () => (STYLES.find(s => s === last('ath.mark.style', 'fill')) ?? 'fill')

/** What can be done with the words that are chosen, just above them (or just below, when there is no room). */
export function SelectionBar({ picked, onMark, onNote, onDelete, onFind, onAloud, onClose }: {
  picked: Picked; onMark: (color: Color, style: Style) => void; onNote: (note: string) => void; onDelete?: () => void; onFind?: () => void; onAloud?: () => void; onClose: () => void
}) {
  useExt()
  const { passage, rect } = picked, box = useRef<HTMLDivElement>(null)
  const [at, setAt] = useState<{ left: number; top: number } | null>(null), [writing, setWriting] = useState(!!passage?.note), [note, setNote] = useState(passage?.note ?? ''), [copied, setCopied] = useState(false)
  const [style, setStyle] = useState<Style>(passage?.style ?? lastStyle())
  useLayoutEffect(() => {
    const b = box.current; if (!b) return
    const w = b.offsetWidth, h = b.offsetHeight, m = 10, coarse = window.matchMedia('(pointer: coarse)').matches
    // The menu of a phone stands above the words: ours goes below them.
    const above = rect.top - h - 12, below = rect.bottom + (coarse ? 26 : 12), room = window.innerHeight - h - 60
    const top = !coarse && above > 56 ? above : below < room ? below : Math.max(56, Math.min(above, room))
    setAt({ left: Math.max(m, Math.min(window.innerWidth - w - m, rect.left + rect.width / 2 - w / 2)), top })
  }, [rect, writing])
  useEffect(() => { const k = (e: KeyboardEvent) => { if (e.key === 'Escape') { e.stopPropagation(); onClose() } }; window.addEventListener('keydown', k, true); return () => window.removeEventListener('keydown', k, true) }, [onClose])
  const icon = 'grid h-9 w-9 shrink-0 place-items-center rounded-lg hover:bg-white/12'
  const more = ext.selection(picked.info)
  const copy = () => { void navigator.clipboard?.writeText(picked.text).then(() => { setCopied(true); window.setTimeout(() => setCopied(false), 1200) }).catch(() => {}) }
  const pick = (s: Style) => { setStyle(s); keep('ath.mark.style', s); if (passage) onMark(passage.color, s) }
  return (
    <div ref={box} data-selection dir={isRtl() ? 'rtl' : 'ltr'} role="dialog" aria-label={t('Passage choisi')} className="mark-bar glass text-fg" style={{ left: at?.left ?? 0, top: at?.top ?? 0, visibility: at ? undefined : 'hidden' }} onPointerDown={e => e.stopPropagation()}>
      <div className="mark-row">
        {COLORS.map(c => <button key={c} className="mark-ink" aria-pressed={passage?.color === c} style={{ '--ink': INKS[c] } as React.CSSProperties} title={t(COLOR_NAMES[c])} aria-label={t(COLOR_NAMES[c])} onClick={() => { keep('ath.mark.color', c); onMark(c, style) }} />)}
        <i className="mark-line" />
        {STYLES.map(s => <button key={s} className={`mark-style mark-${s}`} aria-pressed={style === s} title={t(STYLE_NAMES[s])} aria-label={t(STYLE_NAMES[s])} onClick={() => pick(s)}><span>A</span></button>)}
      </div>
      <div className="mark-row">
        <button className={icon} aria-pressed={writing} onClick={() => setWriting(v => !v)} title={t('Écrire une note')} aria-label={t('Écrire une note')}><MessageSquareText size={18} /></button>
        <button className={icon} onClick={copy} title={t('Copier')} aria-label={t('Copier')}>{copied ? <Check size={18} className="text-accent" /> : <Copy size={18} />}</button>
        {onFind && <button className={icon} onClick={onFind} title={t('Chercher dans le livre')} aria-label={t('Chercher dans le livre')}><Search size={18} /></button>}
        {onAloud && <button className={icon} onClick={onAloud} title={t('Lire à voix haute à partir d’ici')} aria-label={t('Lire à voix haute à partir d’ici')}><Volume2 size={18} /></button>}
        {more.map((a, n) => <button key={n} className={icon} title={a.title ?? a.label} aria-label={a.label} onClick={() => a.run()}>{a.icon ? <Svg html={a.icon} className="ath-menu-line" /> : a.label}</button>)}
        <span className="flex-1" />
        {onDelete && <button className={`${icon} text-red-300`} onClick={onDelete} title={t('Supprimer')} aria-label={t('Supprimer')}><Trash2 size={17} /></button>}
        <button className={icon} onClick={onClose} title={t('Fermer')} aria-label={t('Fermer')}><X size={18} /></button>
      </div>
      {writing && (
        <form className="mark-note" onSubmit={e => { e.preventDefault(); onNote(note.trim()) }}>
          <textarea className="input" rows={3} value={note} autoFocus={!passage?.note} maxLength={10000} placeholder={t('Votre note, pour vous seul')} aria-label={t('Votre note, pour vous seul')} onChange={e => setNote(e.target.value)} onKeyDown={e => { if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) onNote(note.trim()) }} />
          <button className="btn btn-primary h-9 self-end text-sm" disabled={note.trim() === (passage?.note ?? '')}>{t('Garder')}</button>
        </form>
      )}
    </div>
  )
}
