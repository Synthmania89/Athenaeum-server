import { AudioLines, Moon, Pause, Play, SkipBack, SkipForward, X } from 'lucide-react'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { languageName } from '../components/About'
import { t } from '../i18n'
import { savePref } from '../userPrefs'
import { hush, say, useVoices, voicesFor } from './speech'

export interface Piece { text: string; /** The chapter and the sentence in it. */ part: number; n: number }
/** What a reader gives to the voice, sentence after sentence. */
export interface AloudSource { first: () => Promise<Piece | null>; next: (p: Piece) => Promise<Piece | null>; prev: (p: Piece) => Promise<Piece | null>; /** Puts the sentence on the screen, and shows it. */ show: (p: Piece) => Promise<void>; /** The voice is at this letter. */ word?: (p: Piece, at: number) => void; clear: () => void
  /** The voice that the book brings (EPUB 3), when it has one: plays the piece; false when this one is not said. `use`: whether it is the one that is chosen. */
  own?: { has: boolean; use: { current: boolean }; play: (p: Piece, rate: number, done: (ok: boolean) => void) => boolean; hush: () => void } }

const pref = (k: string, d: string) => { try { return localStorage.getItem(k) ?? d } catch { return d } }
export const RATES = [.7, .8, .9, 1, 1.1, 1.25, 1.5, 1.75, 2]

export function useAloud(source: AloudSource, lang: string | null) {
  const [state, setState] = useState<'off' | 'on' | 'paused'>('off'), [failed, setFailed] = useState(false)
  const all = useVoices(), key = `ath.aloud.voice.${lang?.slice(0, 2).toLowerCase() ?? 'any'}`
  const [voice, setVoiceState] = useState(() => pref(key, '')), [rate, setRateState] = useState(() => Number(pref('ath.aloud.rate', '1')) || 1), [until, setUntil] = useState<number | null>(null)
  const at = useRef<Piece | null>(null), run = useRef(0), o = useRef({ voice, rate, until }); o.current = { voice, rate, until }
  useEffect(() => setVoiceState(pref(key, '')), [key])
  // The narrator that comes with the book is heard first, until somebody prefers another voice.
  const [own, setOwn] = useState(() => pref('ath.aloud.own', 'true') !== 'false'), mine0 = !!source.own?.has && own
  if (source.own) source.own.use.current = mine0
  const quiet = useCallback(() => { hush(); source.own?.hush() }, [source])

  const stop = useCallback(() => { run.current++; quiet(); at.current = null; source.clear(); setState('off'); setUntil(null) }, [source, quiet])
  const speak = useCallback(async (p: Piece | null) => {
    const mine = ++run.current; quiet()
    if (!p) { stop(); return }
    at.current = p; setState('on'); setFailed(false)
    await source.show(p)
    if (mine !== run.current) return
    // Whoever listens is there: the time counts, although nobody touches the screen.
    window.dispatchEvent(new Event('ath:turned'))
    const said = (ok: boolean) => {
      if (mine !== run.current) return
      if (!ok) { setFailed(true); setState('paused'); return }
      if (o.current.until != null && Date.now() >= o.current.until) { setUntil(null); setState('paused'); return }
      void source.next(p).then(n => { if (mine === run.current) void speak(n) })
    }
    if (source.own?.use.current && source.own.play(p, o.current.rate, said)) return
    say(p.text, { voice: o.current.voice || null, lang, rate: o.current.rate }, said, source.word && (x => source.word!(p, x)))
  }, [source, lang, stop, quiet])
  const start = useCallback((from?: Piece | null) => { setState('on'); void (from ? Promise.resolve(from) : source.first()).then(p => (p ? speak(p) : stop())) }, [source, speak, stop])
  const pause = useCallback(() => { run.current++; quiet(); setState('paused') }, [quiet])
  const toggle = useCallback(() => { if (state === 'on') pause(); else start(at.current) }, [state, pause, start])
  const step = useCallback((by: 1 | -1) => { const p = at.current; if (p) void (by > 0 ? source.next(p) : source.prev(p)).then(n => { if (n) void speak(n) }) }, [source, speak])
  useEffect(() => () => { run.current++; quiet() }, [quiet])
  // The screen stays on while the voice goes: the page follows it.
  useEffect(() => {
    if (state !== 'on') return
    let lock: { release: () => Promise<void> } | null = null, gone = false
    void (navigator as unknown as { wakeLock?: { request: (k: string) => Promise<{ release: () => Promise<void> }> } }).wakeLock?.request('screen').then(l => { if (gone) void l.release(); else lock = l }).catch(() => {})
    return () => { gone = true; void lock?.release().catch(() => {}) }
  }, [state])
  const again = () => { if (state === 'on' && at.current) void speak(at.current) }
  const setVoice = (v: string) => {
    if (source.own?.has && (v === 'book') !== own) { savePref('ath.aloud.own', String(v === 'book')); setOwn(v === 'book'); source.own.use.current = v === 'book'; at.current = null; if (v !== 'book') { o.current.voice = v; setVoiceState(v); savePref(key, v) } if (state === 'on') start(null); return }
    setVoiceState(v); o.current.voice = v; savePref(key, v); again() }
  const setRate = (r: number) => { setRateState(r); o.current.rate = r; savePref('ath.aloud.rate', String(r)); again() }
  const mine = useMemo(() => voicesFor(all, lang), [all, lang])
  return { state, failed, start, stop, pause, toggle, step, speak, voices: mine.length ? mine : all, voice: mine0 ? 'book' : voice, own: !!source.own?.has, setVoice, rate, setRate, until, setUntil }
}
export type Aloud = ReturnType<typeof useAloud>

