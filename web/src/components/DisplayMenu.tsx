import { Link } from '@tanstack/react-router'
import { ArrowRight, BookOpen, Captions as CaptionsIcon, Grid2x2, Palette, Rows3, SlidersHorizontal, Square } from 'lucide-react'
import { useState, type CSSProperties, type ReactNode } from 'react'
import { CARD_MAX, CARD_MIN, saveCaptions, saveCardSize, saveDensity, tryCardSize, useLook, type Captions, type Density } from '../cardSize'
import { t } from '../i18n'
import { getTheme, PATTERNS, themeName, touch, touched, useCurrentTheme, type Corners, type Pattern } from '../theme'
import { savePref, saveTheme } from '../userPrefs'
import { useBookWay, type BookWay } from './BookParts'
import { peekOn, setPeek as keepPeek } from './Peek'
import { ThemeSwatches } from './ThemePicker'
import { Fold } from './Fold'

/** One of a few answers, side by side. */
export function Pick<T extends string>({ label, value, options, onPick }: { label: string; value: T; options: [T, string, ReactNode?][]; onPick: (v: T) => void }) {
  return (
    <div className="pick" role="radiogroup" aria-label={label}>
      {options.map(([v, name, icon]) => <button key={v} type="button" role="radio" aria-checked={v === value} onClick={() => onPick(v)}>{icon}{name}</button>)}
    </div>
  )
}

/** How the pages look, in one place: how much they hold, the size of the covers, what is under them, and the colours. The page behind follows at once. */
export function DisplayPanel({ onPick }: { onPick?: () => void }) {
  const [way, setWay] = useBookWay(), look = useLook(), theme = useCurrentTheme(), [peek, setPeek] = useState(peekOn)
  const percent = Math.round(look.size * 100)
  const part = (Icon: typeof Palette, name: string, value: string | null, body: ReactNode) => (
    <div><div className="mb-2 flex items-center gap-2 text-sm font-semibold"><Icon size={15} className="text-accent" />{name}{value && <span className="ms-auto truncate font-normal text-dim">{value}</span>}</div>{body}</div>
  )
  return (
    <div className="space-y-5 p-4">
      {part(Rows3, t('Densité des pages'), null, <Pick<Density> label={t('Densité des pages')} value={look.density} onPick={saveDensity}
        options={[['airy', t('Aérée'), <Square key="a" size={15} />], ['compact', t('Compacte'), <Grid2x2 key="c" size={15} />]]} />)}
      {part(SlidersHorizontal, t('Taille des couvertures'), `${percent} %`, (
        <input type="range" className="slider w-full" min={CARD_MIN * 100} max={CARD_MAX * 100} step={5} value={percent} aria-label={t('Taille des couvertures')} aria-valuetext={`${percent} %`}
          style={{ '--fill': `${(look.size - CARD_MIN) / (CARD_MAX - CARD_MIN) * 100}%` } as CSSProperties} onDoubleClick={() => saveCardSize(1)}
          onChange={e => tryCardSize(Number(e.target.value) / 100)} onPointerUp={() => saveCardSize(look.size)} onKeyUp={() => saveCardSize(look.size)} onBlur={() => saveCardSize(look.size)} />
      ))}
      {part(CaptionsIcon, t('Sous les couvertures'), null, <Pick<Captions> label={t('Sous les couvertures')} value={look.captions} onPick={saveCaptions} options={[['full', t('Titre et détails')], ['title', t('Titre')], ['none', t('Rien')]]} />)}
      {part(BookOpen, t('Page d’un livre'), null, <Pick<BookWay> label={t('Page d’un livre')} value={way} onPick={setWay} options={[['long', t('De haut en bas')], ['tabs', t('En onglets')]]} />)}
      <label className="flex cursor-pointer items-center gap-2.5 text-sm font-semibold"><input type="checkbox" className="h-[1.15rem] w-[1.15rem] accent-[var(--accent)]" checked={peek} onChange={e => { setPeek(e.target.checked); keepPeek(e.target.checked) }} />
        <span title={t('Une petite fiche à côté de la couverture, avec le début du résumé, quand la souris y reste une seconde ou que le doigt la garde pressée.')}>{t('Aperçu des livres')}</span></label>
      {part(Palette, t('Thème'), themeName(getTheme(theme)), <>
        <ThemeSwatches theme={theme} onPick={saveTheme} />
        <div className="mt-3"><Fold id="touch" inside title={t('Accent, coins et fond')}><TouchPanel /></Fold></div>
        <Link to="/profile" hash="theme" onClick={onPick} className="mt-3 inline-flex items-center gap-1.5 text-sm font-semibold text-accent hover:underline">{t('Tous les thèmes, la police et le logo')}<ArrowRight size={15} className="flip" /></Link>
      </>)}
    </div>
  )
}

