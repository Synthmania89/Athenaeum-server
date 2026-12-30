import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useRouterState } from '@tanstack/react-router'
import { BookOpen, Camera, Check, Download, Feather, History, Home as HomeIcon, KeyRound, Languages, Link2, Mail, MonitorSmartphone, Music4, Palette, Rows3, ShieldCheck, TabletSmartphone, Trash2, Type, User, UsersRound, type LucideIcon } from 'lucide-react'
import { useEffect, useState, type ReactNode } from 'react'
import { HomeRows, RowsValue } from '../components/HomeRows'
import { type AuthState, api, ApiError, formatHours, img } from '../api'
import { OtherApps } from './OtherApps'
import { useMe } from '../auth'
import { Devices } from '../components/Devices'
import { Fold } from '../components/Fold'
import { FontPicker } from '../components/FontPicker'
import { LanguagePicker } from '../components/LanguagePicker'
import { Confirm, Toast } from '../components/Modal'
import { Svg } from '../components/ExtSlots'
import { ext, useExt } from '../ext'
import { fontName, savedFont } from '../fonts'
import { saveFont, savePref, saveTheme } from '../userPrefs'
import { ADDED, NEWEST, SPOTLIGHT_SOURCES } from '../admin/System'
import { Avatar } from '../components/Avatar'
import { useLibraries } from '../components/Layout'
import { Coffee } from '../components/Coffee'
import { OwlPicker } from '../components/OwlPicker'
import { isPhoto, parseOwl } from '../owls'
import { getLang, LANGUAGES, locale, t, tn } from '../i18n'
import { LogoPicker } from '../components/LogoPicker'
import { LOGO_STYLES, savedLogo, type LogoStyle } from '../components/Logo'
import { nameOf, useLogoGroups } from '../logos'
import { getTheme, themeName, useCurrentTheme } from '../theme'
import { ThemeShelf } from '../components/ThemePicker'
import { setThemeSong, setThemeSongVolume, themeSongOn, themeSongVolume } from '../themeSong'

type Tab = 'look' | 'home' | 'reading' | 'account'
/** What is in each part of the profile. An address like "/profile#logo" opens the part, and that line of it. */
const TABS: { id: Tab; name: string; Icon: LucideIcon; folds: string[] }[] = [
  { id: 'look', name: 'Apparence', Icon: Palette, folds: ['theme', 'logo', 'font'] },
  { id: 'home', name: 'Accueil et pages', Icon: HomeIcon, folds: ['rows', 'carousel', 'songs'] },
  { id: 'reading', name: 'Ma lecture', Icon: BookOpen, folds: ['journal', 'apps'] },
  { id: 'account', name: 'Mon compte', Icon: User, folds: ['lang', 'accounts', 'email', 'password', 'devices'] },
]

