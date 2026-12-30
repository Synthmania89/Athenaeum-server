import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, Outlet, useRouterState } from '@tanstack/react-router'
import { ChevronDown, CloudOff, History, Home, Library as LibIcon, LogOut, Menu, MonitorSmartphone, Plus, Search, Settings, Sparkles, UserCog } from 'lucide-react'
import { Avatar } from './Avatar'
import { QuickSignInDialog } from './QuickSignIn'
import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { ExtHeaderButtons, ExtMenuEntries, Svg } from './ExtSlots'
import { ext, useExt } from '../ext'
import { api, type AuthState, type Library } from '../api'
import { BackForward } from './BackForward'
import { useMe } from '../auth'
import { useHere } from '../here'
import { byeOffline, useOffline } from '../offline'
import { NewsDialog, Tour } from './Welcome'
import { KeptPage } from '../pages/Kept'
import { ExtOutlet } from './ExtUi'
import { DisplayButton } from './DisplayMenu'
import { kindIcon } from './LibraryIcon'
import { LogoMark, Wordmark } from './Logo'
import { Peek } from './Peek'
import { PlayerBar } from '../player/Player'
import { DropAnywhere } from './AddBooks'
import { SearchEverywhere } from './SearchEverywhere'
import { inOrder, SideMenu, useSide } from './SideMenu'
import { t } from '../i18n'

/** Only the page itself is "current", not the ones above it. */
export const EXACT = { exact: true }

export { kindIcon }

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
  const all = inOrder(libs.data), libraries = all.filter(l => !l.hidden).map(l => l.library)
  const { side, wide, setSide } = useSide(), pinned = wide && side !== 'closed'
  const [seeking, setSeeking] = useState(false)
  useEffect(() => {
    const open = () => setSeeking(true)
    const onKey = (e: KeyboardEvent) => {
      const typing = e.target instanceof HTMLElement && e.target.closest('input, textarea, select, [contenteditable=true]')
      if ((e.key === '/' && !typing && !e.ctrlKey && !e.metaKey && !e.altKey) || (e.key.toLowerCase() === 'k' && (e.ctrlKey || e.metaKey) && !e.shiftKey)) { e.preventDefault(); open() }
    }
    // Plugins open it too (a search key of one's own).
    window.addEventListener('keydown', onKey); window.addEventListener('ath:open-search', open)
    return () => { window.removeEventListener('keydown', onKey); window.removeEventListener('ath:open-search', open) }
  }, [])
  useExt()
  const here = useHere()
  const open = path.startsWith('/library/') ? Number(path.slice(9)) : here
  // The libraries, then the pages of plugins that asked for a place there.
  const tabs: Tab[] = [
    ...libraries.map(l => { const Icon = kindIcon(l.kind, l.category, l.icon); return { id: `l${l.id}`, to: `/library/${l.id}`, name: l.name, icon: <Icon />, on: l.id === open } }),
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
    <div className="min-h-full" data-side={pinned ? side : undefined} style={{ paddingBottom: 'calc(var(--player-h) + var(--nav-h))' }}>
      <header className="bar" data-scrolled={scrolled}>
        <button data-tour="menu" className="btn btn-icon hidden h-10 w-10 hover:bg-fg/10 sm:inline-flex" onClick={() => pinned ? setSide(side === 'open' ? 'slim' : 'open') : setDrawer(true)} title={pinned ? side === 'open' ? t('Réduire le menu') : t('Agrandir le menu') : t('Menu')} aria-label={t('Menu')}><Menu size={21} /></button>
        <BackForward />
        <Link to="/" className="me-1 flex min-w-0 items-center gap-2 sm:shrink-0" aria-label={t('Accueil')}>
          <span className="shrink-0"><LogoMark size={44} /></span>
          <Wordmark height={42} className="-ms-2 min-w-0 min-[400px]:block sm:hidden lg:block" />
        </Link>
        {pinned ? <div className="flex-1" /> : <LibraryNav tabs={tabs} path={path} admin={me.isAdmin} />}
        <div className="tray">
          {offline && <Link to="/kept" className="chip me-1 inline-flex items-center gap-1.5 whitespace-nowrap"><CloudOff size={15} />{t('Hors ligne')}</Link>}
          <ExtHeaderButtons />
          <DisplayButton />
          <button data-tour="find" className="find-open" onClick={() => setSeeking(true)} title={t('Rechercher (Ctrl+K)')} aria-label={t('Rechercher')}><Search size={17} /><span>{t('Rechercher…')}</span><kbd>/</kbd></button>
          {me.isAdmin && <Link to="/admin" className="btn btn-icon hidden sm:inline-flex" title={t('Administration')} aria-label={t('Administration')} aria-current={path.startsWith('/admin') ? 'page' : undefined}><Settings size={20} /></Link>}
        </div>
        <UserMenu />
      </header>

      {pinned && <SideMenu way={side === 'slim' ? 'slim' : 'open'} all={all} admin={me.isAdmin} path={path} here={open} onPin={() => setSide('closed')} />}
      {drawer && <Drawer onClose={() => setDrawer(false)}><SideMenu way="drawer" all={all} admin={me.isAdmin} path={path} here={open} onPin={wide ? () => { setSide('open'); setDrawer(false) } : undefined} onClose={() => setDrawer(false)} /></Drawer>}
      {seeking && <SearchEverywhere onClose={() => setSeeking(false)} />}
      <main>{offline && path !== when.current ? <KeptPage /> : <Outlet />}</main>
      <PlayerBar />
      <Peek />
      <ExtOutlet />
      <DropAnywhere />
      <Dock path={path} tabs={tabs} admin={me.isAdmin} onMenu={() => setDrawer(true)} onSeek={() => setSeeking(true)} />
    </div>
  )
}

