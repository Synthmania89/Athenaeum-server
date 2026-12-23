import { Languages } from 'lucide-react'
import { getLang, LANGUAGES, setLang, t, type Lang } from '../i18n'
import { saveLanguage } from '../userPrefs'

/** Language list; also saved in the user's preferences when signed in. `compact`: one small list to open. */
export function LanguagePicker({ compact, save }: { compact?: boolean; save?: Record<string, unknown> }) {
  const pick = (id: Lang) => (save ? saveLanguage(id) : setLang(id))
  if (compact) return (
    <div className="relative mx-auto w-fit">
      <Languages size={16} className="pointer-events-none absolute start-3.5 top-1/2 -translate-y-1/2 text-dim" />
      <select className="input h-9 w-auto rounded-full ps-10 text-sm" value={getLang()} onChange={e => pick(e.target.value as Lang)} aria-label={t('Langue')}>
        {LANGUAGES.map(l => <option key={l.id} value={l.id}>{l.name}</option>)}
      </select>
    </div>
  )
  return (
    <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
      {LANGUAGES.map(l => (
        <button key={l.id} type="button" lang={l.id} dir={l.dir} aria-pressed={getLang() === l.id} onClick={() => pick(l.id)} className={`choice ${getLang() === l.id ? 'choice-on' : ''}`}>{l.name}</button>
      ))}
    </div>
  )
}
