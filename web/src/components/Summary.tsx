import { useState } from 'react'
import { t } from '../i18n'

/** What a book is about, whole; a long one can be folded. Give it the id of the book as a key: the next page opens whole again. */
export function Summary({ text, short }: { text: string; short?: boolean }) {
  const [whole, setWhole] = useState(!short)
  return (
    <div>
      <p className={`prose-summary ${whole ? '' : 'line-clamp-4'}`}>{text}</p>
      {(text.length > 300 || text.split('\n').length > 4) && <button className="mt-2 text-[.95rem] font-semibold text-accent hover:underline" aria-expanded={whole} onClick={() => setWhole(v => !v)}>{whole ? t('Réduire') : t('Tout lire')}</button>}
    </div>
  )
}
