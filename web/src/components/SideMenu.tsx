import { useQueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { Anchor, BookPlus, ArrowDown, ArrowUp, Check, ChevronDown, Compass, Eye, EyeOff, Feather, Home, Info, PanelLeftClose, PanelLeftOpen, Settings, SlidersHorizontal, Smartphone, X, type LucideIcon } from 'lucide-react'
import { useEffect, useState, type ReactNode } from 'react'
import type { Library } from '../api'
import { useMay } from '../auth'
import { ext, useExt } from '../ext'
import { num, t } from '../i18n'
import { canKeep, inBrowser, useOffline } from '../offline'
import { saveHiddenLibraries, savePref } from '../userPrefs'
import { Svg } from './ExtSlots'
import { EXACT, kindIcon, tabOn } from './Layout'
import { LogoMark, Wordmark } from './Logo'

export type SideWay = 'open' | 'slim' | 'closed'
type Listed = { library: Library; hidden: boolean }
const SIDE = 'ath.side', ORDER = 'ath.libs.order', FOLDED = 'ath.side.folded'
const read = (k: string) => { try { return localStorage.getItem(k) ?? '' } catch { return '' } }

/** Whether the menu stays beside the page, whole or as a rail of icons. Only where there is room for both. */
export function useSide() {
  const [side, set] = useState<SideWay>(() => (['open', 'slim'].includes(read(SIDE)) ? read(SIDE) as SideWay : 'closed'))
  const [wide, setWide] = useState(() => matchMedia('(min-width: 1080px)').matches)
  useEffect(() => {
    const m = matchMedia('(min-width: 1080px)'), on = () => setWide(m.matches), prefs = () => set(['open', 'slim'].includes(read(SIDE)) ? read(SIDE) as SideWay : 'closed')
    m.addEventListener('change', on); window.addEventListener('ath:prefs', prefs)
    return () => { m.removeEventListener('change', on); window.removeEventListener('ath:prefs', prefs) }
  }, [])
  return { side, wide, setSide: (v: SideWay) => { set(v); savePref(SIDE, v) } }
}

/** The libraries in the order this person put them; the ones they never moved keep the order of the server, after. */
export function inOrder(libs: Listed[] | undefined): Listed[] {
  const mine = read(ORDER).split(',').map(Number)
  const at = (l: Listed) => { const i = mine.indexOf(l.library.id); return i < 0 ? 1e6 : i }
  return [...(libs ?? [])].sort((a, b) => at(a) - at(b))
}

/** The menu: everything that can be opened, the same one kept beside the page, reduced to its icons, or sliding over it. */
export function SideMenu({ way, all, admin, path, here, onPin, onClose }: { way: 'open' | 'slim' | 'drawer'; all: Listed[]; admin: boolean; path: string; here: number | null; onPin?: () => void; onClose?: () => void }) {
  const shelf = useOffline()
  useExt()
  const qc = useQueryClient(), slim = way === 'slim', may = useMay()
  const [folded, setFolded] = useState(() => read(FOLDED).split(',').filter(Boolean)), [editing, setEditing] = useState(false), [list, setList] = useState(all)
  useEffect(() => { if (!editing) setList(all) }, [all, editing])
  const fold = (id: string) => { const n = folded.includes(id) ? folded.filter(x => x !== id) : [...folded, id]; setFolded(n); savePref(FOLDED, n.join(',')) }
  const change = (n: Listed[]) => { setList(n); savePref(ORDER, n.map(x => x.library.id).join(',')); saveHiddenLibraries(n.filter(x => x.hidden).map(x => x.library.id)); qc.setQueryData(['libraries'], n) }
  const move = (i: number, d: number) => { const n = [...list]; [n[i], n[i + d]] = [n[i + d], n[i]]; change(n) }
  const item = (to: string, name: string, Icon: LucideIcon, more?: { on?: boolean; count?: number }) => (
    <Link key={to} to={to} activeOptions={EXACT} title={slim ? name : undefined} aria-label={slim ? name : undefined} aria-current={more?.on || path === to ? 'page' : undefined}><Icon /><span>{name}</span>{!!more?.count && <em>{num(more.count)}</em>}</Link>)
  const group = (id: string, name: string, children: ReactNode, tool?: ReactNode) => (
    <div className="side-group" key={id}>
      <div className="side-name"><button type="button" onClick={() => fold(id)} aria-expanded={!folded.includes(id)}><ChevronDown size={14} />{name}</button>{tool}</div>
      {(slim || !folded.includes(id)) && children}
    </div>)
  const pages = ext.pages().filter(p => p.menu !== false && !p.mine), own = ext.side()
  const shown = all.filter(l => !l.hidden)
  return (
    <div className="side-menu" data-way={way}>
      {way === 'drawer' && <div className="side-top"><Link to="/" className="flex min-w-0 items-center"><LogoMark size={42} /><Wordmark height={34} /></Link><button className="btn btn-icon h-9 w-9 hover:bg-fg/10" onClick={onClose} aria-label={t('Fermer')}><X size={18} /></button></div>}
      <nav className="side side-tall side-scroll" aria-label={t('Menu')}>
        {item('/', t('Accueil'), Home)}
        {item('/books', t('Explorer'), Compass)}
        {item('/people', t('Auteurs et narrateurs'), Feather)}
        {may('add') && <button type="button" onClick={() => { onClose?.(); window.dispatchEvent(new Event('ath:add-books')) }} title={slim ? t('Ajouter des livres') : undefined} aria-label={slim ? t('Ajouter des livres') : undefined}><BookPlus /><span>{t('Ajouter des livres')}</span></button>}
        {may('shelve') && !admin && item('/admin/quay', t('Le quai'), Anchor)}
        {canKeep && (!inBrowser || shelf.items.length > 0) && item('/kept', t('Sur cet appareil'), Smartphone)}
        {all.length > 0 && group('libs', t('Bibliothèques'), editing && !slim ? (
          <div className="side-edit">{list.map((l, i) => { const Icon = kindIcon(l.library.kind, l.library.category, l.library.icon); return (
            <div key={l.library.id} data-hidden={l.hidden}><Icon /><span>{l.library.name}</span>
              <button type="button" disabled={i === 0} onClick={() => move(i, -1)} aria-label={t('Monter')} title={t('Monter')}><ArrowUp /></button>
              <button type="button" disabled={i === list.length - 1} onClick={() => move(i, 1)} aria-label={t('Descendre')} title={t('Descendre')}><ArrowDown /></button>
              <button type="button" aria-pressed={!l.hidden} onClick={() => change(list.map(x => x === l ? { ...x, hidden: !x.hidden } : x))} aria-label={l.hidden ? t('Montrer') : t('Cacher')} title={l.hidden ? t('Montrer') : t('Cacher')}>{l.hidden ? <EyeOff /> : <Eye />}</button></div>) })}
            <p>{t('L\'ordre et ce qui est caché ne valent que pour vous, dans tous les menus.')}</p></div>
        ) : <>{shown.map(l => item(`/library/${l.library.id}`, l.library.name, kindIcon(l.library.kind, l.library.category, l.library.icon), { on: l.library.id === here, count: l.library.itemCount }))}{shown.length === 0 && !slim && <p className="px-3.5 text-sm text-dim">{t('Toutes sont cachées.')}</p>}</>,
        !slim && <button type="button" className="side-tool" aria-pressed={editing} onClick={() => setEditing(v => !v)} title={editing ? t('Terminé') : t('Ranger ou cacher')} aria-label={editing ? t('Terminé') : t('Ranger ou cacher')}>{editing ? <Check size={15} /> : <SlidersHorizontal size={14} />}</button>)}
        {own.length > 0 && group('own', t('À portée de main'), own.map(e => <Link key={e.path} to={e.path} title={slim ? e.label : undefined} aria-current={path === e.path ? 'page' : undefined}><Svg html={e.icon} className="ath-header-icon" /><span>{e.label}</span>{!!e.count && <em>{num(e.count)}</em>}</Link>))}
        {pages.length > 0 && group('pages', t('Plugins'), pages.map(p => (
          <Link key={p.path} to={p.path} title={slim ? p.title : undefined} aria-label={slim ? p.title : undefined} aria-current={path === p.path || (p.tab && tabOn(p.path, path)) ? 'page' : undefined}>
            <Svg html={p.icon} className="ath-header-icon" /><span>{p.title}</span>{!!p.badge && <b>{p.badge}</b>}
          </Link>
        )))}
      </nav>
      <div className="side-foot">
        {onPin && (way === 'drawer'
          ? <button type="button" onClick={onPin} title={t('Garder le menu ouvert')} aria-label={t('Garder le menu ouvert')}><PanelLeftOpen /></button>
          : <button type="button" onClick={onPin} title={t('Fermer le menu')} aria-label={t('Fermer le menu')}><PanelLeftClose /></button>)}
        <Link to="/sources" title={t('Sources et crédits')} aria-label={t('Sources et crédits')} aria-current={path === '/sources' ? 'page' : undefined}><Info /></Link>
        {admin && way === 'drawer' && <Link to="/admin" className="sm:hidden!" aria-current={path.startsWith('/admin') ? 'page' : undefined}><Settings /><span>{t('Administration')}</span></Link>}
      </div>
    </div>
  )
}
