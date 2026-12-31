import { Clock, Contrast, Moon, Palette, Sun, Sunset } from 'lucide-react'
import { useEffect, useMemo, useState } from 'react'
import { t } from '../i18n'
import { savePref } from '../userPrefs'
import { CLASSIC, contrast, ownPage, pageOf, PAPERS, toneNow, turned, type Page, type Tone, type ToneChoice } from './papers'

const read = (k: string, d: string) => { try { return localStorage.getItem(k) ?? d } catch { return d } }
const TONES: [ToneChoice, string, typeof Sun][] = [['light', 'Jour', Sun], ['soft', 'Soir', Sunset], ['dark', 'Nuit', Moon], ['clock', 'Auto', Clock]]

export interface Look { page: Page; tone: Tone; paper: string; choice: ToneChoice; ink: string; crisp: number; own: string; set: (k: 'theme' | 'tone' | 'ink' | 'crisp' | 'own', v: string) => void; invert: () => void; plain: boolean }

/** The paper, the ink and the tone that somebody reads on, kept with their account. "theme" is one of the first four, a paper, "own", or "none": the page as it was printed. */
export function useLook(K = 'ath.reader.epub', first = 'dark', /** What is drawn: black around it, and no other colour, whatever was chosen for texts. */ drawn = false): Look {
  const [v, setV] = useState(() => ({ theme: read(`${K}.theme`, first), tone: read(`${K}.tone`, 'light'), ink: read(`${K}.ink`, ''), crisp: read(`${K}.crisp`, '50'), own: read(`${K}.own`, '#f1e9f7,#4a3a63') }))
  const [now, setNow] = useState(toneNow)
  useEffect(() => {
    if (v.tone !== 'clock') return
    const look = () => setNow(toneNow()); look()
    const n = setInterval(look, 60_000)
    return () => clearInterval(n)
  }, [v.tone])
  const choice = (TONES.some(x => x[0] === v.tone) ? v.tone : 'light') as ToneChoice, tone = choice === 'clock' ? now : choice, crisp = Number(v.crisp) || 0
  const page = useMemo(() => (drawn ? CLASSIC.black : v.theme === 'own' ? ownPage(v.own) : CLASSIC[v.theme] ?? pageOf(v.theme, tone, v.ink || null, crisp)), [drawn, v.theme, v.own, tone, v.ink, crisp])
  const set: Look['set'] = (k, x) => { setV(o => ({ ...o, [k]: x })); savePref(`${K}.${k}`, x) }
  const invert = () => {
    if (v.theme === 'none') set('theme', 'dark')
    else if (v.theme === 'own') { const [a, b] = v.own.split(','); set('own', `${b},${a}`) }
    else if (CLASSIC[v.theme]) set('theme', v.theme === 'light' || v.theme === 'sepia' ? 'dark' : 'light')
    else set('tone', turned(tone))
  }
  return { page, tone, paper: v.theme, choice, ink: v.ink, crisp, own: v.own, set, invert, plain: drawn || v.theme === 'none' }
}

