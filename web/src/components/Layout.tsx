import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, Outlet, useNavigate, useRouterState } from '@tanstack/react-router'
import { BookOpen, ChevronDown, Headphones, Home, KeyRound, Languages, Library as LibIcon, LogOut, Menu, Mic, MonitorSmartphone, Package, Palette, Plus, Search, Settings, Type, UserCog, Users, X, BookText, Layers, Gauge } from 'lucide-react'
import { FONTS, savedFont } from '../fonts'
import { saveFont, saveTheme } from '../userPrefs'
import { Avatar } from './Avatar'
import { QuickSignInDialog } from './QuickSignIn'
import { LanguagePicker } from './LanguagePicker'
import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { ExtHeaderButtons, ExtMenuEntries, Svg } from './ExtSlots'
import { ext, useExt } from '../ext'
import { api, type AuthState, type Library, type LibraryKind } from '../api'
import { useMe } from '../auth'
import { currentTheme, THEMES } from '../theme'
import { LogoMark, Wordmark } from './Logo'
import { PlayerBar } from '../player/Player'
import { t } from '../i18n'

export const kindIcon = (k: LibraryKind) => ({ comic: Layers, manga: BookOpen, book: BookText, audiobook: Headphones, podcast: Mic }[k] ?? LibIcon)

export function useLibraries() {
  return useQuery({ queryKey: ['libraries'], queryFn: () => api.get<{ library: Library; hidden: boolean }[]>('api/libraries'), staleTime: 60_000 })
}

/** Header + drawer. The header turns solid once the page scrolls. */
export function Layout() {
  const me = useMe()
  const [drawer, setDrawer] = useState(false)
  const [scrolled, setScrolled] = useState(false)
  const path = useRouterState({ select: s => s.location.pathname })
  const libs = useLibraries()

  useEffect(() => {
    const onScroll = () => setScrolled(window.scrollY > 24)
    onScroll()
    window.addEventListener('scroll', onScroll, { passive: true })
    return () => window.removeEventListener('scroll', onScroll)
  }, [])
  useEffect(() => { setDrawer(false); window.scrollTo(0, 0) }, [path])

  return (
    <div className="min-h-full" style={{ paddingBottom: 'var(--player-h)' }}>
      <header className={`fixed inset-x-0 top-0 z-30 h-16 transition-colors duration-300 ${scrolled ? 'glass border-b border-line-dark' : 'header-fade'}`}>
        <div className="mx-auto flex h-full max-w-[1900px] items-center gap-2 px-3 sm:px-6">
          <button className="btn btn-icon hover:bg-white/10" onClick={() => setDrawer(true)} aria-label={t('Menu')}><Menu size={22} /></button>
          <Link to="/" className="mr-2 flex items-center gap-2.5">
            <LogoMark size={48} />
            <Wordmark height={44} className="-ml-2 hidden sm:block" />
          </Link>
          <LibraryNav libraries={libs.data?.filter(l => !l.hidden).map(l => l.library) ?? []} path={path} admin={me.isAdmin} />
          <ExtHeaderButtons />
          <SearchBox />
          {me.isAdmin && <Link to="/admin" className="btn btn-icon hover:bg-white/10" title={t('Administration')}><Settings size={20} /></Link>}
          <UserMenu />
        </div>
      </header>

      {drawer && <Drawer onClose={() => setDrawer(false)} libraries={libs.data?.map(x => x.library) ?? []} admin={me.isAdmin} path={path} />}
      <main><Outlet /></main>
      <PlayerBar />
    </div>
  )
}

function TopLink({ to, active, children }: { to: string; active: boolean; children: React.ReactNode }) {
  return <Link to={to} className={`shrink-0 whitespace-nowrap rounded-lg px-3 py-1.5 text-sm font-semibold transition-colors ${active ? 'text-accent' : 'text-fg/85 hover:bg-white/10 hover:text-fg'}`}>{children}</Link>
}