/** The voice, under the page: what it says is lit in the text. */
export function AloudBar({ aloud, lang }: { aloud: Aloud; lang: string | null }) {
  const [more, setMore] = useState(false)
  if (aloud.state === 'off') return null
  const b = 'grid h-9 w-9 shrink-0 place-items-center rounded-full hover:bg-white/12'
  const left = aloud.until ? Math.max(1, Math.round((aloud.until - Date.now()) / 60_000)) : null
  return (
    <div className="aloud glass text-fg" role="group" aria-label={t('Lecture à voix haute')}>
      {more && (
        <div className="aloud-more">
          <label><span className="label">{t('Voix')}{lang && <small className="ms-1.5 font-normal text-dim">{languageName(lang)}</small>}</span>
            <select className="input h-9 text-sm" value={aloud.voice} onChange={e => aloud.setVoice(e.target.value)}>{aloud.own && <option value="book">{t('Le narrateur du livre')}</option>}<option value="">{t('Celle de l’appareil')}</option>{aloud.voices.map(v => <option key={v.id} value={v.id}>{v.name}{v.here ? '' : ` (${t('en ligne')})`}</option>)}</select></label>
          <div><span className="label">{t('S’arrêter dans')}</span><div className="flex flex-wrap gap-1.5">{[0, 10, 20, 30, 45, 60].map(m => <button key={m} className={`chip fopt ${(m === 0 ? !left : left != null && Math.abs(left - m) < 1) ? 'chip-accent' : ''}`} onClick={() => aloud.setUntil(m ? Date.now() + m * 60_000 : null)}>{m ? t('{n} min', { n: m }) : t('Jamais')}</button>)}</div></div>
          {aloud.failed && <p className="text-xs text-amber-300">{t('Cette voix ne répond pas. Essayez-en une autre.')}</p>}
        </div>
      )}
      <div className="flex items-center gap-1">
        <button className={b} onClick={() => aloud.step(-1)} title={t('Phrase précédente')} aria-label={t('Phrase précédente')}><SkipBack size={17} /></button>
        <button className="btn btn-primary btn-icon h-10 w-10 shrink-0" onClick={aloud.toggle} aria-label={aloud.state === 'on' ? t('Pause') : t('Lecture')}>{aloud.state === 'on' ? <Pause size={19} /> : <Play size={19} />}</button>
        <button className={b} onClick={() => aloud.step(1)} title={t('Phrase suivante')} aria-label={t('Phrase suivante')}><SkipForward size={17} /></button>
        <select className="h-8 rounded-lg border border-white/15 bg-transparent px-1.5 text-xs" value={aloud.rate} aria-label={t('Vitesse')} title={t('Vitesse')} onChange={e => aloud.setRate(Number(e.target.value))}>{RATES.map(r => <option key={r} value={r} className="bg-[var(--surface)] text-fg">{r}×</option>)}</select>
        <button className={`${b} ${more ? 'text-accent' : ''}`} aria-expanded={more} onClick={() => setMore(v => !v)} title={t('Voix et minuterie')} aria-label={t('Voix et minuterie')}>{left ? <span className="flex items-center gap-0.5 text-[.68rem] font-bold"><Moon size={12} />{left}</span> : <AudioLines size={18} />}</button>
        <button className={b} onClick={aloud.stop} title={t('Arrêter')} aria-label={t('Arrêter')}><X size={17} /></button>
      </div>
    </div>
  )
}
