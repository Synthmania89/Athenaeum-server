import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, Outlet, useNavigate, useRouterState } from '@tanstack/react-router'
import { Feather, Info, BookOpen, ChevronDown, CloudOff, Headphones, Home, Languages, Library as LibIcon, LogOut, Menu, Mic, MonitorSmartphone, Palette, Plus, Search, Settings, ScrollText, Smartphone, Type, UserCog, X, BookText, Layers } from 'lucide-react'
import { FONTS, savedFont } from '../fonts'
import { saveFont, saveLanguage, saveTheme } from '../userPrefs'
import { Avatar } from './Avatar'
import { QuickSignInDialog } from './QuickSignIn'
import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { ExtHeaderButtons, ExtMenuEntries, Svg } from './ExtSlots'
import { ext, useExt } from '../ext'
import { ADMIN_LINKS } from '../admin/links'
import { api, type AuthState, type Category, type Library, type LibraryKind } from '../api'
import { BackForward } from './BackForward'
import { useMe } from '../auth'
import { useHere } from '../here'
import { canKeep, useOffline } from '../offline'
import { KeptPage } from '../pages/Kept'
import { getTheme, themeName, useCurrentTheme } from '../theme'
import { ExtOutlet } from './ExtUi'
import { ThemeSwatches } from './ThemePicker'
import { LogoMark, Wordmark } from './Logo'
import { Peek } from './Peek'
import { PlayerBar } from '../player/Player'
import { getLang, LANGUAGES, t, type Lang } from '../i18n'

/** Only the page itself is "current", not the ones above it. */
export const EXACT = { exact: true }

export const kindIcon = (k: LibraryKind, category?: Category | null) => (category === 'manhwa' ? ScrollText : ({ comic: Layers, manga: BookOpen, book: BookText, audiobook: Headphones, podcast: Mic }[k] ?? LibIcon))

export function useLibraries() {
  return useQuery({ queryKey: ['libraries'], queryFn: () => api.get<{ library: Library; hidden: boolean }[]>('api/libraries'), staleTime: 60_000 })
}

/** False until a first page was shown: opened without the server, there is no page to stay on. */
const opened = { done: false }

/** The frame of every page: the bar at the top, the menu at the side, and on a phone the bar at the bottom. */
export function Layout() {
  const me = useMe()
  const [drawer, setDrawer] = useState(false)
  const [scrolled, setScrolled] = useState(false)
  const path = useRouterState({ select: s => s.location.pathname })
  const libs = useLibraries()
  const libraries = libs.data?.filter(l => !l.hidden).map(l => l.library) ?? []
  useExt()
  const here = useHere()
  const open = path.startsWith('/library/') ? Number(path.slice(9)) : here
  // The libraries, then the pages of plugins that asked for a place there.
  const tabs: Tab[] = [
    ...libraries.map(l => { const Icon = kindIcon(l.kind, l.category); return { id: `l${l.id}`, to: `/library/${l.id}`, name: l.name, icon: <Icon />, on: l.id === open } }),
    ...ext.pages().filter(p => p.tab).map(p => ({ id: p.path, to: p.path, name: p.title, icon: <Svg html={p.icon} />, on: path === p.path || tabOn(p.path, path) })),
  ]
  // Out of reach of the server: the page on screen stays if it had time to come, the next ones are the books kept here.
  const { offline } = useOffline()
  const when = useRef<string | null>(null)
  const [was, setWas] = useState(false)
  if (offline !== was) { when.current = offline && opened.done && !document.querySelector('main [data-spinner]') ? path : null; setWas(offline) }
  useEffect(() => { opened.done = true }, [])

  useEffect(() => {
    const onScroll = () => setScrolled(window.scrollY > 24)
    onScroll()
    window.addEventListener('scroll', onScroll, { passive: true })
    return () => window.removeEventListener('scroll', onScroll)
  }, [])
  useEffect(() => { setDrawer(false); window.scrollTo(0, 0) }, [path])

  return (
    <div className="min-h-full" style={{ paddingBottom: 'calc(var(--player-h) + var(--nav-h))' }}>
      <header className="bar" data-scrolled={scrolled}>
        <button className="btn btn-icon hidden h-10 w-10 hover:bg-fg/10 sm:inline-flex" onClick={() => setDrawer(true)} aria-label={t('Menu')}><Menu size={21} /></button>
        <BackForward />
        <Link to="/" className="me-1 flex shrink-0 items-center gap-2" aria-label={t('Accueil')}>
          <LogoMark size={44} />
          <Wordmark height={42} className="-ms-2 min-[400px]:block sm:hidden lg:block" />
        </Link>
        <LibraryNav tabs={tabs} path={path} admin={me.isAdmin} />
        <div className="tray">
          {offline && <Link to="/kept" className="chip me-1 inline-flex items-center gap-1.5 whitespace-nowrap"><CloudOff size={15} />{t('Hors ligne')}</Link>}
          <ExtHeaderButtons />
          <SearchBox path={path} />
          {me.isAdmin && <Link to="/admin" className="btn btn-icon hidden sm:inline-flex" title={t('Administration')} aria-label={t('Administration')} aria-current={path.startsWith('/admin') ? 'page' : undefined}><Settings size={20} /></Link>}
        </div>
        <UserMenu />
      </header>

      {drawer && <Drawer onClose={() => setDrawer(false)} libraries={libs.data?.map(x => x.library) ?? []} admin={me.isAdmin} path={path} />}
      <main>{offline && path !== when.current ? <KeptPage /> : <Outlet />}</main>
      <PlayerBar />
      <Peek />
      <ExtOutlet />
      <Dock path={path} tabs={tabs} admin={me.isAdmin} onMenu={() => setDrawer(true)} />
    </div>
  )
}

