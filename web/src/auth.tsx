import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, Check, KeyRound, LogIn, MonitorSmartphone, UserPlus, UsersRound } from 'lucide-react'
import { createContext, lazy, Suspense, useContext, useEffect, useState, type FormEvent, type ReactNode } from 'react'
import { api, ApiError, type AuthState, type Me, type Right } from './api'
import { setTitleOrder } from './titles'
import { getLang, t } from './i18n'
import { hydrate } from './userPrefs'
import { offlineState, startOffline } from './offline'
import { openPlaces } from './places'
import { sendPlaces, syncPlaces } from './progress'
import { OwlFace } from './components/Avatar'
import { Coffee } from './components/Coffee'
import { Spinner } from './components/Modal'
import { codeFromAddress, QuickSignInForm } from './components/QuickSignIn'
import { isPhoto, parseOwl } from './owls'
import { LogoMark, Owl, setServerDefaultLogo, SiteName, Wordmark, type OwlPose } from './components/Logo'
import { SignInScene } from './components/SignInScene'
import { LanguagePicker } from './components/LanguagePicker'
import { setServerDefaultFont } from './fonts'
import { setServerDefaultTheme } from './theme'

import { loadWords, bindMe, goTo } from './ext'

const SetupWizard = lazy(() => import('./pages/Wizard'))
export const WIZARD_KEY = 'ath.wizard'
const wizardPending = () => { try { return sessionStorage.getItem(WIZARD_KEY) === '1' } catch { return false } }

/** Custom CSS from the admin settings, last in <head> so it wins; on the login page too. */
function useCustomCss(version: string | null | undefined) {
  useEffect(() => {
    const id = 'ath-custom-css'
    document.getElementById(id)?.remove()
    if (!version) return
    const link = document.createElement('link')
    link.id = id; link.rel = 'stylesheet'; link.href = `api/branding/css?v=${version}`
    document.head.appendChild(link)
  }, [version])
}

/** JS and CSS that plugins add to every page (themes, tweaks). */
let assetsLoaded = false
function loadPluginAssets() {
  if (assetsLoaded) return
  assetsLoaded = true
  void api.get<{ type: string; url: string }[]>('api/plugins/client').then(async list => {
    // The words first: a script says its name as soon as it runs.
    await Promise.all(list.filter(a => a.type === 'words').map(a => loadWords(a.url).catch(() => {})))
    for (const a of list) {
      if (a.type === 'css') { const l = document.createElement('link'); l.rel = 'stylesheet'; l.href = a.url; document.head.appendChild(l) }
      else if (a.type === 'js') { const sc = document.createElement('script'); sc.src = a.url; sc.defer = true; document.head.appendChild(sc) }
    }
  }).catch(() => { assetsLoaded = false })
}

const MeCtx = createContext<Me | null>(null)
export const useMe = () => useContext(MeCtx)!
/** May whoever is here do that? The server decides in the end; this is for what buttons to show. */
export const useMay = () => { const me = useMe(); return (right: Right) => me.isAdmin || (me.rights ?? ['download', 'ask']).includes(right) }

/**
 * A fresh server shows the setup page (create the administrator), otherwise the
 * login page. A portal session (a cookie signed with the same key) signs in by itself.
 */
export { Center, Brand }

/** "/invitation/…" and "/mot-de-passe/…": from a link in a letter or a message. */
const asked = (() => { const m = /\/(invitation|mot-de-passe)\/([0-9a-f]{48})\/?$/.exec(location.pathname); return m ? { kind: m[1], code: m[2] } : null })()
/** The address without what was in the link: it is of no use twice. */
const home = () => window.history.replaceState(null, '', document.baseURI)

