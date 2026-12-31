import { toParams, told, type Filter } from '../find'
import { useParams } from '@tanstack/react-router'
import { MoreVertical } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import type { LibraryKind } from '../api'
import { ext, useExt, type DetailInfo, type ExtAction, type SectionRenderer , type PassageInfo } from '../ext'
import { t } from '../i18n'
import { Spinner } from './Modal'
import { MineTabs } from './Mine'

// Where plugin output goes in the pages (window.Athenaeum): buttons, sections, header and menu entries.

export const Svg = ({ html, className }: { html?: string; className?: string }) =>
  html ? <span className={`ath-badge-svg ${className ?? ''}`} dangerouslySetInnerHTML={{ __html: html }} /> : null

function ActionButton({ a }: { a: ExtAction }) {
  return (
    <button className={`btn ${a.active ? 'btn-primary' : 'btn-ghost'} ${a.icon && !a.label ? 'btn-icon' : ''} ath-ext-btn`} title={a.title ?? a.label} onClick={() => a.run()}>
      <Svg html={a.icon} />{a.label && <span className={a.icon ? 'hidden sm:inline' : ''}>{a.label}</span>}
    </button>
  )
}

/** Buttons a plugin adds next to Play / Read on a series or book page. */
export function ExtActions({ detail }: { detail: DetailInfo }) {
  useExt()
  return <>{ext.actions(detail).map((a, i) => <ActionButton key={i} a={a} />)}</>
}

/** The lines that plugins add to the "⋮" menu of a series or a book. */
export function useExtMenu(detail: DetailInfo) {
  useExt()
  return ext.menus(detail)
}

/** The "⋮" menu of somebody who does not run the server: only what plugins put in it. */
export function ExtMenu({ detail }: { detail: DetailInfo }) {
  const list = useExtMenu(detail)
  const [open, setOpen] = useState(false)
  if (list.length === 0) return null
  return (
    <div className="relative">
      <button className="btn btn-ghost btn-icon" onClick={() => setOpen(v => !v)} title={t('Plus')} aria-label={t('Plus')} aria-expanded={open}><MoreVertical size={20} /></button>
      {open && (
        <>
          <div className="fixed inset-0 z-40 max-sm:bg-black/50" onClick={() => setOpen(false)} />
          <div className="glass fixed inset-x-3 bottom-[calc(env(safe-area-inset-bottom)+.75rem)] z-50 rounded-xl border border-line-dark p-2 text-start shadow-2xl fade-in sm:absolute sm:inset-x-auto sm:bottom-auto sm:end-0 sm:top-12 sm:w-72">
            <ExtMenuLines list={list} onPick={() => setOpen(false)} />
          </div>
        </>
      )}
    </div>
  )
}
export const ExtMenuLines = ({ list, onPick }: { list: ExtAction[]; onPick: () => void }) => <>{list.map((a, i) => (
  <button key={i} title={a.title} onClick={() => { onPick(); a.run() }} className="flex w-full items-center gap-3 rounded-lg px-3 py-2 text-start text-sm hover:bg-fg/10"><Svg html={a.icon} className="ath-menu-line" />{a.label}</button>
))}</>

/** Buttons that plugins add at the top of the page of a library. */
export function ExtLibraryButtons({ library }: { library: { id: number; kind: LibraryKind; name: string; /** It has folders that are collections, and a way to see them. */ collections?: boolean } }) {
  useExt()
  return <>{ext.library(library).map((a, i) => <button key={i} className="btn btn-ghost h-[2.35rem]" title={a.title} onClick={() => a.run()}><Svg html={a.icon} className="ath-menu-line" />{a.label}</button>)}</>
}

/** Small buttons that plugins put on a passage. */
export function ExtPassageActions({ passage }: { passage: PassageInfo }) {
  useExt()
  return <>{ext.passages(passage).map((a, i) => <button key={i} title={a.title ?? a.label} aria-label={a.label} onClick={() => a.run()}>{a.icon ? <Svg html={a.icon} /> : a.label}</button>)}</>
}

/** Buttons that plugins put beside what is filtered. */
export function ExtFilterButtons({ filter, title, total }: { filter: Filter; title: string | null; total: number }) {
  useExt()
  const query = toParams(filter).toString(), text = told(filter).map(x => (x.not ? `– ${x.text}` : x.text)).join(', ')
  return <>{ext.finds({ filter: filter as Record<string, string>, query, title, text, total }).map((a, i) => <button key={i} className="btn btn-ghost h-[2.35rem]" title={a.title} onClick={() => a.run()}><Svg html={a.icon} className="ath-menu-line" /><span>{a.label}</span></button>)}</>
}