/** Another page of the same plugin: one collection, next to the page of all of them. */
export const tabOn = (mine: string, path: string) => path.startsWith(`${mine.split('/').slice(0, 3).join('/')}/`)
interface Tab { id: string; to: string; name: string; icon: ReactNode; on: boolean }

/** On a phone: where the thumb is. */
function Dock({ path, tabs, admin, onMenu, onSeek }: { path: string; tabs: Tab[]; admin: boolean; onMenu: () => void; onSeek: () => void }) {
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
      <nav data-tour="dock" className="dock sm:hidden" aria-label={t('Menu')}>
        <Link to="/" aria-current={path === '/' && !open ? 'page' : undefined}><Home />{t('Accueil')}</Link>
        <button onClick={() => setOpen(v => !v)} aria-expanded={open} aria-current={inLibrary ? 'page' : undefined}><LibIcon />{t('Bibliothèques')}</button>
        <button onClick={onSeek} aria-current={path === '/search' ? 'page' : undefined}><Search />{t('Recherche')}</button>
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

/** What slides over the page: the menu, when it is not kept beside it. */
function Drawer({ onClose, children }: { onClose: () => void; children: ReactNode }) {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose])
  return <div className="fixed inset-0 z-50 bg-black/50 fade-in" onClick={onClose}><aside className="drawer pop absolute inset-y-2 start-2 w-[min(19rem,calc(100vw-1rem))]" onClick={e => e.stopPropagation()}>{children}</aside></div>
}

function UserMenu() {
  const me = useMe()
  const qc = useQueryClient()
  const [open, setOpen] = useState(false)
  const quickOn = qc.getQueryData<AuthState>(['auth'])?.quick !== false
  const [quick, setQuick] = useState(false), [news, setNews] = useState<'news' | 'tour' | null>(null)
  const logout = async () => { await api.post('api/auth/logout'); await byeOffline(); qc.clear(); location.reload() }
  return (
    <div className="relative">
      <button data-tour="me" className="ms-1 block rounded-full ring-2 ring-transparent transition hover:ring-accent" onClick={() => setOpen(v => !v)} aria-expanded={open} title={me.name}><Avatar name={me.name} k={me.avatar} size={40} /></button>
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
              <Link to="/history" onClick={() => setOpen(false)} className="entry"><History size={18} />{t('Mes lectures')}</Link>
              {quickOn && <button onClick={() => { setOpen(false); setQuick(true) }} className="entry"><MonitorSmartphone size={18} />{t('Connexion rapide')}</button>}
              <button onClick={() => { setOpen(false); setNews('news') }} className="entry"><Sparkles size={18} />{t('Nouveautés et visite')}</button>
              <ExtMenuEntries onPick={() => setOpen(false)} className="entry" />
            </div>
            <div className="mx-4 border-t border-line-dark" />
            <div className="p-2"><button onClick={logout} className="entry"><LogOut size={18} className="flip" />{t('Se déconnecter')}</button></div>
          </div>
        </>
      )}
      {quick && <QuickSignInDialog onClose={() => setQuick(false)} />}
      {news === 'news' && <NewsDialog onClose={() => setNews(null)} onTour={() => setNews('tour')} />}
      {news === 'tour' && <Tour onClose={() => setNews(null)} />}
    </div>
  )
}
