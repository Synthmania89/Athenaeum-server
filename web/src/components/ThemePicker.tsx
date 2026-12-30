import { Moon, Sun } from 'lucide-react'
import { useMemo, useState, type CSSProperties } from 'react'
import { t } from '../i18n'
import { isLight, themeGroups, themeName, themeVars, useThemes } from '../theme'
import type { Theme } from '../themes'
import { Fold } from './Fold'

/** The shelf that is open: the one where the theme in use stands, until another is asked for. */
function useShelf(theme: string) {
  const all = useThemes()
  const groups = useMemo(() => themeGroups(all), [all])
  const [open, setOpen] = useState<string | null>(null)
  const group = groups.find(g => g.id === (open ?? all.find(x => x.id === theme)?.group ?? '')) ?? groups[0]
  return { groups, group, setOpen }
}

function Shelves({ groups, on, pick }: { groups: { id: string; name: string; themes: Theme[] }[]; on: string; pick: (id: string) => void }) {
  if (groups.length < 2) return null
  return (
    <div className="mb-2.5 flex flex-wrap gap-1" role="tablist">
      {groups.map(g => (
        <button key={g.id} role="tab" aria-selected={g.id === on} onClick={() => pick(g.id)} className={`chip h-6 px-2 text-[.72rem] ${g.id === on ? 'chip-accent' : ''}`}>
          {g.name}
        </button>
      ))}
    </div>
  )
}

/** Half in the colours that write and mark, half in that of the page. */
const swatch = (x: Theme) => {
  const inks = [x.accent, x.accent2, x.accent3].filter(Boolean) as string[]
  const step = 50 / inks.length
  return `linear-gradient(135deg, ${inks.map((c, i) => `${c} ${i * step}% ${(i + 1) * step}%`).join(', ')}, ${x.bg} 50%)`
}

/** Round samples, in the menu of the account. */
export function ThemeSwatches({ theme, onPick }: { theme: string; onPick: (id: string) => void }) {
  const { groups, group, setOpen } = useShelf(theme)
  return (
    <>
      <Shelves groups={groups} on={group.id} pick={setOpen} />
      <div className="grid grid-cols-8 gap-2">
        {group.themes.map(x => (
          <button key={x.id} onClick={() => onPick(x.id)} title={full(x)} aria-label={full(x)} aria-pressed={theme === x.id} className="swatch" style={{ background: swatch(x) }} />
        ))}
      </div>
    </>
  )
}
/** "Pastel rose, dark": the two of a family have one name. */
const full = (x: Theme) => (x.family ? `${themeName(x)} · ${isLight(x) ? t('clair') : t('sombre')}` : themeName(x))

/** A small room in the colours of the theme: its light, the bar at the top, the ribbon that hangs from it, and books on a shelf. */
function Room({ x }: { x: Theme }) {
  const spines = [x.accent, x.accent2 ?? x.border, x.accent3 ?? x.border, x.border]
  return (
    <span aria-hidden className="relative block h-20 overflow-hidden" style={{ ...themeVars(x), background: `radial-gradient(6rem 3rem at 50% -1rem, ${x.accentAlpha}, transparent), ${x.backgroundGradient}` } as CSSProperties}>
      <span className="absolute inset-x-2.5 top-2.5 h-3 rounded-full" style={{ background: x.headerColor, border: `1px solid ${x.border}` }} />
      <span className="absolute start-7 top-[1.35rem] h-2 w-1.5" style={{ background: x.accent2 ?? x.accent }} />
      {spines.map((c, n) => <span key={n} className="absolute bottom-0 h-9 w-6 rounded-t-[3px]" style={{ insetInlineStart: `${.7 + n * 1.85}rem`, background: c, opacity: c === x.border ? .85 - n * .15 : 1 }} />)}
    </span>
  )
}

/** The large picker of the profile: a line for each kind of themes, with a glimpse of its colours. The kind of the one in use is open. */
export function ThemeShelf({ theme, onPick }: { theme: string; onPick: (id: string) => void }) {
  const { groups, group } = useShelf(theme)
  if (groups.length < 2) return <ThemeCards themes={group.themes} theme={theme} onPick={onPick} />
  return <>{groups.map(g => (
    <Fold key={g.id} id={`theme-${g.id}`} inside start={g.id === group.id} title={g.name} value={<><span className="tabular-nums">{g.themes.length}</span><span className="glimpse" aria-hidden>{g.themes.filter((_, n) => n % Math.max(1, Math.floor(g.themes.length / 7)) === 0).slice(0, 7).map(x => <i key={x.id} style={{ background: swatch(x) }} />)}</span></>}>
      <ThemeCards themes={g.themes} theme={theme} onPick={onPick} />
    </Fold>
  ))}</>
}

/** The light one and the dark one of a family share a card. */
function ThemeCards({ themes, theme, onPick }: { themes: Theme[]; theme: string; onPick: (id: string) => void }) {
  const cards = useMemo(() => {
    const out: Theme[][] = []
    for (const x of themes) {
      const pair = x.family ? out.find(c => c[0].family === x.family) : undefined
      if (pair) pair.push(x); else out.push([x])
    }
    return out
  }, [themes])
  return (
    <>
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 xl:grid-cols-4">
        {cards.map(c => c.length === 1 ? (
          <button key={c[0].id} aria-pressed={theme === c[0].id} onClick={() => onPick(c[0].id)} className={`choice overflow-hidden !p-0 ${theme === c[0].id ? 'choice-on' : ''}`}>
            <Room x={c[0]} />
            <span className="block px-3 py-2.5 text-[.9rem]">{themeName(c[0])}</span>
          </button>
        ) : (
          <div key={c[0].family} role="group" aria-label={themeName(c[0])} className={`choice overflow-hidden !p-0 hover:!bg-fg/[.03] ${c.some(x => x.id === theme) ? 'choice-on hover:!bg-accent-soft' : ''}`}>
            <div className="flex">
              {c.map(x => {
                const on = theme === x.id, Icon = isLight(x) ? Sun : Moon
                return (
                  <button key={x.id} aria-pressed={on} onClick={() => onPick(x.id)} title={full(x)} aria-label={full(x)} className="group/half relative min-w-0 flex-1">
                    <Room x={x} />
                    <span className="absolute end-1.5 top-7 grid h-6 w-6 place-items-center rounded-full transition group-hover/half:scale-110" style={on ? { background: x.accent, color: themeVars(x)['--on-accent'] } : { background: x.bgSecondary, color: x.dimText, border: `1px solid ${x.border}` }}><Icon size={13} strokeWidth={2.4} /></span>
                  </button>
                )
              })}
            </div>
            <span className="block px-3 py-2.5 text-[.9rem]">{themeName(c[0])}</span>
          </div>
        ))}
      </div>
    </>
  )
}

/** A list to choose from, in the administration. */
export function ThemeSelect({ value, onChange }: { value: string; onChange: (id: string) => void }) {
  const all = useThemes(), groups = themeGroups(all)
  const options = (list: Theme[]) => list.map(x => <option key={x.id} value={x.id}>{full(x)}</option>)
  return (
    <select className="input" value={value} onChange={e => onChange(e.target.value)}>
      {groups.length < 2 ? options(all) : groups.map(g => <optgroup key={g.id} label={g.name}>{options(g.themes)}</optgroup>)}
    </select>
  )
}
