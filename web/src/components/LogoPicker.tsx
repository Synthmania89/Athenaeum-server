import { useEffect } from 'react'
import { t } from '../i18n'
import { coloursOf, framed, loadLogos, markPicture, nameOf, useLogoGroups, wordPicture, type Drawing, type LogoGroup } from '../logos'
import { getTheme, logoPalette } from '../theme'
import { Fold } from './Fold'
import { LOGO_STYLES, logoUrl, type LogoStyle } from './Logo'

const choice = (on: boolean) => `choice min-w-0 !p-2.5 !text-center text-sm ${on ? 'choice-on' : ''}`, ground = 'mb-1.5 flex h-16 items-center justify-center overflow-hidden rounded-lg px-2.5'

/** The logos, on the ground of a theme: those of the server in stained glass, then those of plugins, a drawing first and its colours under it. */
export function LogoPicker({ theme, value, onPick }: { theme: string; value: LogoStyle; onPick: (s: LogoStyle) => void }) {
  const bg = getTheme(theme).bg, palette = logoPalette(theme), groups = useLogoGroups()
  useEffect(() => { void loadLogos() }, [])
  const glass = () => (
      <div className="grid gap-2 sm:grid-cols-3">
        {LOGO_STYLES.map(s => (
          <button key={s.id} type="button" onClick={() => onPick(s.id)} aria-pressed={value === s.id} className={choice(value === s.id)}>
            <span className={ground} style={{ background: bg }}><img src={logoUrl(palette, s.id, 'mark')} alt="" className="h-12 w-12" /><img src={logoUrl(palette, s.id, 'small')} alt="" className="h-9 min-w-0 object-contain" /></span>{t(s.name)}
          </button>
        ))}
      </div>
  )
  return (
    <div>{groups.length === 0 ? glass() : (
      <>
        <Fold id="logo-glass" inside start={LOGO_STYLES.some(x => x.id === value)} title={t('Vitrail')} value={<><span className="tabular-nums">{LOGO_STYLES.length}</span><span className="glimpse glimpse-logo" aria-hidden>{LOGO_STYLES.map(x => <img key={x.id} src={logoUrl(palette, x.id, 'mark')} alt="" />)}</span></>}>{glass()}</Fold>
        {groups.map((g, n) => { const own = g.drawings.some(x => x.id === value.split('.')[0]); return (
          <Fold key={n} id={`logo-${n}-${g.drawings[0]?.id}`} inside start={own} title={nameOf(g)} value={<><span className="tabular-nums">{g.drawings.length}</span><span className="glimpse glimpse-logo" aria-hidden>{g.drawings.slice(0, 6).map(x => <img key={x.id} src={markPicture(x, coloursOf(g.mixes.find(m => m.id === x.mix) ?? g.mixes[0], theme))} alt="" loading="lazy" />)}</span></>}>
            <Group g={g} theme={theme} bg={bg} value={value} onPick={onPick} />
          </Fold>
        ) })}
      </>
    )}</div>
  )
}

function Group({ g, theme, bg, value, onPick }: { g: LogoGroup; theme: string; bg: string; value: LogoStyle; onPick: (s: LogoStyle) => void }) {
  const [d, m] = value.split('.'), here = g.drawings.some(x => x.id === d) && g.mixes.some(x => x.id === m)
  const mix = g.mixes.find(x => here && x.id === m) ?? g.mixes[1] ?? g.mixes[0], form = here ? d : g.drawings[0]?.id
  if (!mix || !form) return null
  // The colours that were chosen for this group; before that, each drawing in those that suit it.
  const mixOf = (x: Drawing) => (here ? mix : g.mixes.find(y => y.id === x.mix) ?? mix)
  return (
    <>
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
        {g.drawings.map(x => { const own = mixOf(x), colours = coloursOf(own, theme); return (
          <button key={x.id} type="button" onClick={() => onPick(`${x.id}.${own.id}`)} aria-pressed={here && x.id === d} className={choice(here && x.id === d)}>
            <span className={`${ground} gap-2.5`} style={{ background: bg }}><img src={markPicture(x, colours)} alt="" loading="lazy" className={`shrink-0 ${framed(x) ? 'h-12 w-12' : 'h-[38px] w-[38px]'}`} /><img src={wordPicture(x, colours)} alt="" className="h-[21px] min-w-0 object-contain" /></span>{nameOf(x)}
          </button>
        ) })}
      </div>
      <div className="mt-3 flex flex-wrap gap-2" role="group" aria-label={t('Couleurs')}>
        {g.mixes.map(x => (
          <button key={x.id} type="button" onClick={() => onPick(`${form}.${x.id}`)} aria-pressed={here && x.id === m} className={`chip !gap-2 ${here && x.id === m ? '!border-accent !text-accent' : ''}`}>
            <i className="h-4 w-7 rounded-full" style={{ background: `linear-gradient(90deg, ${coloursOf(x, theme).join(', ')})` }} />{nameOf(x)}
          </button>
        ))}
      </div>
    </>
  )
}