/** `printed`: the book has a look of its own, to go back to. */
export function PaperPanel({ look, printed }: { look: Look; printed?: boolean }) {
  const { page, tone, paper, choice, ink, crisp, own, set } = look
  const pale = !CLASSIC[paper] && paper !== 'own' && !look.plain, [bg, fg] = own.split(',')
  const swatch = (on: boolean) => `grid place-items-center rounded-lg border transition-transform hover:scale-[1.04] ${on ? 'border-transparent ring-2 ring-accent' : 'border-white/15'}`
  return (
    <section className="space-y-3" aria-label={t('Page et encre')}>
      <div className="flex items-center justify-between gap-2">
        <div className="label !mb-0">{t('Couleur de la page')}</div>
        <button type="button" className="chip inline-flex h-7 items-center gap-1.5" onClick={look.invert}><Contrast size={14} />{t('Inverser')}</button>
      </div>
      {printed && <button type="button" aria-pressed={look.plain} onClick={() => set('theme', 'none')} className={`${swatch(look.plain)} h-9 w-full bg-white/8 text-xs`}>{t('Comme imprimée')}</button>}
      <div className="grid grid-cols-6 gap-1.5" role="radiogroup" aria-label={t('Couleur de la page')}>
        {PAPERS.map(p => { const g = pageOf(p.id, tone, null, crisp); return (
          <button key={p.id} type="button" role="radio" aria-checked={paper === p.id} title={t(p.name)} aria-label={t(p.name)} onClick={() => set('theme', p.id)} className={`${swatch(paper === p.id)} h-11 text-[1.02rem] font-semibold`} style={{ background: g.bg, color: g.fg, fontFamily: '"Ath Literata", Georgia, serif' }}>Aa</button>
        ) })}
      </div>
      {pale && <>
        <div className="segments w-full" role="radiogroup" aria-label={t('Moment')}>
          {TONES.map(([k, name, Icon]) => <button key={k} type="button" role="radio" aria-checked={choice === k} aria-selected={choice === k} title={k === 'clock' ? t('Pâle le jour, plus doux le soir, foncé la nuit') : undefined} onClick={() => set('tone', k)} className="min-w-0 flex-1 justify-center !gap-1 !px-1 !text-xs"><Icon size={14} className="shrink-0" /><span className="truncate">{t(name)}</span></button>)}
        </div>
        <div>
          <div className="label">{t('Encre')}</div>
          <div className="flex flex-wrap items-center gap-1.5" role="radiogroup" aria-label={t('Encre')}>
            <button type="button" role="radio" aria-checked={ink === ''} onClick={() => set('ink', '')} className={`chip h-7 ${ink === '' ? 'chip-accent' : ''}`}>{t('Assortie')}</button>
            {PAPERS.filter(p => p.id !== paper).map(p => { const g = pageOf(paper, tone, p.id, crisp); return (
              <button key={p.id} type="button" role="radio" aria-checked={ink === p.id} title={t(p.name)} aria-label={t(p.name)} onClick={() => set('ink', p.id)}
                className={`h-7 w-7 rounded-full border-[5px] transition-transform hover:scale-110 ${ink === p.id ? 'ring-2 ring-accent' : ''}`} style={{ background: g.fg, borderColor: g.bg }} />
            ) })}
          </div>
        </div>
        <label className="block">
          <span className="label flex justify-between"><span>{t('Encre plus douce')}</span><span>{t('Plus nette')}</span></span>
          <input type="range" className="slider w-full" min={0} max={100} step={5} value={crisp} aria-label={t('Netteté de l\'encre')} style={{ '--fill': `${crisp}%` } as React.CSSProperties} onChange={e => set('crisp', e.target.value)} />
        </label>
      </>}
      <div className="grid grid-cols-5 gap-1.5">
        {Object.entries(CLASSIC).map(([k, g]) => <button key={k} type="button" aria-pressed={paper === k} onClick={() => set('theme', k)} className={`${swatch(paper === k)} h-9 truncate px-1 text-xs`} style={{ background: g.bg, color: g.fg }}>{t(g.name)}</button>)}
        <button type="button" aria-pressed={paper === 'own'} onClick={() => set('theme', 'own')} title={t('Mes couleurs')} aria-label={t('Mes couleurs')} className={`${swatch(paper === 'own')} h-9`} style={{ background: bg, color: fg }}><Palette size={16} /></button>
      </div>
      {paper === 'own' && (
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2 text-xs">
          <label className="inline-flex items-center gap-2"><input type="color" value={page.bg} onChange={e => set('own', `${e.target.value},${page.fg}`)} className="h-8 w-10 cursor-pointer rounded bg-transparent" />{t('Page')}</label>
          <label className="inline-flex items-center gap-2"><input type="color" value={page.fg} onChange={e => set('own', `${page.bg},${e.target.value}`)} className="h-8 w-10 cursor-pointer rounded bg-transparent" />{t('Encre')}</label>
          {contrast(page.bg, page.fg) < 4 && <span className="basis-full text-amber-300">{t('Ces deux couleurs sont proches : le texte sera difficile à lire.')}</span>}
        </div>
      )}
    </section>
  )
}
