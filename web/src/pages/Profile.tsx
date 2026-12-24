import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { Feather, Camera, Check, Images, Link2, Home as HomeIcon, KeyRound, Languages, Palette, TabletSmartphone, Type, User, Music4 } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { type AuthState, api, ApiError, type Home, img, isSquare } from '../api'
import { applyCardSize, CARD_MAX, CARD_MIN, saveCardSize, useCardSize } from '../cardSize'
import { OtherApps } from './OtherApps'
import { SeriesPoster } from '../components/Cards'
import { useMe } from '../auth'
import { LanguagePicker } from '../components/LanguagePicker'
import { Toast } from '../components/Modal'
import { Svg } from '../components/ExtSlots'
import { ext, useExt } from '../ext'
import { FONTS, savedFont } from '../fonts'
import { saveFont, savePref, saveTheme } from '../userPrefs'
import { ADDED, NEWEST, SPOTLIGHT_SOURCES } from '../admin/System'
import { Avatar } from '../components/Avatar'
import { useLibraries } from '../components/Layout'
import { Coffee } from '../components/Coffee'
import { OwlPicker } from '../components/OwlPicker'
import { isPhoto, parseOwl } from '../owls'
import { locale, t } from '../i18n'
import { LogoPicker } from '../admin/Admin'
import { savedLogo, type LogoStyle } from '../components/Logo'
import { currentTheme, THEMES } from '../theme'
import { setThemeSong, setThemeSongVolume, themeSongOn, themeSongVolume } from '../themeSong'