export function AuthGate({ children }: { children: ReactNode }) {
  const qc = useQueryClient()
  const state = useQuery({ queryKey: ['auth'], queryFn: () => api.get<AuthState>('api/auth/state'), staleTime: 60_000 })
  setTitleOrder(state.data?.ui.titles)
  const me = useQuery({ queryKey: ['me'], queryFn: () => api.get<Me>('api/me'), enabled: !!state.data?.signedIn, staleTime: 300_000 })

  useEffect(() => {
    const onUnauthorized = () => { void qc.invalidateQueries({ queryKey: ['auth'] }) }
    window.addEventListener('ath:unauthorized', onUnauthorized)
    return () => window.removeEventListener('ath:unauthorized', onUnauthorized)
  }, [qc])

  useEffect(() => { setServerDefaultFont(state.data?.ui?.font); setServerDefaultTheme(state.data?.ui?.theme); setServerDefaultLogo(state.data?.ui?.logo) }, [state.data])
  useEffect(() => { if (state.data?.siteName) document.title = state.data.siteName }, [state.data?.siteName])
  useCustomCss(state.data?.ui?.css)
  useEffect(() => { if (me.data) { bindMe(me.data); loadPluginAssets() } }, [me.data])

  // The account's settings (theme, font, language, reader, player) apply in every browser.
  useEffect(() => { if (me.data) hydrate(me.data) }, [me.data])
  // Books kept on the phone, and the places read without the server.
  const user = me.data?.id
  useEffect(() => {
    if (!user) return
    const back = () => { void syncPlaces(qc, user).then(() => qc.invalidateQueries()) }
    const network = () => { if (!offlineState().offline) void sendPlaces(qc) }
    openPlaces(user)
    const h = window.setTimeout(() => void syncPlaces(qc, user), 1500)
    window.addEventListener('ath:online', back); window.addEventListener('online', network)
    return () => { window.clearTimeout(h); window.removeEventListener('ath:online', back); window.removeEventListener('online', network) }
  }, [user, qc])
  useEffect(() => { if (me.data) startOffline(me.data) }, [me.data])
  // In: the link has done its work.
  useEffect(() => { if (me.data && asked) { home(); goTo('/') } }, [me.data])

  if (state.isLoading) return <Spinner />
  if (state.error) return <Center><Owl pose="asleep" size={200} className="mb-4" /><p className="text-center text-dim">{t('Serveur injoignable : {msg}', { msg: (state.error as Error).message })}</p></Center>
  if (state.data?.setupRequired) return <Setup siteName={state.data.siteName} />
  // A link that was sent: it is followed whoever is signed in.
  const link = asked && !state.data?.signedIn ? asked : null
  if (link) return link.kind === 'invitation' ? <Invited code={link.code} siteName={state.data?.siteName ?? 'Athenaeum'} /> : <NewPassword code={link.code} />
  if (!state.data?.signedIn) return <Login siteName={state.data?.siteName ?? 'Athenaeum'} portal={state.data?.portal ?? null} quick={state.data?.quick !== false} single={state.data?.single ?? null} forgot={state.data?.forgot ?? false} />
  if (!me.data) return <Spinner />
  // First start: the wizard goes on after the administrator account exists.
  if (me.data.isAdmin && wizardPending()) return <MeCtx.Provider value={me.data}><Suspense fallback={<Spinner />}><SetupWizard /></Suspense></MeCtx.Provider>
  return <MeCtx.Provider value={me.data}>{children}</MeCtx.Provider>
}

/** In the Windows, Linux and Android apps (window.AthenaeumApp): the way out of the login page of the wrong server. */
function ChangeServer() {
  const app = (window as unknown as { AthenaeumApp?: { changeServer?: () => void } }).AthenaeumApp
  return app?.changeServer ? <button type="button" className="btn btn-ghost w-full" onClick={() => app.changeServer!()}>{t('Changer de serveur')}</button> : null
}

const WindowLight = () => { const qc = useQueryClient(); return <SignInScene scene={qc.getQueryData<AuthState>(['auth'])?.ui.scene} /> }

function Center({ children, coffee }: { children: ReactNode; coffee?: boolean }) {
  return (
    <div className="flex min-h-full items-center justify-center p-6">
      <WindowLight />
      <div className="w-full max-w-md">
        <div className="surface p-8 !shadow-2xl fade-in">{children}</div>
        <div className="mt-4"><LanguagePicker compact /></div>
        {coffee && <Coffee className="mt-14" />}
      </div>
    </div>
  )
}