/** Another page of the same plugin: one collection, next to the page of all of them. */
const tabOn = (mine: string, path: string) => path.startsWith(`${mine.split('/').slice(0, 3).join('/')}/`)
interface Tab { id: string; to: string; name: string; icon: ReactNode; on: boolean }

/** On a phone: where the thumb is. */
function Dock({ path, tabs, admin, onMenu }: { path: string; tabs: Tab[]; admin: boolean; onMenu: () => void }) {
  const [open, setOpen] = useState(false)
  useEffect(() => setOpen(false), [path])
  const inLibrary = tabs.some(x => x.on)
  return (
    <>
      {open && (
        <div className="fixed inset-0 z-[34] bg-black/50 fade-in sm:hidden" onClick={() => setOpen(false)}>
          <div className="pop absolute inset-x-2 max-h-[70vh] overflow-y-auto p-3" style={{ bottom: 'calc(var(--nav-h) + .5rem)' }} onClick={e => e.stopPropagation()}>
            <div className="grid grid-cols-2 gap-2">
              {tabs.map(x => <Link key={x.id} to={x.to} className={`choice flex items-center gap-2.5 ${x.on ? 'choice-on' : ''}`}><span className="shrink-0 text-accent [&_svg]:h-[19px] [&_svg]:w-[19px]">{x.icon}</span><span className="min-w-0 truncate">{x.name}</span></Link>)}
            </div>
            {tabs.length === 0 && <p className="p-3 text-center text-sm text-dim">{t('Aucune bibliothèque à afficher.')}</p>}
            {admin && <Link to="/admin/libraries" className="mt-2 flex items-center gap-2.5 rounded-xl px-3 py-2.5 text-sm text-dim"><Plus size={18} />{t('Gérer les bibliothèques')}</Link>}
          </div>
        </div>
      )}
      <nav className="dock sm:hidden" aria-label={t('Menu')}>
        <Link to="/" aria-current={path === '/' && !open ? 'page' : undefined}><Home />{t('Accueil')}</Link>
        <button onClick={() => setOpen(v => !v)} aria-expanded={open} aria-current={inLibrary ? 'page' : undefined}><LibIcon />{t('Bibliothèques')}</button>
        <Link to="/search" search={{ q: '' }} aria-current={path === '/search' ? 'page' : undefined}><Search />{t('Recherche')}</Link>
        <button onClick={onMenu}><Menu />{t('Menu')}</button>
      </nav>
    </>
  )
}