/**
 * Every library in the header, however many there are: as many as fit are shown, the rest go in
 * a "More" menu (on a phone, all of them).
 */
function LibraryNav({ libraries, path, admin }: { libraries: Library[]; path: string; admin: boolean }) {
  const box = useRef<HTMLDivElement>(null)
  const measure = useRef<HTMLDivElement>(null)
  const [fit, setFit] = useState(libraries.length)
  const [open, setOpen] = useState(false)
  const key = libraries.map(l => `${l.id}:${l.name}`).join('|')
  useLayoutEffect(() => {
    const el = box.current, m = measure.current
    if (!el || !m) return
    const calc = () => {
      const widths = Array.from(m.children).map(c => (c as HTMLElement).offsetWidth + 4)
      const home = widths.shift() ?? 0
      const avail = el.clientWidth - home
      const total = widths.reduce((a, b) => a + b, 0)
      if (total <= avail) { setFit(widths.length); return }
      const more = 120
      let used = 0, n = 0
      for (const w of widths) { if (used + w + more > avail) break; used += w; n++ }
      setFit(n)
    }
    calc()
    const ro = new ResizeObserver(calc)
    ro.observe(el)
    void document.fonts?.ready.then(calc)
    return () => ro.disconnect()
  }, [key])
  useEffect(() => setOpen(false), [path])
  const shown = libraries.slice(0, fit)
  const rest = libraries.slice(fit)
  const restActive = rest.some(l => path === `/library/${l.id}`)
  return (
    <div ref={box} className="relative flex min-w-0 flex-1 items-center gap-1">
      {/* Invisible copy used to measure each link. */}
      <div ref={measure} aria-hidden className="pointer-events-none invisible absolute left-0 top-0 flex gap-1">
        <span className="whitespace-nowrap px-3 py-1.5 text-sm font-semibold">{t('Accueil')}</span>
        {libraries.map(l => <span key={l.id} className="whitespace-nowrap px-3 py-1.5 text-sm font-semibold">{l.name}</span>)}
      </div>
      <nav className="hidden min-w-0 items-center gap-1 sm:flex">
        <TopLink to="/" active={path === '/'}>{t('Accueil')}</TopLink>
        {shown.map(l => <TopLink key={l.id} to={`/library/${l.id}`} active={path === `/library/${l.id}`}>{l.name}</TopLink>)}
      </nav>
      {(rest.length > 0 || libraries.length > 0) && (
        <div className={`relative ${rest.length > 0 ? '' : 'sm:hidden'}`}>
          <button onClick={() => setOpen(v => !v)} className={`flex items-center gap-1 whitespace-nowrap rounded-lg px-3 py-1.5 text-sm font-semibold ${restActive ? 'text-accent' : 'text-fg/85 hover:bg-white/10'}`}>
            <LibIcon size={18} className="sm:hidden" /><span className="hidden sm:inline">{t('Plus')}</span><ChevronDown size={15} />
          </button>
          {open && (
            <>
              <div className="fixed inset-0 z-40" onClick={() => setOpen(false)} />
              <div className="glass absolute left-0 top-10 z-50 max-h-[70vh] w-64 overflow-y-auto rounded-xl border border-line-dark p-1.5 shadow-2xl fade-in">
                {/* On a phone the menu holds every library; on a wider screen only those that did not fit. */}
                {libraries.map((l, i) => {
                  const Icon = kindIcon(l.kind)
                  return (
                    <Link key={l.id} to="/library/$id" params={{ id: String(l.id) }} className={`${i < fit ? 'sm:hidden' : ''} flex items-center gap-3 rounded-lg px-3 py-2 text-sm ${path === `/library/${l.id}` ? 'bg-accent-soft text-accent' : 'hover:bg-white/8'}`}>
                      <Icon size={17} />{l.name}
                    </Link>
                  )
                })}
                {admin && <Link to="/admin/libraries" className="mt-1 flex items-center gap-3 rounded-lg border-t border-line-dark px-3 py-2 text-sm text-dim hover:bg-white/8"><Plus size={17} />{t('Gérer les bibliothèques')}</Link>}
              </div>
            </>
          )}
        </div>
      )}
      <div className="flex-1" />
    </div>
  )
}