function Brand({ siteName, subtitle, owl }: { siteName: string; subtitle: string; owl?: OwlPose }) {
  return (
    <div className="mb-8 text-center">
      {owl ? <Owl pose={owl} size={170} className="mb-3" /> : <LogoMark size={168} className="owl-float mx-auto mb-3" />}
      <h1 className="text-3xl">{siteName.trim().toLowerCase() === 'athenaeum' ? <Wordmark height={84} className="mx-auto" /> : <SiteName name={siteName} />}</h1>
      <p className="mt-2 text-sm text-dim">{subtitle}</p>
    </div>
  )
}

function useSubmit(url: string) {
  const qc = useQueryClient()
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const submit = async (body: unknown) => {
    setBusy(true); setError(null)
    try { await api.post(url, body); await qc.invalidateQueries({ queryKey: ['auth'] }) }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur réseau')) }
    finally { setBusy(false) }
  }
  return { submit, error, busy, clear: () => setError(null) }
}

interface Profile { id: number; name: string; avatar: string | null }
const LAST = 'ath.lastProfile'

function Face({ p, size }: { p: Profile; size: number }) {
  return isPhoto(p.avatar)
    ? <img src={`api/auth/profiles/${p.id}/avatar?v=${p.avatar}`} alt="" className="rounded-full object-cover" style={{ width: size, height: size }} />
    : <OwlFace owl={parseOwl(p.avatar)} size={size} />
}

/**
 * Sign-in: everyone's picture, pick yours, type your password. Members of a portal use their
 * portal password here. With the list off (admin setting) or empty, a plain name and password form.
 */
