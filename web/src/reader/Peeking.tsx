import { BookOpenText } from 'lucide-react'
import { t } from '../i18n'

/** Leafing through a book: nothing is written down until one reads for good. */
export function Peeking({ onRead }: { onRead: () => void }) {
  return <div className="elsewhere glass text-fg fade-in" role="status"><BookOpenText size={18} className="shrink-0 text-accent" /><span className="min-w-0">{t('Vous feuilletez : votre place ne bouge pas.')}</span><button className="btn btn-primary h-8 shrink-0 px-3 text-sm" onClick={onRead}>{t('Lire à partir d’ici')}</button></div>
}