/** "My profile": language, look, password. */
export function ProfilePage() {
  const [spot, setSpot] = useState(() => { try { return localStorage.getItem('ath.home.spotlight') ?? '' } catch { return '' } })
  const me = useMe()
  const qc = useQueryClient()
  const [theme, setTheme] = useState(currentTheme)
  const [font, setFont] = useState(savedFont)
  const [logo, setLogo] = useState<LogoStyle>(() => savedLogo() ?? ((qc.getQueryData<AuthState>(['auth'])?.ui.logo as LogoStyle | undefined) ?? 'rainbow'))
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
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

  const changePassword = async () => {
    try { await api.put('api/me/password', { current, password: next }); setCurrent(''); setNext(''); flash(t('Mot de passe changé.')) }
    catch (e) { flash(e instanceof ApiError ? e.message : t('Erreur'), 'error') }
  }

  const stats = useQuery({ queryKey: ['me', 'stats'], queryFn: () => api.get<{ finished: number; current: number; hours: number; pages: number }>('api/me/stats') }).data
  const counts: [string, number][] = stats ? [
    [t('terminés'), stats.finished], [t('en cours'), stats.current], [t('heures écoutées'), Math.round(stats.hours)], [t('pages lues'), stats.pages],
  ] : []
  useExt()
  // What the plugins let each person link (Discord...).
  const accounts = ext.pages().filter(p => p.account)
  const sections = SECTIONS.filter(x => x.id !== 'accounts' || accounts.length > 0)
  const [here, box] = useSection(sections.map(x => x.id))

  return (
    <div className="pb-6">
      {/* The glass behind their owl, or their photo, lights the top of the page. */}
      <div className="melt relative h-[17rem] overflow-hidden" aria-hidden>
        <img src={isPhoto(me.avatar) ? img(me.avatar, 400) : `avatars/back-${parseOwl(me.avatar).backdrop}.webp`} alt="" className="absolute inset-0 h-full w-full scale-125 object-cover opacity-55 blur-2xl saturate-150" />
      </div>
      <div className="relative mx-auto -mt-[8.5rem] max-w-[76rem] px-4 sm:px-8">
        <header className="mb-10 flex flex-col items-center gap-x-7 gap-y-5 text-center sm:flex-row sm:items-end sm:text-start">
          <button onClick={() => setPicking(true)} className="group relative shrink-0 rounded-full shadow-2xl ring-4 ring-[color-mix(in_srgb,var(--accent)_70%,transparent)]" title={t('Changer l\'avatar')} aria-label={t('Changer l\'avatar')}>
            <Avatar name={me.name} k={me.avatar} size={136} />
            <span className="absolute bottom-0 end-0 grid h-10 w-10 place-items-center rounded-full bg-accent text-on-accent shadow-lg transition group-hover:scale-110"><Camera size={19} /></span>
          </button>
          <div className="min-w-0 flex-1 sm:pb-3">
            <h1 className="page-title [overflow-wrap:anywhere]">{me.name}</h1>
            <p className="mt-1 text-dim">{me.isAdmin ? t('Administrateur') : t('Utilisateur')}</p>
          </div>
          {counts.length > 0 && (
            <dl className="grid grid-cols-4 gap-x-6 text-center sm:pb-3 sm:text-start md:gap-x-9">
              {counts.map(([what, n]) => <div key={what} className="flex flex-col-reverse"><dt className="text-sm leading-tight text-dim">{what}</dt><dd className="text-[1.7rem] font-bold tabular-nums leading-tight">{n.toLocaleString(locale())}</dd></div>)}
            </dl>
          )}
        </header>

        <div className="lg:grid lg:grid-cols-[13.5rem_minmax(0,1fr)] lg:gap-10">
          <nav className="side mb-6 lg:sticky lg:top-[6.75rem] lg:mb-0 lg:self-start" aria-label={t('Mon profil')}>
            {sections.map(({ id, name, Icon }) => <button key={id} aria-current={here === id ? 'page' : undefined} onClick={() => document.getElementById(id)?.scrollIntoView({ behavior: 'smooth' })}><Icon />{t(name)}</button>)}
          </nav>
          <div ref={box} className="min-w-0">
            <Section id="look" icon={<Palette size={19} />} title={t('Thème')}>
              <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 xl:grid-cols-4">
                {THEMES.map(th => (
                  <button key={th.id} aria-pressed={theme === th.id} onClick={() => { setTheme(th.id); saveTheme(th.id) }} className={`choice overflow-hidden !p-0 ${theme === th.id ? 'choice-on' : ''}`}>
                    {/* A small room in the colours of the theme. */}
                    <span aria-hidden className="relative block h-20 overflow-hidden" style={{ background: `radial-gradient(6rem 3rem at 50% -1rem, ${th.accentAlpha}, transparent), ${th.backgroundGradient}` }}>
                      <span className="absolute inset-x-2.5 top-2.5 h-3 rounded-full" style={{ background: th.headerColor, border: `1px solid ${th.border}` }} />
                      <span className="absolute start-7 top-[1.35rem] h-2 w-1.5" style={{ background: th.accent }} />
                      {[0, 1, 2, 3].map(n => <span key={n} className="absolute bottom-0 h-9 w-6 rounded-t-[3px]" style={{ insetInlineStart: `${.7 + n * 1.85}rem`, background: n === 0 ? th.accent : th.border, opacity: n === 0 ? 1 : .85 - n * .15 }} />)}
                    </span>
                    <span className="block px-3 py-2.5 text-[.9rem]">{t(th.name)}</span>
                  </button>
                ))}
              </div>
            </Section>

            <Section id="font" icon={<Type size={19} />} title={t('Police')}>
              <div className="grid grid-cols-2 gap-3 sm:grid-cols-3">
                {FONTS.map(f => (
                  <button key={f.id} aria-pressed={font === f.id} onClick={() => { setFont(f.id); saveFont(f.id) }} className={`choice ${font === f.id ? 'choice-on' : ''}`} style={{ fontFamily: f.family }}>
                    <span className="block text-[.92rem] leading-snug sm:text-[1.05rem]">{f.name}</span>
                    <span className="mt-0.5 block text-sm font-normal text-dim">{f.note ? t(f.note) : 'Aa Bb 123'}</span>
                  </button>
                ))}
              </div>
            </Section>

            <Section id="lang" icon={<Languages size={19} />} title={t('Langue')}><LanguagePicker save={me.preferences} /></Section>

            <Section id="cards" icon={<Images size={19} />} title={t('Taille des cartes')}><CardSize /></Section>

            <Section id="logo" icon={<Feather size={19} />} title={t('Logo')}>
              <LogoPicker theme={theme} value={logo} onPick={s => { setLogo(s); savePref('ath.logo', s); window.dispatchEvent(new Event('ath:look')) }} />
            </Section>

            <Section id="home" icon={<HomeIcon size={19} />} title={t('Accueil')}>
              <label className="label" htmlFor="spot">{t('En tête de l\'accueil (carrousel)')}</label>
              <select id="spot" className="input max-w-sm" value={spot} onChange={e => { setSpot(e.target.value); savePref('ath.home.spotlight', e.target.value); void qc.invalidateQueries({ queryKey: ['home'] }) }}>
                <option value="">{t('Choix du serveur')}</option>
                {SPOTLIGHT_SOURCES.map(([k, l]) => <option key={k} value={k}>{t(l)}</option>)}
              </select>
              {(spot === 'updated' || spot === 'recent') && <p className="mt-2 text-sm text-dim">{t(spot === 'updated' ? NEWEST : ADDED)}</p>}
              {spot !== 'off' && <SpotlightLibraries />}
            </Section>

            <Section id="songs" icon={<Music4 size={19} />} title={t('Musique des pages')}><Songs /></Section>

            {accounts.length > 0 && (
              <Section id="accounts" icon={<Link2 size={19} />} title={t('Comptes liés')}>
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
              </Section>
            )}

            <Section id="apps" icon={<TabletSmartphone size={19} />} title={t('Autres applications')}><OtherApps /></Section>

            <Section id="password" icon={<KeyRound size={19} />} title={t('Mot de passe')}>
              {me.local ? (
                <div className="grid gap-3 sm:grid-cols-[1fr_1fr_auto] sm:items-end">
                  <div><label className="label">{t('Mot de passe actuel')}</label><input className="input" type="password" autoComplete="current-password" value={current} onChange={e => setCurrent(e.target.value)} /></div>
                  <div><label className="label">{t('Nouveau mot de passe')}</label><input className="input" type="password" autoComplete="new-password" value={next} onChange={e => setNext(e.target.value)} /></div>
                  <button className="btn btn-primary" disabled={!current || next.length < 6} onClick={() => void changePassword()}>{t('Changer')}</button>
                </div>
              ) : <p className="flex items-center gap-2 text-sm text-dim"><User size={15} />{t('Ce compte se connecte par un portail externe : le mot de passe se change dans ce portail.')}</p>}
            </Section>
          </div>
        </div>
        <Coffee className="mt-16" />
        <p className="mt-8 text-center text-sm text-dim">Athenaeum Server {qc.getQueryData<AuthState>(['auth'])?.version ?? ''}<br />{t('Construit par Synthmania et Nyx.')}</p>
      </div>
      {picking && <OwlPicker value={me.avatar} onPick={pickOwl} onPhoto={uploadAvatar} onClose={() => setPicking(false)} />}
      {toast && <Toast text={toast.text} tone={toast.tone} />}
    </div>
  )
}