function Login({ siteName, portal, quick, single, forgot }: { siteName: string; portal: { url: string; name: string } | null; quick: boolean; single: { name: string } | null; forgot: boolean }) {
  const qc = useQueryClient()
  const [given] = useState(codeFromAddress)
  const profiles = useQuery({ queryKey: ['auth', 'profiles'], queryFn: () => api.get<Profile[]>('api/auth/profiles').catch(() => [] as Profile[]), staleTime: 60_000 })
  const [who, setWho] = useState<Profile | 'other' | 'quick' | 'forgot' | null>(given && quick ? 'quick' : null)
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [find, setFind] = useState('')
  const { submit, error, busy, clear } = useSubmit('api/auth/login')
  const portalName = portal ? portal.name : ''
  if (profiles.isLoading) return <Spinner />

  const last = (() => { try { return Number(localStorage.getItem(LAST)) } catch { return 0 } })()
  // Whoever used this device last comes first.
  const all = [...(profiles.data ?? [])].sort((a, b) => Number(b.id === last) - Number(a.id === last))
  const shown = all.filter(p => p.name.toLowerCase().includes(find.trim().toLowerCase()))
  const pick = (p: Profile | 'other' | 'quick' | 'forgot') => { clear(); setPassword(''); setWho(p) }
  const signIn = (e: FormEvent) => {
    e.preventDefault()
    const name = who && typeof who === 'object' ? who.name : username
    try { if (who && typeof who === 'object') localStorage.setItem(LAST, String(who.id)) } catch { /* private mode */ }
    void submit({ username: name, password })
  }
  const portalText = portalName ? t('Se connecter par {name}', { name: portalName }) : t('Se connecter par le portail')
  const portalLink = portal && <a href={portal.url} className="btn btn-ghost mt-3 w-full">{portalText}</a>

  if (who === 'quick') return (
    <Center>
      <QuickSignInForm first={given} onDone={() => void qc.invalidateQueries({ queryKey: ['auth'] })} back={<button className="btn btn-ghost w-full" onClick={() => setWho(null)}><ArrowLeft size={17} />{t('Retour')}</button>} />
    </Center>
  )
  if (who === 'forgot') return <Forgot first={username} onBack={() => setWho(all.length ? null : 'other')} />
  // The one account of the house; what went wrong on the way back is said here.
  const singleButton = single && <a href={`api/auth/oidc?to=${encodeURIComponent(location.pathname === new URL(document.baseURI).pathname ? '/' : '/' + location.pathname.slice(new URL(document.baseURI).pathname.length) + location.search.replace(/[?&]signin=[^&]*/, ''))}`} className="btn btn-ghost w-full"><UsersRound size={17} />{single.name ? t('Se connecter avec {name}', { name: single.name }) : t('Se connecter avec le compte unique')}</a>
  const wrong = new URLSearchParams(location.search).get('signin'), wrongLine = wrong && <p className="mb-4 rounded-xl bg-red-500/15 px-4 py-2.5 text-center text-sm" role="alert">{t(wrong)}</p>
  const quickButton = quick && <button type="button" className="btn btn-ghost w-full" onClick={() => pick('quick')}><MonitorSmartphone size={17} />{t('Connexion rapide')}</button>

  if (all.length > 0 && who === null) {
    return (
      <div className="flex min-h-full flex-col items-center px-5 py-10 fade-in sm:justify-center">
        <WindowLight />
        <LogoMark size={132} className="owl-float mb-3" />
        <h1 className="text-3xl">{siteName.trim().toLowerCase() === 'athenaeum' ? <Wordmark height={72} className="mx-auto" /> : <SiteName name={siteName} />}</h1>
        <h2 className="mb-7 mt-7 text-[1.7rem] font-bold tracking-[-.015em]">{t('Qui lit aujourd\'hui ?')}</h2>
        {all.length > 18 && <input className="input mb-6 max-w-xs" value={find} onChange={e => setFind(e.target.value)} placeholder={t('Chercher un nom')} aria-label={t('Chercher un nom')} />}
        <ul className="flex max-w-5xl flex-wrap justify-center gap-x-3 gap-y-5 sm:gap-x-6 sm:gap-y-7">
          {shown.map(p => (
            <li key={p.id}>
              <button onClick={() => pick(p)} className="group w-[6.6rem] text-center sm:w-32">
                <span className="mx-auto block w-fit rounded-full ring-4 ring-transparent transition group-hover:ring-[var(--accent)] group-focus-visible:ring-[var(--accent)]"><Face p={p} size={96} /></span>
                <span className="mt-2.5 line-clamp-2 text-[.95rem] font-medium leading-tight text-fg [overflow-wrap:anywhere] group-hover:text-accent">{p.name}</span>
              </button>
            </li>
          ))}
        </ul>
        {shown.length === 0 && <p className="text-dim">{t('Aucun membre ne porte ce nom.')}</p>}
        <div className="mt-9 w-full max-w-xs space-y-3">
          {wrongLine}{singleButton}
          <button className="btn btn-ghost w-full" onClick={() => pick('other')}>{t('Taper mon nom')}</button>
          {quickButton}
          {portal && <a href={portal.url} className="btn btn-ghost w-full">{portalText}</a>}
          <ChangeServer />
          <LanguagePicker compact />
        </div>
        <Coffee className="mt-16" />
      </div>
    )
  }

  const picked = who && typeof who === 'object' ? who : null
  return (
    <Center coffee={!picked}>
      {picked ? (
        <div className="mb-6 flex flex-col items-center text-center"><Face p={picked} size={120} /><h1 className="mt-4 text-2xl font-bold [overflow-wrap:anywhere]">{picked.name}</h1></div>
      ) : <Brand siteName={siteName} subtitle={t('Connexion')} />}
      <form onSubmit={signIn} className="space-y-4">
        {picked
          ? <input type="text" autoComplete="username" value={picked.name} readOnly hidden />
          : <div><label className="label" htmlFor="login-name">{t('Utilisateur')}</label><input id="login-name" className="input" autoFocus autoComplete="username" value={username} onChange={e => setUsername(e.target.value)} /></div>}
        <div><label className="label" htmlFor="login-password">{t('Mot de passe')}</label><input id="login-password" key={picked?.id ?? 0} className="input" type="password" autoFocus={!!picked} autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} /></div>
        {error && <p className="text-sm text-red-400" role="alert">{error}</p>}
        <button className="btn btn-primary w-full" disabled={busy || !password || (!picked && !username)}><LogIn size={18} />{t('Se connecter')}</button>
      </form>
      {forgot && <button type="button" className="mt-3 block w-full text-center text-sm text-dim hover:text-fg" onClick={() => { if (picked) setUsername(picked.name); pick('forgot') }}>{t('Mot de passe oublié ?')}</button>}
      {!picked && <div className="mt-3 space-y-3">{wrongLine}{singleButton}{quickButton}</div>}
      {portalLink}
      {all.length === 0 && <div className="mt-3"><ChangeServer /></div>}
      {all.length > 0 && <button className="btn btn-ghost mt-3 w-full" onClick={() => { clear(); setWho(null) }}><ArrowLeft size={17} />{t('Choisir une autre personne')}</button>}
    </Center>
  )
}