const ACCENTS = ['#c9a227', '#e8743b', '#e5484d', '#e93d82', '#ab4aba', '#7c5cff', '#3e8bff', '#0ea5c6', '#12a594', '#46a758', '#8a9a5b', '#9a9aa5']
const PATTERN_NAMES: Record<Pattern, string> = { none: 'Uni', dots: 'Points', grid: 'Carreaux', lines: 'Lignes', stars: 'Étoiles', waves: 'Vagues', paper: 'Papier' }
/** A touch of one's own over the theme: its accent, its corners, what is behind the page. */
export function TouchPanel() {
  const [own, setOwn] = useState(touch), theme = getTheme(useCurrentTheme())
  const set = (k: 'accent' | 'corners' | 'pattern', v: string) => { savePref(`ath.${k}`, v); touched(); setOwn(touch()) }
  return (
    <div className="space-y-4">
      <div><div className="mb-2 text-sm font-semibold">{t('Accent')}</div>
        <div className="flex flex-wrap items-center gap-2">
          <button className="accent-dot" aria-pressed={!own.accent} style={{ '--ink': theme.accent } as CSSProperties} title={t('Celui du thème')} aria-label={t('Celui du thème')} onClick={() => set('accent', '')}><i /></button>
          {ACCENTS.map(c => <button key={c} className="accent-dot" aria-pressed={own.accent === c} style={{ '--ink': c } as CSSProperties} aria-label={c} onClick={() => set('accent', c)} />)}
          <label className="accent-dot accent-own" title={t('Une autre couleur')}><input type="color" value={own.accent ?? theme.accent} aria-label={t('Une autre couleur')} onChange={e => set('accent', e.target.value)} /><Palette size={13} /></label>
        </div></div>
      <div><div className="mb-2 text-sm font-semibold">{t('Coins')}</div><Pick<Corners> label={t('Coins')} value={own.corners} onPick={v => set('corners', v)} options={[['round', t('Ronds')], ['soft', t('Doux')], ['square', t('Droits')]]} /></div>
      <div><div className="mb-2 text-sm font-semibold">{t('Fond de la page')}</div><div className="flex flex-wrap gap-1.5">{PATTERNS.map(p => <button key={p} className={`pattern-tile ${own.pattern === p ? 'is-on' : ''}`} data-pattern={p} aria-pressed={own.pattern === p} onClick={() => set('pattern', p)}><i /><span>{t(PATTERN_NAMES[p])}</span></button>)}</div></div>
    </div>
  )
}

export function DisplayButton() {
  const [open, setOpen] = useState(false)
  return (
    <div className="relative">
      <button data-tour="display" className="btn btn-icon" onClick={() => setOpen(v => !v)} aria-expanded={open} title={t('Affichage')} aria-label={t('Affichage')}><Palette size={20} /></button>
      {open && <>
        <div className="fixed inset-0 z-40" onClick={() => setOpen(false)} />
        <div role="dialog" aria-label={t('Affichage')} onKeyDown={e => { if (e.key === 'Escape') setOpen(false) }} className="pop display-pop z-50 overflow-y-auto fade-in"><DisplayPanel onPick={() => setOpen(false)} /></div>
      </>}
    </div>
  )
}