/**
 * Every library in the header, however many there are: with their icons when there is room, then the names alone,
 * and the ones that still do not fit go in a "More" menu. A ribbon hangs under the tab of the page on screen.
 */
function LibraryNav({ tabs, path, admin }: { tabs: Tab[]; path: string; admin: boolean }) {
  const box = useRef<HTMLDivElement>(null)
  const measure = useRef<HTMLDivElement>(null)
  const [layout, setLayout] = useState({ fit: tabs.length, icons: true })
  const [open, setOpen] = useState(false)
  const [mark, setMark] = useState<number | null>(null)
  const key = tabs.map(x => `${x.id}:${x.name}`).join('|')
  useLayoutEffect(() => {
    const el = box.current, m = measure.current
    if (!el || !m) return
    const calc = () => {
      const widths = Array.from(m.children).map(c => (c as HTMLElement).offsetWidth + 2)
      const total = widths.reduce((a, b) => a + b, 0), avail = el.clientWidth - 12
      const icons = total + widths.length * 26 <= avail
      if (total <= avail) { setLayout({ fit: widths.length - 1, icons }); return }
      let used = (widths.shift() ?? 0) + 115, n = 0
      for (const w of widths) { if (used + w > avail) break; used += w; n++ }
      setLayout({ fit: n, icons: false })
    }
    calc()
    const ro = new ResizeObserver(calc)
    ro.observe(el)
    void document.fonts?.ready.then(calc)
    return () => ro.disconnect()
  }, [key])
  useEffect(() => setOpen(false), [path])
  const { fit, icons } = layout
  const rest = tabs.slice(fit)
  const restActive = rest.some(x => x.on)
  const lit = tabs.find(x => x.on)?.id
  // The ribbon goes to the tab that is lit.
  useLayoutEffect(() => {
    const el = box.current
    if (!el) return
    const place = () => { const on = el.querySelector<HTMLElement>('.tab[aria-current=page]'); setMark(on ? on.offsetLeft + on.offsetWidth / 2 : null) }
    place()
    const ro = new ResizeObserver(place)
    ro.observe(el)
    for (const c of el.querySelectorAll('.tab')) ro.observe(c)
    return () => ro.disconnect()
  }, [path, lit, key, fit, icons])
  const last = useRef(0)
  if (mark !== null) last.current = mark
  const tab = (to: string, on: boolean, icon: ReactNode, name: string) => <Link key={to} to={to} activeOptions={EXACT} className="tab" aria-current={on ? 'page' : undefined}>{icons && icon}{name}</Link>
  return (
    <div ref={box} className="relative flex h-full min-w-0 flex-1 items-center gap-0.5">
      {/* An invisible copy, to measure the names. */}
      <div ref={measure} aria-hidden className="pointer-events-none invisible absolute start-0 top-0 hidden sm:flex">
        <span className="tab">{t('Accueil')}</span>
        {tabs.map(x => <span key={x.id} className="tab">{x.name}</span>)}
      </div>
      <nav className="hidden items-center gap-0.5 sm:flex">
        {tab('/', path === '/', <Home />, t('Accueil'))}
        {tabs.slice(0, fit).map(x => tab(x.to, x.on, x.icon, x.name))}
      </nav>
      {rest.length > 0 && (
        <div className="hidden sm:block">
          <button onClick={() => setOpen(v => !v)} aria-expanded={open} className="tab" aria-current={restActive ? 'page' : undefined}>{t('Plus')}<ChevronDown /></button>
          {open && (
            <>
              <div className="fixed inset-0 z-40" onClick={() => setOpen(false)} />
              <div className="pop absolute end-0 top-[calc(100%+.5rem)] z-50 max-h-[70vh] w-64 overflow-y-auto p-2 fade-in">
                {rest.map(x => <Link key={x.id} to={x.to} className={`entry [&_svg]:h-[18px] [&_svg]:w-[18px] ${x.on ? 'entry-on' : ''}`}>{x.icon}{x.name}</Link>)}
                {admin && <><hr className="my-1.5 border-line-dark" /><Link to="/admin/libraries" className="entry text-dim"><Plus size={18} />{t('Gérer les bibliothèques')}</Link></>}
              </div>
            </>
          )}
        </div>
      )}
      <i className="ribbon hidden sm:block" data-off={mark === null} style={{ left: last.current }} />
    </div>
  )
}

