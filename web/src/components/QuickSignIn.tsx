import { Check, MonitorSmartphone, RefreshCw } from 'lucide-react'
import { useCallback, useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { encode } from 'uqr'
import { api, ApiError } from '../api'
import { t } from '../i18n'
import { Modal } from './Modal'

/** "K7M 2QP": easier to read out loud than six in a row. */
const spaced = (code: string) => `${code.slice(0, 3)} ${code.slice(3)}`
const why = (e: unknown) => (e instanceof ApiError ? e.message : t('Erreur'))

function useCountdown(until: number | null) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => { if (!until) return; const h = window.setInterval(() => setNow(Date.now()), 500); return () => window.clearInterval(h) }, [until])
  return until ? Math.max(0, Math.ceil((until - now) / 1000)) : 0
}

function Code({ code, small }: { code: string | null; small?: boolean }) {
  return <p className={`select-all whitespace-nowrap text-center font-mono font-bold tracking-[.12em] text-fg ${small ? 'text-3xl' : 'text-4xl sm:text-5xl'}`} aria-label={code ? [...code].join(' ') : undefined}>{code ? spaced(code) : '··· ···'}</p>
}

/** A field for a code: capital letters, a space in the middle, nothing else to think about. */
function CodeField({ value, onChange, label, digits, autoFocus }: { value: string; onChange: (v: string) => void; label: string; digits?: boolean; autoFocus?: boolean }) {
  return <input className="input h-14 text-center font-mono text-2xl font-bold tracking-[.12em]" value={value.length > 3 ? spaced(value) : value} aria-label={label} autoFocus={autoFocus} placeholder={digits ? '123 456' : 'ABC 234'}
    inputMode={digits ? 'numeric' : 'text'} autoCapitalize="characters" autoComplete="one-time-code" autoCorrect="off" spellCheck={false}
    onChange={e => onChange(e.target.value.toUpperCase().replace(digits ? /[^0-9]/g : /[^0-9A-Z]/g, '').slice(0, 6))} />
}

/** Drawn as one path: dark on white whatever the theme, or cameras do not read it. */
function Qr({ text }: { text: string }) {
  const { data, size } = encode(text, { ecc: 'M', border: 2 })
  return <svg viewBox={`0 0 ${size} ${size}`} className="h-36 w-36 rounded-xl bg-white" shapeRendering="crispEdges" role="img" aria-label={t('Code QR')}><path fill="#111" d={data.flatMap((row, y) => row.map((on, x) => (on ? `M${x} ${y}h1v1h-1z` : ''))).join('')} /></svg>
}

// ------------------------------------------------------------------ account menu

/** Quick sign-in, on the device that is signed in: my code for another device, or the code that the other device shows. */
export function QuickSignInDialog({ onClose }: { onClose: () => void }) {
  const [mine, setMine] = useState<{ code: string; until: number } | null>(null)
  const [usedBy, setUsedBy] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const left = useCountdown(mine?.until ?? null)
  const ask = useCallback(async () => {
    setError(null); setUsedBy(null)
    try { const r = await api.post<{ code: string; seconds: number }>('api/me/quick/code'); setMine({ code: r.code, until: Date.now() + r.seconds * 1000 }) } catch (e) { setError(why(e)) }
  }, [])
  const asked = useRef(false)
  useEffect(() => { if (!asked.current) { asked.current = true; void ask() } }, [ask])
  const live = !!mine && left > 0 && !usedBy
  useEffect(() => {
    if (!live) return
    const h = window.setInterval(() => void api.get<{ usedBy: string | null }>('api/me/quick/code').then(r => { if (r.usedBy) setUsedBy(r.usedBy) }).catch(() => {}), 2000)
    return () => window.clearInterval(h)
  }, [live])
  // The address of this page works for the other device too, except "localhost".
  const reachable = !/^(localhost|127\.|\[::1\])/.test(location.hostname)
  const link = mine ? `${new URL('.', document.baseURI).href}#quick=${mine.code}` : ''

  return (
    <Modal title={t('Connexion rapide')} onClose={onClose}>
      <section>
        <h3 className="font-semibold">{t('Votre code')}</h3>
        <p className="mt-1 text-sm text-dim">{t('Sur l\'autre appareil, ouvrez Athenaeum, choisissez Connexion rapide et tapez ce code. Il connecte à votre compte : ne le donnez à personne.')}</p>
        {usedBy ? (
          <p className="mt-5 flex items-center justify-center gap-2 rounded-xl bg-accent-soft px-4 py-5 text-center font-semibold" role="status"><Check size={20} className="shrink-0 text-accent" />{t('Connecté : {device}', { device: usedBy })}</p>
        ) : (
          <div className="mt-5 flex flex-wrap items-center justify-center gap-x-8 gap-y-5">
            <div>
              <div className={left === 0 && mine ? 'opacity-35' : ''}><Code code={mine?.code ?? null} /></div>
              <p className="mt-2 text-center text-sm tabular-nums text-dim">{!mine ? ' ' : left > 0 ? t('Encore {m}:{s}', { m: Math.floor(left / 60), s: String(left % 60).padStart(2, '0') }) : t('Ce code n\'est plus valable.')}</p>
            </div>
            {live && reachable && <div className="text-center"><Qr text={link} /><p className="mt-1.5 text-xs text-dim">{t('ou visez avec un téléphone')}</p></div>}
          </div>
        )}
        {(usedBy || (mine && left === 0)) && <div className="mt-4 text-center"><button className="btn btn-ghost" onClick={() => void ask()}><RefreshCw size={16} />{t('Nouveau code')}</button></div>}
        {error && <p className="mt-4 text-center text-sm text-red-400" role="alert">{error}</p>}
      </section>
      <ApproveDevice />
    </Modal>
  )
}