function Drawer({ onClose, libraries, admin, path }: { onClose: () => void; libraries: Library[]; admin: boolean; path: string }) {
  useExt()
  const pages = ext.pages().filter(p => p.menu !== false)
  const item = (to: string, label: string, Icon: typeof Home) => (
    <Link to={to} className={`flex items-center gap-3 rounded-lg px-3 py-2.5 text-sm font-medium ${path === to ? 'bg-accent-soft text-accent' : 'hover:bg-white/8'}`}><Icon size={19} />{label}</Link>
  )
  return (
    <div className="fixed inset-0 z-50 fade-in" onClick={onClose}>
      <div className="absolute inset-0 bg-black/50" />
      <aside className="absolute inset-y-0 left-0 w-72 overflow-y-auto border-r border-line-dark p-4" style={{ background: 'var(--drawer)' }} onClick={e => e.stopPropagation()}>
        <div className="mb-6 flex items-center justify-between">
          <Link to="/" className="flex items-center"><LogoMark size={48} /><Wordmark height={38} /></Link>
          <button className="btn btn-icon h-8 w-8 hover:bg-white/10" onClick={onClose}><X size={18} /></button>
        </div>
        <nav className="space-y-1">
          {item('/', t('Accueil'), Home)}
          <div className="label px-3 pt-4">{t('Bibliothèques')}</div>
          {libraries.map(l => <div key={l.id}>{item(`/library/${l.id}`, l.name, kindIcon(l.kind))}</div>)}
          {pages.length > 0 && <div className="pt-3">{pages.map(p => (
            <Link key={p.path} to={p.path} className={`flex items-center gap-3 rounded-lg px-3 py-2.5 text-sm font-medium ${path === p.path ? 'bg-accent-soft text-accent' : 'hover:bg-white/8'}`}>
              <Svg html={p.icon} className="ath-header-icon" />{p.title}{!!p.badge && <span className="ml-auto rounded-full bg-accent px-1.5 text-xs font-bold text-black">{p.badge}</span>}
            </Link>
          ))}</div>}
          {admin && (
            <>
              <div className="label px-3 pt-4">{t('Administration')}</div>
              {item('/admin', t('Tableau de bord'), Gauge)}
              {item('/admin/libraries', t('Bibliothèques'), LibIcon)}
              {item('/admin/metadata', t('Métadonnées'), BookText)}
              {item('/admin/users', t('Utilisateurs'), Users)}
              {item('/admin/apikeys', t('Clés API'), KeyRound)}
              {item('/admin/plugins', t('Plugins'), Package)}
              {item('/admin/settings', t('Réglages'), Settings)}
            </>
          )}
        </nav>
      </aside>
    </div>
  )
}

function SearchBox() {
  const navigate = useNavigate()
  const [open, setOpen] = useState(false)
  const [q, setQ] = useState('')
  const input = useRef<HTMLInputElement>(null)
  useEffect(() => { if (open) input.current?.focus() }, [open])
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === '/' && !(e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement)) { e.preventDefault(); setOpen(true) } }
    // Plugins open it too (a rebound search key).
    const onOpen = () => setOpen(true)
    window.addEventListener('keydown', onKey)
    window.addEventListener('ath:open-search', onOpen)
    return () => { window.removeEventListener('keydown', onKey); window.removeEventListener('ath:open-search', onOpen) }
  }, [])
  const submit = (e: React.FormEvent) => { e.preventDefault(); if (q.trim()) void navigate({ to: '/search', search: { q: q.trim() } }) }
  return open ? (
    <form onSubmit={submit} className="relative w-[min(22rem,55vw)]">
      <Search size={16} className="absolute left-3 top-1/2 -translate-y-1/2 text-dim" />
      <input ref={input} className="input h-9 rounded-full pl-9" placeholder={t('Rechercher…')} value={q} onChange={e => setQ(e.target.value)} onBlur={() => !q && setOpen(false)} />
    </form>
  ) : (
    <button className="btn btn-icon hover:bg-white/10" onClick={() => setOpen(true)} title={t('Rechercher (/)')}><Search size={20} /></button>
  )
}