/** Whoever forgot their password: a link goes to the address of the account. The answer is the same for everybody. */
function Forgot({ first, onBack }: { first: string; onBack: () => void }) {
  const [who, setWho] = useState(first), [sent, setSent] = useState(false), [error, setError] = useState<string | null>(null)
  const ask = async (e: FormEvent) => { e.preventDefault(); setError(null); try { await api.post('api/auth/forgot', { who, language: getLang() }); setSent(true) } catch (x) { setError(x instanceof ApiError ? x.message : t('Erreur réseau')) } }
  return (
    <Center>
      <h1 className="mb-2 text-2xl font-bold">{t('Mot de passe oublié')}</h1>
      {sent ? <p className="mb-6 flex gap-3 leading-relaxed text-dim"><Check className="mt-0.5 shrink-0 text-accent" />{t('Si ce compte existe et a une adresse, un lien vient de partir. Il est bon une heure.')}</p> : (
        <form onSubmit={e => void ask(e)} className="mb-3 space-y-4"><p className="text-sm text-dim">{t('Un lien est envoyé à l\'adresse du compte. Sans adresse, demandez à l\'administrateur.')}</p>
          <div><label className="label" htmlFor="forgot-name">{t('Nom ou courriel')}</label><input id="forgot-name" className="input" autoFocus autoComplete="username" value={who} onChange={e => setWho(e.target.value)} /></div>
          {error && <p className="text-sm text-red-400" role="alert">{error}</p>}<button className="btn btn-primary w-full" disabled={who.trim().length < 2}>{t('Envoyer le lien')}</button></form>)}
      <button className="btn btn-ghost w-full" onClick={onBack}><ArrowLeft size={17} />{t('Retour')}</button>
    </Center>
  )
}

function NewPassword({ code }: { code: string }) {
  const [password, setPassword] = useState(''), { submit, error, busy } = useSubmit('api/auth/reset')
  return (
    <Center>
      <h1 className="mb-4 text-2xl font-bold">{t('Choisir un nouveau mot de passe')}</h1>
      <form className="space-y-4" onSubmit={e => { e.preventDefault(); void submit({ code, password }).then(() => { if (!error) home() }) }}>
        <div><label className="label" htmlFor="new-password">{t('Nouveau mot de passe')}</label><input id="new-password" className="input" type="password" autoFocus autoComplete="new-password" value={password} onChange={e => setPassword(e.target.value)} /></div>
        {error && <p className="text-sm text-red-400" role="alert">{error}</p>}
        <button className="btn btn-primary w-full" disabled={busy || password.length < 6}><KeyRound size={17} />{t('Enregistrer')}</button>
      </form>
      <a href="./" className="btn btn-ghost mt-3 w-full">{t('Aller à la connexion')}</a>
    </Center>
  )
}

/** Somebody follows an invitation: a name, a password, and they are in. */
function Invited({ code, siteName }: { code: string; siteName: string }) {
  const { data, error: gone } = useQuery({ queryKey: ['invite', code], queryFn: () => api.get<{ by: string; site: string }>(`api/auth/invite/${code}`), retry: false })
  const [username, setUsername] = useState(''), [password, setPassword] = useState(''), { submit, error, busy } = useSubmit('api/auth/invite')
  if (gone) return <Center><Owl pose="oops" size={180} className="mx-auto mb-4" /><p className="mb-5 text-center text-dim">{gone.message}</p><a href="./" className="btn btn-ghost w-full">{t('Aller à la connexion')}</a></Center>
  if (!data) return <Spinner />
  return (
    <Center>
      <Brand siteName={siteName} subtitle={t('{name} vous invite dans sa bibliothèque.', { name: data.by })} />
      <form className="space-y-4" onSubmit={e => { e.preventDefault(); void submit({ code, username, password }) }}>
        <div><label className="label" htmlFor="inv-name">{t('Votre nom')}</label><input id="inv-name" className="input" autoFocus autoComplete="username" maxLength={60} value={username} onChange={e => setUsername(e.target.value)} /></div>
        <div><label className="label" htmlFor="inv-pass">{t('Votre mot de passe')}</label><input id="inv-pass" className="input" type="password" autoComplete="new-password" value={password} onChange={e => setPassword(e.target.value)} /><p className="mt-1 text-xs text-dim">{t('6 caractères au moins.')}</p></div>
        {error && <p className="text-sm text-red-400" role="alert">{error}</p>}
        <button className="btn btn-primary w-full" disabled={busy || username.trim().length < 2 || password.length < 6}><UserPlus size={17} />{t('Entrer')}</button>
      </form>
    </Center>
  )
}

