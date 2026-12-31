import { BookOpen, Download, Minus, MonitorSmartphone, Plus, RectangleVertical, Scroll } from 'lucide-react'
import type { ReactNode } from 'react'
import { AddFont } from '../components/FontPicker'
import { Fold } from '../components/Fold'
import type { OwnFont } from '../fonts'
import { t } from '../i18n'
import { FACES, FONT_FILES, type Face } from './faces'
import { SoundToggle } from './Reader'
import { PaperPanel, type Look } from './PaperPanel'
import { PLAIN, TAPS, type Taps, type Typeset } from './typeset'

export type Spread = 'single' | 'double' | 'auto'

/** One of a few, in small buttons. */
function Few<T extends string>({ label, value, options, onPick }: { label: string; value: T; options: [T, ReactNode][]; onPick: (v: T) => void }) {
  return <div><div className="label">{label}</div><div className="read-few" role="radiogroup" aria-label={label}>{options.map(([v, name]) => <button key={v} type="button" role="radio" aria-checked={v === value} onClick={() => onPick(v)}>{name}</button>)}</div></div>
}
export function TapChoice({ taps, setTaps }: { taps: Taps; setTaps: (t: Taps) => void }) {
  return <div><div className="label">{t('Où toucher pour tourner la page')}</div><div className="read-taps" role="radiogroup" aria-label={t('Où toucher pour tourner la page')}>{TAPS.map(([k, name, what]) => <button key={k} type="button" role="radio" aria-checked={taps === k} data-taps={k} title={t(what)} onClick={() => setTaps(k)}><i aria-hidden /><span>{t(name)}</span></button>)}</div></div>
}

/** How a text is read: the paper first, then the letters, then how they are set. What is seldom changed stays folded. */
export function TextSettings({ paper, size, setSize, face, setFace, owns, leading, setLeading, spread, setSpread, set, change, taps, setTaps, file }: {
  /** Null: what is drawn has no other colours than its own. */
  paper: Look | null; size: number; setSize: (n: number) => void; face: string; setFace: (f: string) => void; owns: OwnFont[]; leading: string; setLeading: (v: string) => void
  spread: Spread; setSpread: (s: Spread) => void; set: Typeset; change: (x: Partial<Typeset>) => void; taps: Taps; setTaps: (t: Taps) => void; file: string
}) {
  const steps = (k: 'letter' | 'word' | 'para' | 'indent', label: string, of: string[]) => <Few label={label} value={set[k]} options={[['', t('Du livre')], ...of.map((v, n) => [v, n === 0 && v === '0' ? t('Aucun') : ['S', 'M', 'L', 'XL'][v === '0' ? 0 : of[0] === '0' ? n - 1 : n]] as [string, string])]} onPick={v => change({ [k]: v })} />
  const own = JSON.stringify(set) !== JSON.stringify({ ...PLAIN, flow: set.flow, margin: set.margin })
  return (
    <div className="space-y-5 p-2 text-sm">
      <style>{FONT_FILES}</style>
      {paper && <PaperPanel look={paper} />}
      <div className="grid grid-cols-2 gap-3">
        <div><div className="label">{t('Taille du texte')}</div><div className="flex items-center gap-1 rounded-xl bg-white/8 p-1">
          <button className="btn btn-icon h-8 w-8" onClick={() => setSize(Math.max(60, size - 10))} aria-label={t('Plus petit')}><Minus size={15} /></button><div className="flex-1 text-center tabular-nums">{size} %</div><button className="btn btn-icon h-8 w-8" onClick={() => setSize(Math.min(260, size + 10))} aria-label={t('Plus grand')}><Plus size={15} /></button></div></div>
        <Few label={t('Interligne')} value={leading} options={['1.3', '1.6', '1.8', '2.1'].map(v => [v, v])} onPick={setLeading} />
      </div>
      <div>
        <div className="label">{t('Police')}</div>
        <div className="grid grid-cols-2 gap-1.5 sm:grid-cols-3">
          {(Object.keys(FACES) as Face[]).map(k => <button key={k} className="read-face" aria-pressed={face === k} onClick={() => setFace(k)} style={{ fontFamily: FACES[k].family ?? undefined }}>{t(FACES[k].name)}</button>)}
          {owns.map(f => <button key={f.id} className="read-face" aria-pressed={face === f.id} onClick={() => setFace(f.id)} style={{ fontFamily: `"${f.family}"` }}>{f.name}</button>)}
        </div>
        <div className="mt-2"><AddFont onAdded={setFace} small /></div>
      </div>
      <Few label={t('Pages')} value={set.flow === 'scroll' ? 'scroll' : spread} onPick={v => { if (v === 'scroll') change({ flow: 'scroll' }); else { if (set.flow === 'scroll') change({ flow: 'pages' }); setSpread(v as Spread) } }}
        options={[['single', <span key="s" title={t('Page simple')}><RectangleVertical size={15} />{t('Une')}</span>], ['double', <span key="d" title={t('Double page')}><BookOpen size={15} />{t('Deux')}</span>], ['auto', <span key="a" title={t('Auto (double en paysage)')}><MonitorSmartphone size={15} />{t('Auto')}</span>], ['scroll', <span key="c" title={t('Le texte défile sans fin')}><Scroll size={15} />{t('Défiler')}</span>]] as ['single' | 'double' | 'auto' | 'scroll', ReactNode][]} />
      <div className="fold-lines">
        <Fold id="read-set" inside title={t('Mise en page fine')} value={own ? <span className="text-accent">{t('la vôtre')}</span> : t('celle du livre')}>
          <div className="space-y-4">
            <Few label={t('Alignement')} value={set.align} options={[['', t('Du livre')], ['justify', t('Justifié')], ['start', t('À gauche')]]} onPick={v => change({ align: v })} />
            <Few label={t('Couper les mots')} value={set.hyphens} options={[['', t('Du livre')], ['auto', t('Oui')], ['none', t('Non')]]} onPick={v => change({ hyphens: v })} />
            <Few label={t('Marges')} value={set.margin} options={[['narrow', t('Étroites')], ['normal', t('Normales')], ['wide', t('Larges')]]} onPick={v => change({ margin: v })} />
            {steps('letter', t('Espace entre les lettres'), ['.02', '.05', '.1'])}
            {steps('word', t('Espace entre les mots'), ['.08', '.16', '.3'])}
            {steps('para', t('Espace entre les paragraphes'), ['0', '.5', '1', '1.6'])}
            {steps('indent', t('Retrait de la première ligne'), ['0', '1', '1.6', '2.4'])}
            <Few label={t('Épaisseur des lettres')} value={set.bold} options={[['', t('Du livre')], ['500', t('Un peu plus')], ['600', t('Grasses')]]} onPick={v => change({ bold: v })} />
            {own && <button className="text-xs font-semibold text-accent hover:underline" onClick={() => change({ ...PLAIN, flow: set.flow, margin: 'normal' })}>{t('Revenir à la mise en page du livre')}</button>}
          </div>
        </Fold>
        <Fold id="read-hand" inside title={t('Tourner les pages')}><div className="space-y-4"><TapChoice taps={taps} setTaps={setTaps} /><SoundToggle /></div></Fold>
      </div>
      <a className="btn btn-ghost h-9 w-full text-xs" href={file} download><Download size={15} />{t('Télécharger l\'EPUB')}</a>
    </div>
  )
}
