import { useQuery } from '@tanstack/react-query'
import { useNavigate } from '@tanstack/react-router'
import { BookText, Clock3, CornerDownLeft, Moon, ScanBarcode, Search, SlidersHorizontal, Tag, User, type LucideIcon } from 'lucide-react'
import { lazy, Suspense, useDeferredValue, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { api, img, itemLabel, type ItemCard, type LibraryKind, type PersonCard, type SeriesCard } from '../api'
import { useMe } from '../auth'
import { saveDensity, useLook } from '../cardSize'
import { ext, useExt } from '../ext'
import { findSpots } from '../goto'
import { t } from '../i18n'
import { usePlayer } from '../player/Player'
import { plain } from '../reader/textOf'
import { getTheme, isLight, useCurrentTheme, useThemes } from '../theme'
import { saveTheme } from '../userPrefs'
import { Svg } from './ExtSlots'
import { kindIcon, useLibraries } from './Layout'

const Scan = lazy(() => import('./Scan'))
interface Line { key: string; name: ReactNode; about?: ReactNode; pic?: string | null; round?: boolean; Icon?: LucideIcon; svg?: string; run: () => void }
interface Results { people?: PersonCard[]; series: { card: SeriesCard; libraryName: string; kind: LibraryKind }[]; items: { card: ItemCard; seriesName: string; kind: LibraryKind }[] }
const LAST = 'ath.search.last'
const lately = (): string[] => { try { return (JSON.parse(localStorage.getItem(LAST) ?? '[]') as string[]).slice(0, 6) } catch { return [] } }

/** One field for everything: a book, a person, a library, a page, a setting, something to do. Ctrl+K or "/" opens it, from anywhere. */
export function SearchEverywhere({ onClose }: { onClose: () => void }) {
  useExt()
  const go = useNavigate(), me = useMe(), libs = useLibraries(), look = useLook(), player = usePlayer(), theme = getTheme(useCurrentTheme()), themes = useThemes()
  const [text, setText] = useState(''), q = useDeferredValue(text.trim()), [at, setAt] = useState(0), box = useRef<HTMLDivElement>(null), field = useRef<HTMLInputElement>(null)
  const [scan, setScan] = useState(false)
  const { data, isFetching } = useQuery({ queryKey: ['search', 'quick', q], queryFn: () => api.get<Results>(`api/search?q=${encodeURIComponent(q)}&limit=6`), enabled: q.length > 1, placeholderData: p => p, staleTime: 30_000 })
  const to = (path: string, hash?: string) => { onClose(); const [p, s] = path.split('?'); void go({ to: p, ...(s ? { search: Object.fromEntries(new URLSearchParams(s)) as never } : {}), ...(hash ? { hash } : {}) }) }
  const keep = () => { try { if (q.length > 1) localStorage.setItem(LAST, JSON.stringify([q, ...lately().filter(x => x !== q)].slice(0, 6))) } catch { /* off */ } }
  const twin = themes.find(x => x.id !== theme.id && x.family && x.family === theme.family) ?? themes.find(x => isLight(x) !== isLight(theme) && !x.group)

  const groups = useMemo(() => {
    const out: { name: string; lines: Line[] }[] = [], low = plain(q), has = (s: string) => low.split(/\s+/).every(w => plain(s).includes(w))
    if (!q) {
      const last = lately(); if (last.length) out.push({ name: t('Cherché récemment'), lines: last.map(x => ({ key: `last${x}`, name: x, Icon: Clock3, run: () => { setText(x); field.current?.focus() } })) })
    } else if (data && q.length > 1) {
      const books: Line[] = [
        ...data.series.slice(0, 5).map(s => ({ key: `s${s.card.id}`, name: s.card.only ? itemLabel(s.card.only as never, { series: s.card.name, kind: s.kind, alone: true }) : s.card.name, about: [s.card.authors, s.libraryName].filter(Boolean).join(', '), pic: s.card.cover, Icon: kindIcon(s.kind), run: () => { keep(); to(s.card.itemId ? `/item/${s.card.itemId}` : `/series/${s.card.id}`) } })),
        ...data.items.filter(i => !data.series.some(s => s.card.itemId === i.card.id)).slice(0, 5).map(i => ({ key: `i${i.card.id}`, name: itemLabel(i.card, { series: i.seriesName, kind: i.kind }), about: i.seriesName, pic: i.card.cover, Icon: BookText, run: () => { keep(); to(`/item/${i.card.id}`) } }))]
      if (books.length) out.push({ name: t('Livres'), lines: books.slice(0, 8) })
      if (data.people?.length) out.push({ name: t('Personnes'), lines: data.people.slice(0, 4).map(p => ({ key: `p${p.id}`, name: p.name, pic: p.portrait, round: true, Icon: User, run: () => { keep(); to(`/person/${p.id}`) } })) })
    }
    if (q) {
      const places: Line[] = [
        ...(libs.data ?? []).filter(l => has(l.library.name)).map(l => ({ key: `l${l.library.id}`, name: l.library.name, about: t('Bibliothèque'), Icon: kindIcon(l.library.kind, l.library.category, l.library.icon), run: () => to(`/library/${l.library.id}`) })),
        ...ext.pages().filter(p => p.menu !== false && has(p.title)).map(p => ({ key: p.path, name: p.title, svg: p.icon, run: () => to(p.path) })),
        ...findSpots(q, me.isAdmin, t).map(s => ({ key: s.to + (s.hash ?? ''), name: t(s.name), about: s.of ? t(s.of) : undefined, Icon: s.Icon, run: () => to(s.to, s.hash) }))]
      if (places.length) out.push({ name: t('Aller à'), lines: places.slice(0, 8) })
    }
    const deeds: (Line & { words: string })[] = [
      ...(twin ? [{ key: 'tone', name: isLight(theme) ? t('Passer au thème sombre') : t('Passer au thème clair'), Icon: Moon, words: 'thème sombre clair nuit jour dark light', run: () => { saveTheme(twin.id); onClose() } }] : []),
      { key: 'dense', name: look.density === 'compact' ? t('Des pages plus aérées') : t('Des pages plus compactes'), Icon: SlidersHorizontal, words: 'densité compact taille dense', run: () => { saveDensity(look.density === 'compact' ? 'airy' : 'compact'); onClose() } },
      { key: 'scan', name: t('Est-ce que je l\'ai déjà ?'), about: t('Le code-barres d\'un livre'), Icon: ScanBarcode, words: 'scanner code barres isbn caméra barcode scan librairie', run: () => setScan(true) },
      ...(player.item ? [{ key: 'play', name: player.playing ? t('Mettre en pause') : t('Reprendre l\'écoute'), about: player.item.seriesName, Icon: BookText, words: 'pause lecture écouter play', run: () => { player.toggle(); onClose() } }] : []),
      ...[...ext.header(), ...ext.menu()].map((m, n) => ({ key: `m${n}`, name: m.label, svg: m.icon, words: '', run: () => { onClose(); m.run() } })),
      ...ext.commands().map((c, n) => ({ key: `c${n}`, name: c.label, svg: c.icon, words: c.title ?? '', run: () => { onClose(); c.run() } })),
    ]
    const some = q ? deeds.filter(d => has(`${typeof d.name === 'string' ? d.name : ''} ${d.words}`)) : deeds.slice(0, 5)
    if (some.length) out.push({ name: q ? t('Faire') : t('Raccourcis'), lines: some.slice(0, 6) })
    return out
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [q, data, libs.data, look.density, player.playing, player.item, theme.id, themes])
  const all = groups.flatMap(g => g.lines), last: Line | null = q.length > 1 ? { key: 'all', name: t('Tous les résultats pour « {q} »', { q }), Icon: Search, run: () => { keep(); to(`/search?q=${encodeURIComponent(q)}`) } } : null
  const lines = last ? [...all, last] : all
  useEffect(() => setAt(0), [q])
  useEffect(() => { box.current?.querySelector('[data-at=true]')?.scrollIntoView({ block: 'nearest' }) }, [at])
  const onKey = (e: React.KeyboardEvent) => {
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); setAt(n => (n + (e.key === 'ArrowDown' ? 1 : -1) + lines.length) % Math.max(1, lines.length)) }
    else if (e.key === 'Enter') { e.preventDefault(); lines[at]?.run() }
    else if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); if (text) setText(''); else onClose() }
  }
  if (scan) return <Suspense fallback={null}><Scan onClose={onClose} /></Suspense>
  let n = -1
  const line = (l: Line) => { n++; const mine = n; return (
    <button key={l.key} type="button" role="option" aria-selected={mine === at} data-at={mine === at} className="seek-line" onPointerMove={() => { if (mine !== at) setAt(mine) }} onClick={l.run}>
      <span className={`seek-pic ${l.pic ? 'has-pic' : ''} ${l.round ? 'is-round' : ''}`}>{l.pic ? <img src={img(l.pic, 100)} alt="" /> : l.svg ? <Svg html={l.svg} /> : l.Icon ? <l.Icon size={18} /> : <Tag size={18} />}</span>
      <span className="min-w-0 flex-1"><b>{l.name}</b>{l.about && <small>{l.about}</small>}</span>{mine === at && <CornerDownLeft size={15} className="flip text-dim" />}</button>) }
  return (
    <div className="seek-shade" onPointerDown={e => { if (e.target === e.currentTarget) onClose() }}>
      <div className="seek pop" role="dialog" aria-label={t('Rechercher')} onKeyDown={onKey}>
        <label className="seek-field"><Search size={20} className={isFetching ? 'animate-pulse' : ''} /><input ref={field} autoFocus value={text} onChange={e => setText(e.target.value)} placeholder={t('Un livre, une personne, un réglage…')} aria-label={t('Rechercher')} autoComplete="off" spellCheck={false} role="combobox" aria-expanded aria-controls="seek-list" />{!text && <button type="button" className="btn btn-icon h-9 w-9 hover:bg-fg/10" title={t('Scanner un code-barres')} aria-label={t('Scanner un code-barres')} onClick={e => { e.preventDefault(); setScan(true) }}><ScanBarcode size={19} /></button>}<kbd>Esc</kbd></label>
        <div ref={box} id="seek-list" role="listbox" className="seek-list">
          {groups.map(g => <section key={g.name}><h3>{g.name}</h3>{g.lines.map(line)}</section>)}
          {last && <section className="seek-last">{line(last)}</section>}
        </div>
      </div>
    </div>
  )
}
