import { useParams } from '@tanstack/react-router'
import { useEffect, useRef, useState } from 'react'
import { ext, useExt, type DetailInfo, type ExtAction, type SectionRenderer } from '../ext'
import { t } from '../i18n'
import { Spinner } from './Modal'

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

/** Info rows and links a plugin adds to the side panel of a series or book page. */
export function useExtDetails(detail: DetailInfo) {
  useExt()
  return { rows: ext.info(detail), links: ext.links(detail) }
}

/** Sections drawn by plugins (reviews, bookmarks...) under the summary. */
export function ExtSections({ detail }: { detail: DetailInfo }) {
  useExt()
  return <>{ext.sections().map(([id, render]) => <Section key={id} render={render} detail={detail} />)}</>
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
        <button key={i} className={`btn btn-icon relative hover:bg-white/10 sm:inline-flex ${b.badge ? '' : 'hidden'}`} title={b.label} aria-label={b.label} onClick={() => b.run()}>
          <Svg html={b.icon} className="ath-header-icon" />
          {!!b.badge && <span className="absolute right-0 top-0 grid h-[1.1rem] min-w-[1.1rem] place-items-center rounded-full bg-accent px-1 text-[.65rem] font-bold text-black">{b.badge > 99 ? '99+' : b.badge}</span>}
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
  const { plugin, page } = useParams({ strict: false }) as { plugin: string; page: string }
  const [late, setLate] = useState(false)
  useEffect(() => { const h = setTimeout(() => setLate(true), 8000); return () => clearTimeout(h) }, [])
  const p = ext.page(plugin, page)
  if (!p) return late ? <div className="pt-32 text-center text-dim">{t('Page introuvable.')}</div> : <div className="pt-24"><Spinner /></div>
  return <Drawn key={`${plugin}/${page}`} dep={`${plugin}/${page}`} draw={p.render} className="ath-plugin-page mx-auto max-w-6xl px-4 pb-16 pt-20 sm:px-8" />
}

/** What plugins add under the search results. */
export function ExtSearchSections({ q, found }: { q: string; found: number }) {
  useExt()
  return <>{ext.search().map(([id, render]) => <Drawn key={id} dep={`${id}|${q}|${found}`} draw={el => render(el, { q, found })} className="ath-ext-search empty:hidden" />)}</>
}