function ApproveDevice() {
  const [code, setCode] = useState('')
  const [device, setDevice] = useState<string | null>(null)
  const [done, setDone] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const run = async (work: () => Promise<void>) => { setBusy(true); setError(null); try { await work() } catch (e) { setError(why(e)) } finally { setBusy(false) } }
  const look = (e: FormEvent) => { e.preventDefault(); void run(async () => { setDone(null); setDevice((await api.get<{ device: string }>(`api/me/quick/device/${code}`)).device) }) }
  const approve = () => run(async () => { await api.post('api/me/quick/approve', { code }); setDone(device); setDevice(null); setCode('') })
  return (
    <section className="mt-7 border-t border-line-dark pt-5">
      <h3 className="font-semibold">{t('L\'autre appareil affiche un code ?')}</h3>
      <p className="mt-1 text-sm text-dim">{t('Tapez-le ici pour connecter cet appareil à votre compte.')}</p>
      {device ? (
        <div className="mt-4 rounded-xl bg-white/5 p-4">
          <p className="font-semibold">{t('Connecter « {device} » à votre compte ?', { device })}</p>
          <p className="mt-1 text-sm text-dim">{t('Seulement si c\'est bien l\'appareil que vous avez devant vous.')}</p>
          <div className="mt-3 flex gap-2"><button className="btn btn-primary" disabled={busy} onClick={() => void approve()}><Check size={16} />{t('Connecter')}</button><button className="btn btn-ghost" disabled={busy} onClick={() => setDevice(null)}>{t('Annuler')}</button></div>
        </div>
      ) : (
        <form onSubmit={look} className="mt-4 flex gap-2">
          <CodeField digits value={code} onChange={v => { setCode(v); setError(null) }} label={t('Code affiché par l\'autre appareil')} />
          <button className="btn btn-primary h-14 px-5" disabled={busy || code.length < 6}>{t('Continuer')}</button>
        </form>
      )}
      {done && <p className="mt-3 flex items-center gap-2 text-sm" role="status"><Check size={16} className="text-accent" />{t('Connecté : {device}', { device: done })}</p>}
      {error && <p className="mt-3 text-sm text-red-400" role="alert">{error}</p>}
    </section>
  )
}

// ------------------------------------------------------------------ sign-in page

/** A code that came with the address (the QR code): "#quick=K7M2QP". Taken out of the address at once. */
export function codeFromAddress() {
  const m = /[#&]quick=([0-9A-Za-z]{6})/.exec(location.hash)
  if (m) history.replaceState(history.state, '', location.pathname + location.search)
  return m?.[1].toUpperCase() ?? null
}

/** Quick sign-in, on the new device: type the code of one's account, or show a code to approve elsewhere. */
export function QuickSignInForm({ first, onDone, back }: { first: string | null; onDone: () => void; back: ReactNode }) {
  const [code, setCode] = useState(first ?? '')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [shown, setShown] = useState<{ code: string; secret: string } | null>(null)
  const done = useRef(onDone); done.current = onDone

  const use = useCallback(async (value: string) => {
    setBusy(true); setError(null)
    try { await api.post('api/auth/quick/use', { code: value }); done.current() } catch (e) { setError(why(e)); setBusy(false) }
  }, [])
  const began = useRef(false)
  useEffect(() => { if (began.current) return; began.current = true; if (first) void use(first) }, [first, use])

  // This device's own code: asked for again when it gets too old, and watched until someone approves it.
  useEffect(() => {
    let gone = false, secret = '', timer = 0
    const tick = async () => {
      try {
        if (!secret) { const r = await api.post<{ code: string; secret: string }>('api/auth/quick'); if (gone) return; secret = r.secret; setShown(r) }
        else { const r = await api.post<{ waiting?: boolean }>('api/auth/quick/check', { secret }); if (gone) return; if (!r.waiting) { done.current(); return } }
      } catch (e) { if (gone) return; if (e instanceof ApiError && e.status === 410) secret = ''; else if (e instanceof ApiError && (e.status === 403 || e.status === 429)) return }
      if (!gone) timer = window.setTimeout(() => void tick(), 2000)
    }
    void tick()
    return () => { gone = true; window.clearTimeout(timer) }
  }, [])

  return (
    <>
      <div className="mb-6 text-center"><MonitorSmartphone size={34} className="mx-auto mb-3 text-accent" /><h1 className="text-2xl font-bold">{t('Connexion rapide')}</h1></div>
      <form onSubmit={e => { e.preventDefault(); void use(code) }}>
        <p className="mb-3 text-sm text-dim">{t('Sur un appareil déjà connecté, ouvrez le menu de votre compte, puis Connexion rapide. Tapez ici le code affiché.')}</p>
        <CodeField autoFocus={!first} value={code} onChange={v => { setCode(v); setError(null) }} label={t('Code de votre compte')} />
        {error && <p className="mt-3 text-sm text-red-400" role="alert">{error}</p>}
        <button className="btn btn-primary mt-4 w-full" disabled={busy || code.length < 6}>{t('Se connecter')}</button>
      </form>
      <div className="mt-6 border-t border-line-dark pt-5 text-center">
        <p className="mb-3 text-sm text-dim">{t('Ou, sur l\'appareil déjà connecté, tapez le code de celui-ci :')}</p>
        <Code small code={shown?.code ?? null} />
      </div>
      <div className="mt-6">{back}</div>
    </>
  )
}