function Drawer({ onClose, libraries, admin, path }: { onClose: () => void; libraries: Library[]; admin: boolean; path: string }) {
  useExt()
  const pages = ext.pages().filter(p => p.menu !== false)
  const item = (to: string, label: string, Icon: typeof Home) => <Link key={to} to={to} activeOptions={EXACT} aria-current={path === to ? 'page' : undefined}><Icon />{label}</Link>
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose])
  const group = (name: string, children: ReactNode) => <div className="mt-5"><div className="mb-1.5 px-3.5 text-sm font-semibold text-muted">{name}</div>{children}</div>
  return (
    <div className="fixed inset-0 z-50 bg-black/50 fade-in" onClick={onClose}>
      <aside className="drawer pop absolute inset-y-2 start-2 w-[min(19rem,calc(100vw-1rem))] overflow-y-auto p-3.5" onClick={e => e.stopPropagation()}>
        <div className="mb-3 flex items-center justify-between">
          <Link to="/" className="flex items-center"><LogoMark size={46} /><Wordmark height={38} /></Link>
          <button className="btn btn-icon h-9 w-9 hover:bg-fg/10" onClick={onClose} aria-label={t('Fermer')}><X size={18} /></button>
        </div>
        <nav className="side side-tall">
          {item('/', t('Accueil'), Home)}
          {canKeep && item('/kept', t('Sur cet appareil'), Smartphone)}
          {libraries.length > 0 && group(t('Bibliothèques'), <>{libraries.map(l => item(`/library/${l.id}`, l.name, kindIcon(l.kind, l.category)))}{item('/people', t('Auteurs et narrateurs'), Feather)}</>)}
          {pages.length > 0 && group(t('Plugins'), pages.map(p => (
            <Link key={p.path} to={p.path} aria-current={path === p.path || (p.tab && tabOn(p.path, path)) ? 'page' : undefined}>
              <Svg html={p.icon} className="ath-header-icon" />{p.title}{!!p.badge && <span className="ms-auto rounded-full bg-accent px-1.5 text-xs font-bold text-on-accent">{p.badge}</span>}
            </Link>
          )))}
          {admin && group(t('Administration'), ADMIN_LINKS.map(l => item(l.to, t(l.name), l.Icon)))}
          {group('', item('/sources', t('Sources et crédits'), Info))}
        </nav>
      </aside>
    </div>
  )
}

/** A field on a wide screen, a button to the search page on a smaller one. */
function SearchBox({ path }: { path: string }) {
  const navigate = useNavigate()
  const asked = useRouterState({ select: s => (s.location.search as { q?: string }).q ?? '' })
  const [q, setQ] = useState('')
  const input = useRef<HTMLInputElement>(null)
  useEffect(() => { setQ(path === '/search' ? asked : '') }, [path, asked])
  useEffect(() => {
    const open = () => { if (input.current?.offsetParent) { input.current.focus(); input.current.select() } else void navigate({ to: '/search', search: { q: '' } }) }
    const onKey = (e: KeyboardEvent) => { if (e.key === '/' && !(e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement)) { e.preventDefault(); open() } }
    // Plugins open it too (a rebound search key).
    window.addEventListener('keydown', onKey)
    window.addEventListener('ath:open-search', open)
    return () => { window.removeEventListener('keydown', onKey); window.removeEventListener('ath:open-search', open) }
  }, [navigate])
  const submit = (e: React.FormEvent) => { e.preventDefault(); if (q.trim()) void navigate({ to: '/search', search: { q: q.trim() } }) }
  return (
    <>
      <form onSubmit={submit} role="search" className="find mx-1 hidden w-52 lg:flex xl:w-64">
        <Search size={16} />
        <input ref={input} className="input" placeholder={t('Rechercher…')} aria-label={t('Rechercher')} title={t('Rechercher (/)')} value={q} onChange={e => setQ(e.target.value)} />
        {!q && <kbd>/</kbd>}
      </form>
      <Link to="/search" search={{ q: '' }} className="btn btn-icon hidden sm:inline-flex lg:hidden" title={t('Rechercher (/)')} aria-label={t('Rechercher')}><Search size={20} /></Link>
    </>
  )
}

