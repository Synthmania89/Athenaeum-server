import { Languages } from 'lucide-react'
import { getLang, LANGUAGES, setLang, type Lang } from '../i18n'
import { saveLanguage } from '../userPrefs'

/** Language list; also saved in the user's preferences when signed in. */
export function LanguagePicker({ compact, save }: { compact?: boolean; save?: Record<string, unknown> }) {
  const pick = (id: Lang) => (save ? saveLanguage(id) : setLang(id))
  if (compact) return (
    <div className="flex items-center justify-center gap-1">
      <Languages size={15} className="text-dim" />
      {LANGUAGES.map(l => <button key={l.id} onClick={() => pick(l.id)} className={`chip ${getLang() === l.id ? 'chip-accent' : ''}`}>{l.name}</button>)}
    </div>
  )
  return (
    <div className="grid grid-cols-2 gap-1 p-1">
      {LANGUAGES.map(l => (
        <button key={l.id} onClick={() => pick(l.id)} className={`rounded-lg px-2 py-1.5 text-left text-xs ${getLang() === l.id ? 'bg-white/12 text-fg' : 'text-dim hover:bg-white/8'}`}>{l.name}</button>
      ))}
    </div>
  )
}