/** A row of the home page drawn by a plugin. */
export function ExtHomeSection({ id }: { id: string }) {
  useExt()
  const s = ext.home().find(x => x.id === id)
  return s ? <Drawn dep={id} draw={s.render} className="ath-ext-home empty:hidden" /> : null
}

/** Info rows and links a plugin adds to the side panel of a series or book page. */
export function useExtDetails(detail: DetailInfo) {
  useExt()
  return { rows: ext.info(detail), links: ext.links(detail) }
}

/** Sections drawn by plugins (reviews, bookmarks...) under the summary; or those that take the width of the page, right under its books. */
export function ExtSections({ detail, place = 'about' }: { detail: DetailInfo; place?: 'about' | 'page' }) {
  useExt()
  return <>{ext.sections(place).map(([id, render]) => <Section key={id} render={render} detail={detail} />)}</>
}

function Section({ render, detail }: { render: SectionRenderer; detail: DetailInfo }) {
  const el = useRef<HTMLDivElement>(null)
  const key = `${detail.type}:${String(detail.id ?? (detail.card as { id?: number } | undefined)?.id)}`
  useEffect(() => {
    if (!el.current) return
    el.current.innerHTML = ''
    let cleanup: void | (() => void)
    try { cleanup = render(el.current, detail) } catch (e) { console.warn('[Athenaeum plugin] section', e) }
    return () => { if (typeof cleanup === 'function') cleanup() }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [render, key])
  return <div ref={el} className="ath-ext-section empty:hidden" />
}

/** Icon buttons a plugin adds to the header (Random). */
export function ExtHeaderButtons() {
  useExt()
  return (
    <>
      {ext.header().map((b, i) => (
        <button key={i} className={`btn btn-icon relative hover:bg-fg/10 sm:inline-flex ${b.badge ? '' : 'hidden'}`} title={b.label} aria-label={b.label} onClick={() => b.run()}>
          <Svg html={b.icon} className="ath-header-icon" />
          {!!b.badge && <span className="absolute end-0 top-0 grid h-[1.1rem] min-w-[1.1rem] place-items-center rounded-full bg-accent px-1 text-[.65rem] font-bold text-on-accent">{b.badge > 99 ? '99+' : b.badge}</span>}
        </button>
      ))}
    </>
  )
}

/** Entries a plugin adds to the user menu (Enhanced settings). */
export function ExtMenuEntries({ className, onPick }: { className: string; onPick?: () => void }) {
  useExt()
  return (
    <>
      {ext.menu().map((m, i) => (
        <button key={i} className={className} onClick={() => { onPick?.(); m.run() }}>
          <Svg html={m.icon} className="ath-menu-icon" />{m.label}
        </button>
      ))}
    </>
  )
}

/** Draws a plugin's own content into an element; drawn again when `deps` change. */
function Drawn({ draw, dep, className }: { draw: (el: HTMLElement) => void | (() => void); dep: string; className?: string }) {
  const el = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!el.current) return
    el.current.innerHTML = ''
    let cleanup: void | (() => void)
    try { cleanup = draw(el.current) } catch (e) { console.warn('[Athenaeum plugin] page', e) }
    return () => { if (typeof cleanup === 'function') cleanup() }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [dep])
  return <div ref={el} className={className} />
}

/** /p/<plugin>/<page>. After a reload the plugin's script comes a moment after the page. */
export function PluginPageView() {
  useExt()
  const { plugin, page, _splat: rest = '' } = useParams({ strict: false }) as { plugin: string; page: string; _splat?: string }
  const [late, setLate] = useState(false)
  useEffect(() => { const h = setTimeout(() => setLate(true), 8000); return () => clearTimeout(h) }, [])
  const p = ext.page(plugin, page)
  if (!p) return late ? <div className="pt-32 text-center text-dim">{t('Page introuvable.')}</div> : <div className="pt-24"><Spinner /></div>
  if (p.mine) return <div className="page max-w-[84rem]"><MineTabs now={`/p/${plugin}/${page}`} /><Drawn key={`${plugin}/${page}/${rest}`} dep={`${plugin}/${page}/${rest}`} draw={el => p.render(el, { rest })} className="ath-plugin-page" /></div>
  return <Drawn key={`${plugin}/${page}/${rest}`} dep={`${plugin}/${page}/${rest}`} draw={el => p.render(el, { rest })} className={`ath-plugin-page ${p.bleed ? '' : 'page max-w-[78rem]'}`} />
}

/** What plugins add under the search results. */
export function ExtSearchSections({ q, found }: { q: string; found: number }) {
  useExt()
  return <>{ext.search().map(([id, render]) => <Drawn key={id} dep={`${id}|${q}|${found}`} draw={el => render(el, { q, found })} className="ath-ext-search empty:hidden" />)}</>
}