/** "My profile": a few parts, and in each of them lines that open. What is closed is not even drawn. */
export function ProfilePage() {
  const me = useMe()
  const qc = useQueryClient()
  const theme = useCurrentTheme()
  const go = useNavigate(), hash = useRouterState({ select: s => s.location.hash })
  const asked = TABS.find(x => x.id === hash || x.folds.includes(hash))
  const tab = asked ?? TABS[0]
  const [spot, setSpot] = useState(() => { try { return localStorage.getItem('ath.home.spotlight') ?? '' } catch { return '' } })
  const [font, setFont] = useState(savedFont)
  const [logo, setLogo] = useState<LogoStyle>(() => savedLogo() ?? ((qc.getQueryData<AuthState>(['auth'])?.ui.logo as LogoStyle | undefined) ?? 'rainbow'))
  const [toast, setToast] = useState<{ text: string; tone?: 'ok' | 'error' } | null>(null)
  const flash = (text: string, tone?: 'ok' | 'error') => { setToast({ text, tone }); setTimeout(() => setToast(null), 3000) }
  const [picking, setPicking] = useState(false)
  const uploadAvatar = async (file: File) => {
    const form = new FormData(); form.append('file', file)
    try { await api.post('api/me/avatar', form); await qc.invalidateQueries({ queryKey: ['me'] }); flash(t('Avatar enregistré.')) }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const pickOwl = async (owl: string) => {
    try { await api.put('api/me/avatar', { owl }); await qc.invalidateQueries({ queryKey: ['me'] }); flash(t('Avatar enregistré.')) }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  const stats = useQuery({ queryKey: ['me', 'stats'], queryFn: () => api.get<{ finished: number; current: number; hours: number; pages: number }>('api/me/stats') }).data
  const counts: [string, number][] = stats ? [
    [t('terminés'), stats.finished], [t('en cours'), stats.current], [t('heures écoutées'), Math.round(stats.hours)], [t('pages lues'), stats.pages],
  ] : []
  useExt()
  // What the plugins let each person link (Discord...).
  const accounts = ext.pages().filter(p => p.account)
  const fold = (id: string, Icon: LucideIcon, title: string, value: ReactNode, body: ReactNode) => <Fold key={id} id={id} icon={<Icon size={19} />} title={title} value={value} asked={hash === id}>{body}</Fold>
  const drawn = logo.split('.')[0]

  return (
    <div className="pb-6">
      {/* The glass behind their owl, or their photo, lights the top of the page. */}
      <div className="melt relative h-[13rem] overflow-hidden" aria-hidden>
        <img src={isPhoto(me.avatar) ? img(me.avatar, 400) : `avatars/back-${parseOwl(me.avatar).backdrop}.webp`} alt="" className="absolute inset-0 h-full w-full scale-125 object-cover opacity-55 blur-2xl saturate-150" />
      </div>
      <div className="relative mx-auto -mt-[6.5rem] max-w-[76rem] px-4 sm:px-8">
        <header className="mb-7 flex flex-col items-center gap-x-6 gap-y-4 text-center sm:flex-row sm:items-end sm:text-start">
          <button onClick={() => setPicking(true)} className="group relative shrink-0 rounded-full shadow-2xl ring-4 ring-[color-mix(in_srgb,var(--accent)_70%,transparent)]" title={t('Changer l\'avatar')} aria-label={t('Changer l\'avatar')}>
            <Avatar name={me.name} k={me.avatar} size={108} />
            <span className="absolute -bottom-1 -end-1 grid h-9 w-9 place-items-center rounded-full bg-accent text-on-accent shadow-lg transition group-hover:scale-110"><Camera size={17} /></span>
          </button>
          <div className="min-w-0 flex-1 sm:pb-2">
            <h1 className="page-title [overflow-wrap:anywhere]">{me.name}</h1>
            <p className="mt-0.5 text-dim">{me.isAdmin ? t('Administrateur') : t('Utilisateur')}</p>
          </div>
          {counts.length > 0 && (
            <Link to="/history" title={t('Mes lectures')}><dl className="grid grid-cols-4 gap-x-6 text-center sm:pb-2 sm:text-start md:gap-x-9">
              {counts.map(([what, n]) => <div key={what} className="flex flex-col-reverse"><dt className="text-sm leading-tight text-dim">{what}</dt><dd className="text-[1.55rem] font-bold tabular-nums leading-tight">{n.toLocaleString(locale())}</dd></div>)}
            </dl></Link>
          )}
        </header>

        <div className="lg:grid lg:grid-cols-[13.5rem_minmax(0,1fr)] lg:gap-10">
          <nav className="side mb-5 lg:sticky lg:top-[6.75rem] lg:mb-0 lg:self-start" aria-label={t('Mon profil')}>
            {TABS.map(({ id, name, Icon }) => <button key={id} aria-current={tab.id === id ? 'page' : undefined} onClick={() => void go({ to: '/profile', hash: id, replace: true, resetScroll: false })}><Icon />{t(name)}</button>)}
          </nav>
          <div className="min-w-0">
            {tab.id === 'look' && <>
              {fold('theme', Palette, t('Thème'), themeName(getTheme(theme)), <ThemeShelf theme={theme} onPick={saveTheme} />)}
              {fold('logo', Feather, t('Logo'), drawn && <LogoName value={logo} />, <LogoPicker theme={theme} value={logo} onPick={s => { setLogo(s); savePref('ath.logo', s); window.dispatchEvent(new Event('ath:look')) }} />)}
              {fold('font', Type, t('Police'), fontName(font), <FontPicker value={font} onPick={id => { setFont(id); saveFont(id) }} />)}
            </>}
            {tab.id === 'home' && <>
              {fold('rows', Rows3, t('Ce que montre l\'accueil'), <RowsValue />, <HomeRows />)}
              {fold('carousel', HomeIcon, t('Carrousel de l\'accueil'), t(SPOTLIGHT_SOURCES.find(([k]) => k === spot)?.[1] ?? 'Choix du serveur'), <>
                <select id="spot" className="input max-w-sm" aria-label={t('Carrousel de l\'accueil')} value={spot} onChange={e => { setSpot(e.target.value); savePref('ath.home.spotlight', e.target.value); void qc.invalidateQueries({ queryKey: ['home'] }) }}>
                  <option value="">{t('Choix du serveur')}</option>
                  {SPOTLIGHT_SOURCES.map(([k, l]) => <option key={k} value={k}>{t(l)}</option>)}
                </select>
                {(spot === 'updated' || spot === 'recent') && <p className="mt-2 text-sm text-dim">{t(spot === 'updated' ? NEWEST : ADDED)}</p>}
                {spot !== 'off' && <SpotlightLibraries />}
              </>)}
              {fold('songs', Music4, t('Musique des pages'), themeSongOn() ? t('Oui') : t('Non'), <Songs />)}
            </>}
            {tab.id === 'reading' && <>
              <JournalFold asked={hash === 'journal'} flash={flash} />
              {fold('apps', TabletSmartphone, t('Autres applications'), null, <OtherApps />)}
            </>}
            {tab.id === 'account' && <>
              {fold('lang', Languages, t('Langue'), LANGUAGES.find(l => l.id === getLang())?.name, <LanguagePicker save={me.preferences} />)}
              {accounts.length > 0 && fold('accounts', Link2, t('Comptes liés'), accounts.filter(p => p.account!.linked).map(p => p.title).join(', '), (
                <div className="divide-y divide-[var(--hair)]">
                  {accounts.map(p => (
                    <div key={p.path} className="flex flex-wrap items-center gap-x-4 gap-y-3 py-4 first:pt-0 last:pb-0">
                      <span className="grid h-11 w-11 shrink-0 place-items-center rounded-xl bg-accent-soft text-accent"><Svg html={p.icon} /></span>
                      <div className="min-w-0 flex-[1_1_14rem]">
                        <div className="flex items-center gap-2 font-semibold">{p.title}{p.account!.linked && <span className="grid h-5 w-5 place-items-center rounded-full bg-accent text-on-accent" title={t('Relié')}><Check size={12} strokeWidth={3} /></span>}</div>
                        <p className="text-sm text-dim">{p.account!.text}</p>
                      </div>
                      <Link to={p.path} className={`btn ${p.account!.linked ? 'btn-ghost' : 'btn-primary'}`}>{p.account!.button}</Link>
                    </div>
                  ))}
                </div>
              ))}
              <Contact asked={hash} flash={flash} />
              {fold('password', KeyRound, t('Mot de passe'), null, <Password local={me.local} flash={flash} />)}
              {fold('devices', MonitorSmartphone, t('Mes appareils'), null, <Devices />)}
            </>}
          </div>
        </div>
        <Coffee className="mt-14" />
        <p className="mt-8 text-center text-sm text-dim">Athenaeum Server {qc.getQueryData<AuthState>(['auth'])?.version ?? ''}<br />{t('Construit par Synthmania et Nyx.')}</p>
      </div>
      {picking && <OwlPicker value={me.avatar} onPick={pickOwl} onPhoto={uploadAvatar} onClose={() => setPicking(false)} />}
      {toast && <Toast text={toast.text} tone={toast.tone} />}
    </div>
  )
}

type Flash = (text: string, tone?: 'ok' | 'error') => void

/** The address letters are sent to; and the one account of the house, when the server has one. */
function Contact({ asked, flash }: { asked: string; flash: Flash }) {
  const qc = useQueryClient(), mail = useQuery({ queryKey: ['me', 'email'], queryFn: () => api.get<{ ready: boolean; email: string | null }>('api/me/email') }).data, single = useQuery({ queryKey: ['me', 'oidc'], queryFn: () => api.get<{ on: boolean; name: string; tied: boolean; password: boolean }>('api/me/oidc') }).data
  const [email, setEmail] = useState<string | null>(null), [password, setPassword] = useState(''), now = email ?? mail?.email ?? ''
  const save = async () => { try { await api.put('api/me/email', { email: now, password }); setPassword(''); setEmail(null); await qc.invalidateQueries({ queryKey: ['me', 'email'] }); flash(t('Enregistré.')) } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } }
  const tie = async () => { try { location.href = (await api.post<{ url: string }>('api/me/oidc')).url } catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') } }
  const untie = async () => { await api.del('api/me/oidc'); await qc.invalidateQueries({ queryKey: ['me', 'oidc'] }) }
  if (!mail) return null
  return <>
    <Fold id="email" icon={<Mail size={19} />} title={t('Courriel')} value={mail.email} asked={asked === 'email'}>
      <p className="mb-3 max-w-2xl text-sm text-dim">{mail.ready ? t('Pour retrouver un mot de passe oublié. Personne d\'autre que l\'administrateur ne le voit.') : t('Ce serveur n\'envoie pas encore de courriel : l\'administrateur peut le régler.')}</p>
      <form className="flex max-w-2xl flex-wrap items-end gap-3" onSubmit={e => { e.preventDefault(); void save() }}>
        <div className="flex-[1_1_14rem]"><label className="label" htmlFor="my-mail">{t('Courriel')}</label><input id="my-mail" className="input" type="email" autoComplete="email" value={now} onChange={e => setEmail(e.target.value)} /></div>
        {email !== null && email !== (mail.email ?? '') && <>{single?.password !== false && <div className="flex-[1_1_12rem]"><label className="label" htmlFor="my-mail-pass">{t('Mot de passe actuel')}</label><input id="my-mail-pass" className="input" type="password" autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} /></div>}<button className="btn btn-primary">{t('Enregistrer')}</button></>}
      </form>
    </Fold>
    {single?.on && <Fold id="single" icon={<UsersRound size={19} />} title={single.name || t('Compte unique')} value={single.tied ? t('Relié') : null} asked={asked === 'single'}>
      <p className="mb-3 max-w-2xl text-sm text-dim">{single.tied ? t('Vous pouvez entrer ici avec ce compte.') : t('Reliez-le une fois, et vous entrerez ici sans taper de mot de passe.')}</p>
      {!single.tied ? <button className="btn btn-primary" onClick={() => void tie()}>{t('Relier mon compte')}</button> : single.password && <button className="btn btn-ghost" onClick={() => void untie()}>{t('Ne plus relier')}</button>}
    </Fold>}
  </>
}

function Password({ local, flash }: { local: boolean; flash: Flash }) {
  const [current, setCurrent] = useState(''), [next, setNext] = useState('')
  const change = async () => {
    try { await api.put('api/me/password', { current, password: next }); setCurrent(''); setNext(''); flash(t('Mot de passe changé.')) }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }
  if (!local) return <p className="flex items-center gap-2 text-sm text-dim"><User size={15} />{t('Ce compte se connecte par un portail externe : le mot de passe se change dans ce portail.')}</p>
  return (
    <form className="grid gap-3 sm:grid-cols-[1fr_1fr_auto] sm:items-end" onSubmit={e => { e.preventDefault(); void change() }}>
      <div><label className="label">{t('Mot de passe actuel')}</label><input className="input" type="password" autoComplete="current-password" value={current} onChange={e => setCurrent(e.target.value)} /></div>
      <div><label className="label">{t('Nouveau mot de passe')}</label><input className="input" type="password" autoComplete="new-password" value={next} onChange={e => setNext(e.target.value)} /></div>
      <button className="btn btn-primary" disabled={!current || next.length < 6}>{t('Changer')}</button>
    </form>
  )
}

/** What the server keeps of what this person reads: seen by them alone, stopped or erased by them alone. */
function JournalFold({ asked, flash }: { asked: boolean; flash: Flash }) {
  const qc = useQueryClient(), [sure, setSure] = useState(false)
  const { data } = useQuery({ queryKey: ['me', 'journal'], queryFn: () => api.get<{ on: boolean; reads: number; sessions: number; seconds: number; since: string | null }>('api/me/journal') })
  useEffect(() => { void qc.invalidateQueries({ queryKey: ['me', 'journal'] }) }, [qc])
  const again = () => Promise.all([['me', 'journal'], ['me', 'reads'], ['item']].map(queryKey => qc.invalidateQueries({ queryKey })))
  const turn = async (on: boolean) => { try { await api.put('api/me/journal', { on }); await again() } catch { flash(t('Erreur'), 'error') } }
  const erase = async () => { setSure(false); try { await api.del('api/me/journal'); await again(); flash(t('Votre journal est effacé.')) } catch { flash(t('Erreur'), 'error') } }
  return (
    <Fold id="journal" icon={<History size={19} />} title={t('Journal de lecture')} value={data ? data.on ? tn('{n} lecture', '{n} lectures', data.reads) : t('Arrêté') : null} asked={asked}>
      <p className="flex max-w-2xl gap-2.5 text-sm text-dim"><ShieldCheck size={18} className="mt-0.5 shrink-0 text-accent" />{t('Ce que vous lisez et quand, gardé pour vous seul. Personne d\'autre ne le voit, pas même un administrateur.')}</p>
      <label className="mt-4 flex cursor-pointer items-center gap-3 font-semibold"><input type="checkbox" className="h-5 w-5 accent-[var(--accent)]" checked={data?.on ?? true} onChange={e => void turn(e.target.checked)} />{t('Garder mon journal')}</label>
      {data && data.reads > 0 && <p className="mt-3 text-sm text-dim">{tn('{n} lecture', '{n} lectures', data.reads)}{data.sessions > 0 && <>, {tn('{n} séance', '{n} séances', data.sessions)}, {formatHours(data.seconds)}</>}</p>}
      <div className="mt-4 flex flex-wrap gap-2.5">
        <Link to="/history" className="btn btn-primary"><History size={17} />{t('Voir mon historique')}</Link>
        <a className="btn btn-ghost" href="api/me/journal/export" download><Download size={17} />{t('Exporter')}</a>
        {data && data.reads > 0 && <button className="btn btn-ghost" onClick={() => setSure(true)}><Trash2 size={17} />{t('Tout effacer')}</button>}
      </div>
      {sure && <Confirm title={t('Effacer tout le journal ?')} text={t('Vos lectures, vos séances et leurs notes sont effacées pour toujours. Votre page dans chaque livre reste où elle est.')} yes={t('Tout effacer')} onYes={() => void erase()} onClose={() => setSure(false)} />}
    </Fold>
  )
}

/** The name of the logo in use, once the drawings of the plugins are known. */
function LogoName({ value }: { value: LogoStyle }) {
  const groups = useLogoGroups(), [d] = value.split('.')
  const ours = LOGO_STYLES.find(x => x.id === value)
  const found = groups.flatMap(g => g.drawings).find(x => x.id === d)
  return <>{ours ? t(ours.name) : found ? nameOf(found) : ''}</>
}

/** The theme of a series or of a book, when it has one. */
function Songs() {
  const [on, setOn] = useState(themeSongOn)
  const [volume, setVolume] = useState(themeSongVolume)
  return (
    <div className="max-w-xl">
      <label className="flex cursor-pointer items-start gap-3"><input type="checkbox" className="mt-1 h-5 w-5 shrink-0 accent-[var(--accent)]" checked={on} onChange={e => { setOn(e.target.checked); setThemeSong(e.target.checked) }} />
        <span><b className="block font-semibold">{t('Jouer la musique de thème des pages')}</b><span className="block text-sm text-dim">{t('Quand une série ou un livre en a une. Elle s\'arrête dès que vous lisez ou écoutez quelque chose.')}</span></span></label>
      <label className={`mt-5 block ${on ? '' : 'opacity-50'}`}><span className="label flex justify-between">{t('Volume')}<span className="tabular-nums">{volume} %</span></span>
        <input type="range" min={5} max={100} step={5} disabled={!on} value={volume} onChange={e => { const v = Number(e.target.value); setVolume(v); setThemeSongVolume(v) }} className="w-full accent-[var(--accent)]" /></label>
    </div>
  )
}

/** Which libraries take turns in the carousel of this person. None chosen: the choice of the server. */
function SpotlightLibraries() {
  const qc = useQueryClient()
  const libs = useLibraries()
  const [on, setOn] = useState<number[]>(() => { try { return (localStorage.getItem('ath.home.spotlightLibraries') ?? '').split(',').filter(Boolean).map(Number) } catch { return [] } })
  if ((libs.data?.length ?? 0) < 2) return null
  const set = (next: number[]) => { setOn(next); savePref('ath.home.spotlightLibraries', next.join(',')); void qc.invalidateQueries({ queryKey: ['home'] }) }
  return (
    <div className="mt-4">
      <div className="label">{t('Bibliothèques du carrousel')}</div>
      <div className="flex flex-wrap gap-1.5">
        <button className={`chip ${on.length === 0 ? 'chip-accent' : ''}`} aria-pressed={on.length === 0} onClick={() => set([])}>{t('Choix du serveur')}</button>
        {libs.data!.map(({ library: l }) => <button key={l.id} className={`chip ${on.includes(l.id) ? 'chip-accent' : ''}`} aria-pressed={on.includes(l.id)} onClick={() => set(on.includes(l.id) ? on.filter(x => x !== l.id) : [...on, l.id])}>{l.name}</button>)}
      </div>
    </div>
  )
}