function UserMenu() {
  const me = useMe()
  const qc = useQueryClient()
  const [open, setOpen] = useState(false)
  const theme = useCurrentTheme()
  const [font, setFont] = useState(savedFont)
  const quickOn = qc.getQueryData<AuthState>(['auth'])?.quick !== false
  const [quick, setQuick] = useState(false)
  const logout = async () => { await api.post('api/auth/logout'); qc.clear(); location.reload() }
  const heading = (Icon: typeof Home, name: string, value?: string) => <div className="mb-2 flex items-center gap-2 text-sm font-semibold"><Icon size={15} className="text-accent" />{name}{value && <span className="ms-auto text-xs font-medium text-dim">{value}</span>}</div>
  return (
    <div className="relative">
      <button className="ms-1 block rounded-full ring-2 ring-transparent transition hover:ring-accent" onClick={() => setOpen(v => !v)} aria-expanded={open} title={me.name}><Avatar name={me.name} k={me.avatar} size={40} /></button>
      {open && (
        <>
          <div className="fixed inset-0 z-40" onClick={() => setOpen(false)} />
          <div className="pop absolute end-0 top-[calc(100%+.8rem)] z-50 max-h-[calc(100dvh-6rem)] w-[min(20rem,calc(100vw-1rem))] overflow-y-auto fade-in">
            <Link to="/profile" onClick={() => setOpen(false)} className="flex items-center gap-3 p-4 pb-3">
              <Avatar name={me.name} k={me.avatar} size={52} />
              <span className="min-w-0"><span className="block truncate text-lg font-bold leading-tight">{me.name}</span><span className="text-sm text-dim">{me.isAdmin ? t('Administrateur') : t('Utilisateur')}</span></span>
            </Link>
            <div className="px-2 pb-2">
              <Link to="/profile" onClick={() => setOpen(false)} className="entry"><UserCog size={18} />{t('Mon profil')}</Link>
              {canKeep && <Link to="/kept" onClick={() => setOpen(false)} className="entry"><Smartphone size={18} />{t('Sur cet appareil')}</Link>}
              {quickOn && <button onClick={() => { setOpen(false); setQuick(true) }} className="entry"><MonitorSmartphone size={18} />{t('Connexion rapide')}</button>}
              <ExtMenuEntries onPick={() => setOpen(false)} className="entry" />
            </div>
            <div className="space-y-4 border-y border-line-dark px-4 py-4">
              <div>
                {heading(Palette, t('Thème'), themeName(getTheme(theme)))}
                <ThemeSwatches theme={theme} onPick={saveTheme} />
              </div>
              <div className="grid grid-cols-2 gap-3">
                <label>{heading(Languages, t('Langue'))}
                  <select className="input h-9 text-sm" value={getLang()} onChange={e => saveLanguage(e.target.value as Lang)}>{LANGUAGES.map(l => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
                <label>{heading(Type, t('Police'))}
                  <select className="input h-9 text-sm" value={font} onChange={e => { setFont(e.target.value); saveFont(e.target.value) }}>{FONTS.map(f => <option key={f.id} value={f.id} style={{ fontFamily: f.family }}>{f.name}</option>)}</select></label>
              </div>
            </div>
            <div className="p-2"><button onClick={logout} className="entry"><LogOut size={18} className="flip" />{t('Se déconnecter')}</button></div>
          </div>
        </>
      )}
      {quick && <QuickSignInDialog onClose={() => setQuick(false)} />}
    </div>
  )
}