function Setup({ siteName }: { siteName: string }) {
  const [step, setStep] = useState(0)
  const [server, setServer] = useState(siteName)
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const { submit, error, busy } = useSubmit('api/auth/setup')
  const mismatch = confirm.length > 0 && confirm !== password
  const create = async (e: FormEvent) => {
    e.preventDefault()
    try { sessionStorage.setItem(WIZARD_KEY, '1') } catch { /* private mode */ }
    await submit({ username, password, serverName: server.trim() || 'Athenaeum' })
  }
  return (
    <Center>
      <Steps current={step} />
      {step === 0 ? (
        <>
          <Brand siteName="Athenaeum" subtitle={t('Bienvenue ! Configurons votre serveur.')} />
          <p className="mb-4 text-sm leading-relaxed text-dim">
            {t('Athenaeum Server réunit BD, mangas, livres, livres audio et podcasts. Quelques étapes : la langue, le compte administrateur, vos bibliothèques et les métadonnées.')}
          </p>
          <label className="label">{t('Langue de l\'interface')}</label>
          <div className="mb-6"><LanguagePicker /></div>
          <button className="btn btn-primary w-full" onClick={() => setStep(1)}>{t('Suivant')}</button>
        </>
      ) : (
        <>
          <Brand siteName={server || 'Athenaeum'} subtitle={t('Votre serveur et le compte administrateur')} />
          <form onSubmit={e => void create(e)} className="space-y-4">
            <div><label className="label">{t('Nom du serveur')}</label><input className="input" value={server} onChange={e => setServer(e.target.value)} placeholder="Athenaeum" />
              <p className="mt-1 text-xs text-dim">{t('Affiché sur la page de connexion. Modifiable plus tard dans les réglages.')}</p></div>
            <div><label className="label">{t('Nom d\'utilisateur')}</label><input className="input" autoFocus value={username} onChange={e => setUsername(e.target.value)} /></div>
            <div><label className="label">{t('Mot de passe')}</label><input className="input" type="password" autoComplete="new-password" value={password} onChange={e => setPassword(e.target.value)} /></div>
            <div><label className="label">{t('Confirmer')}</label><input className="input" type="password" autoComplete="new-password" value={confirm} onChange={e => setConfirm(e.target.value)} /></div>
            {mismatch && <p className="text-sm text-red-400">{t('Les mots de passe ne correspondent pas.')}</p>}
            {error && <p className="text-sm text-red-400">{error}</p>}
            <div className="flex gap-2">
              <button type="button" className="btn btn-ghost" onClick={() => setStep(0)}>{t('Retour')}</button>
              <button className="btn btn-primary flex-1" disabled={busy || username.trim().length < 2 || password.length < 6 || password !== confirm}>{t('Suivant')}</button>
            </div>
          </form>
        </>
      )}
    </Center>
  )
}

/** Progress dots of the first-start wizard (shared with the steps that follow sign-in). */
export function Steps({ current }: { current: number }) {
  const names = [t('Langue'), t('Compte'), t('Bibliothèques'), t('Métadonnées'), t('Terminé')]
  return (
    <div className="mb-6 flex items-center justify-center gap-1.5">
      {names.map((n, i) => (
        <div key={n} className="flex items-center gap-1.5" title={n}>
          <span className={`h-2 rounded-full transition-all ${i === current ? 'w-6 bg-accent' : i < current ? 'w-2 bg-accent/60' : 'w-2 bg-fg/20'}`} />
        </div>
      ))}
    </div>
  )
}