const SECTIONS = [
  { id: 'look', name: 'Thème', Icon: Palette }, { id: 'font', name: 'Police', Icon: Type }, { id: 'lang', name: 'Langue', Icon: Languages }, { id: 'cards', name: 'Taille des cartes', Icon: Images },
  { id: 'logo', name: 'Logo', Icon: Feather }, { id: 'home', name: 'Accueil', Icon: HomeIcon }, { id: 'songs', name: 'Musique des pages', Icon: Music4 }, { id: 'accounts', name: 'Comptes liés', Icon: Link2 }, { id: 'apps', name: 'Autres applications', Icon: TabletSmartphone }, { id: 'password', name: 'Mot de passe', Icon: KeyRound },
]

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

/** The section under the header while the page scrolls. */
function useSection(ids: string[]) {
  const [here, setHere] = useState(ids[0])
  const box = useRef<HTMLDivElement>(null)
  // Sections come and go with the plugins.
  const all = ids.join()
  useEffect(() => {
    const look = () => {
      const bottom = window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 4
      let on = ids[0]
      for (const id of ids) if ((document.getElementById(id)?.getBoundingClientRect().top ?? 1e9) < 190) on = id
      setHere(bottom ? ids[ids.length - 1] : on)
    }
    window.addEventListener('scroll', look, { passive: true })
    return () => window.removeEventListener('scroll', look)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [all])
  return [here, box] as const
}

/** Bigger or smaller posters on the home page, in the libraries and in a series, shown on real ones while the slider moves. */
function CardSize() {
  const size = useCardSize()
  const home = useQuery({ queryKey: ['home', 'cardSize'], queryFn: () => api.get<Home>('api/home?spotlight=off'), staleTime: 300_000 })
  // One of each kind first, so books and audiobooks are both there.
  const samples = (home.data?.libraries ?? []).map(l => ({ s: l.recentlyAdded[0], kind: l.library.kind })).filter(x => x.s).slice(0, 6)
  const percent = Math.round(size * 100)
  return (
    <>
      <div className="flex items-center gap-4">
        <span aria-hidden className="h-5 w-3.5 shrink-0 rounded-[3px] bg-fg/25" />
        <input type="range" className="slider flex-1" min={CARD_MIN * 100} max={CARD_MAX * 100} step={5} value={percent} aria-label={t('Taille des cartes')} aria-valuetext={`${percent} %`}
          style={{ '--fill': `${(size - CARD_MIN) / (CARD_MAX - CARD_MIN) * 100}%` } as React.CSSProperties}
          onChange={e => applyCardSize(Number(e.target.value) / 100)} onPointerUp={() => saveCardSize(size)} onKeyUp={() => saveCardSize(size)} onBlur={() => saveCardSize(size)} />
        <span aria-hidden className="h-9 w-6 shrink-0 rounded-[4px] bg-fg/25" />
        <span className="w-12 text-end font-semibold tabular-nums">{percent} %</span>
      </div>
      <p className="mt-3 text-sm text-dim">{t('Pour l\'accueil, les bibliothèques et les tomes d\'une série. Gardé avec votre compte, sur tous vos appareils.')}</p>
      {percent !== 100 && <button className="btn btn-ghost mt-3 h-8 px-3 text-xs" onClick={() => saveCardSize(1)}>{t('Taille normale')}</button>}
      {samples.length > 0 && <div className="row-scroll mt-5 items-end">{samples.map(x => <SeriesPoster key={x.s.id} s={x.s} kind={x.kind} square={isSquare(x.kind)} context="home" />)}</div>}
    </>
  )
}

function Section({ id, icon, title, children }: { id: string; icon: React.ReactNode; title: string; children: React.ReactNode }) {
  return (
    <section id={id} className="surface mb-5 scroll-mt-[6.75rem] p-5 sm:p-6">
      <h2 className="sect-title mb-5 flex items-center gap-2.5"><span className="text-accent">{icon}</span>{title}</h2>
      {children}
    </section>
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