function UserMenu() {
  const me = useMe()
  const qc = useQueryClient()
  const [open, setOpen] = useState(false)
  const [theme, setTheme] = useState(currentTheme)
  const [font, setFont] = useState(savedFont)
  const quickOn = qc.getQueryData<AuthState>(['auth'])?.quick !== false
  const [quick, setQuick] = useState(false)
  const pick = (id: string) => { setTheme(id); saveTheme(id) }
  const logout = async () => { await api.post('api/auth/logout'); qc.clear(); location.reload() }
  return (
    <div className="relative">
      <button className="ml-1" onClick={() => setOpen(v => !v)} title={me.name}><Avatar name={me.name} k={me.avatar} size={36} /></button>
      {open && (
        <>
          <div className="fixed inset-0 z-40" onClick={() => setOpen(false)} />
          <div className="glass absolute right-0 top-11 z-50 max-h-[calc(100dvh-4.5rem)] w-72 overflow-y-auto rounded-xl border border-line-dark p-2 shadow-2xl fade-in">
            <div className="px-3 py-2">
              <div className="font-semibold">{me.name}</div>
              <div className="text-xs text-dim">{me.isAdmin ? t('Administrateur') : t('Utilisateur')}</div>
            </div>
            {quickOn && <button onClick={() => { setOpen(false); setQuick(true) }} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-sm hover:bg-white/8"><MonitorSmartphone size={16} />{t('Connexion rapide')}</button>}
            <div className="my-1 border-t border-line-dark" />
            <div className="label flex items-center gap-2 px-3 pt-1"><Languages size={13} />{t('Langue')}</div>
            <LanguagePicker save={me.preferences} />
            <div className="my-1 border-t border-line-dark" />
            <div className="label flex items-center gap-2 px-3 pt-1"><Palette size={13} />{t('Thème')}</div>
            <div className="grid max-h-56 grid-cols-2 gap-1 overflow-y-auto p-1">
              {THEMES.map(th => (
                <button key={th.id} onClick={() => pick(th.id)} className={`flex items-center gap-2 rounded-lg px-2 py-1.5 text-left text-xs ${theme === th.id ? 'bg-white/12 text-fg' : 'text-dim hover:bg-white/8'}`}>
                  <span className="h-3.5 w-3.5 shrink-0 rounded-full border border-white/20" style={{ background: th.accent }} />{t(th.name)}
                </button>
              ))}
            </div>
            <div className="my-1 border-t border-line-dark" />
            <div className="label flex items-center gap-2 px-3 pt-1"><Type size={13} />{t('Police')}</div>
            <div className="grid max-h-40 grid-cols-2 gap-1 overflow-y-auto p-1">
              {FONTS.map(f => (
                <button key={f.id} onClick={() => { setFont(f.id); saveFont(f.id) }} style={{ fontFamily: f.family }}
                  className={`rounded-lg px-2 py-1.5 text-left text-xs ${font === f.id ? 'bg-white/12 text-fg' : 'text-dim hover:bg-white/8'}`}>{f.name}</button>
              ))}
            </div>
            <div className="my-1 border-t border-line-dark" />
            <ExtMenuEntries onPick={() => setOpen(false)} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-sm hover:bg-white/8" />
            <Link to="/profile" onClick={() => setOpen(false)} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-sm hover:bg-white/8"><UserCog size={16} />{t('Mon profil')}</Link>
            <button onClick={logout} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-sm hover:bg-white/8"><LogOut size={16} />{t('Se déconnecter')}</button>
          </div>
        </>
      )}
      {quick && <QuickSignInDialog onClose={() => setQuick(false)} />}
    </div>
  )
}
