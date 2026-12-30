import { useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { Check, ChevronRight, Footprints, Sparkles, X } from 'lucide-react'
import { useCallback, useEffect, useLayoutEffect, useState } from 'react'
import { createPortal } from 'react-dom'
import { api, type Home } from '../api'
import { useMe } from '../auth'
import { standing } from '../install'
import { t } from '../i18n'
import { markSeen, NEWS, seen, VERSION } from '../news'
import { savePref } from '../userPrefs'
import { Owl } from './Logo'
import { Modal } from './Modal'

// ------------------------------------------------------------------ the news of a version

export function NewsDialog({ onClose, onTour }: { onClose: () => void; onTour: () => void }) {
  const me = useMe(), list = NEWS.filter(n => !n.admin || me.isAdmin)
  useEffect(markSeen, [])
  return (
    <Modal title={t('Nouveau dans Athenaeum {v}', { v: VERSION })} onClose={onClose} wide footer={<button className="btn btn-ghost" onClick={() => { onClose(); onTour() }}><Footprints size={17} />{t('Faire le tour')}</button>}>
      <ul className="news">{list.map(n => {
        const body = <><span className="news-icon"><n.icon size={20} /></span><span className="min-w-0"><b>{t(n.title)}</b><small>{t(n.text)}</small></span>{n.to && <ChevronRight size={17} className="flip ms-auto shrink-0 text-dim" />}</>
        return <li key={n.title}>{n.to ? <Link to={n.to} hash={n.hash || undefined} onClick={onClose}>{body}</Link> : <div>{body}</div>}</li>
      })}</ul>
    </Modal>
  )
}

// ------------------------------------------------------------------ a walk around the page

interface Stop { at: string; title: string; text: string }
const STOPS: Stop[] = [
  { at: '[data-tour=menu]', title: 'Le menu', text: 'Vos bibliothèques, vos étagères et vos lectures. On peut l\'épingler à côté de la page.' },
  { at: '[data-tour=dock]', title: 'Sous le pouce', text: 'L\'accueil, vos bibliothèques, la recherche et le reste du menu.' },
  { at: '[data-tour=find]', title: 'Chercher', text: 'Un titre, un auteur, un ISBN, mais aussi une action : « thème », « minuterie »…' },
  { at: '[data-tour=display]', title: 'L\'affichage', text: 'Cartes aérées, compactes ou en liste, à la taille qui vous va.' },
  { at: 'main .row-x a, main .card, main a[href*="/series/"], main a[href*="/item/"]', title: 'Un livre', text: 'Laissez la souris dessus pour un aperçu, ou ouvrez-le. Votre page se garde toute seule, partout.' },
  { at: '[data-tour=me]', title: 'Vous', text: 'Votre hibou, votre thème, votre histoire de lecture, et cette visite si vous voulez la refaire.' },
]
const visible = (s: string) => [...document.querySelectorAll<HTMLElement>(s)].find(e => { const r = e.getBoundingClientRect(); return r.width > 4 && r.height > 4 && r.bottom > 0 && r.top < innerHeight && r.left < innerWidth && r.right > 0 })

/** One thing in the light at a time. What is not on this screen is left out. */
export function Tour({ onClose }: { onClose: () => void }) {
  const [stops] = useState(() => { scrollTo(0, 0); return STOPS.filter(s => visible(s.at)) })
  const [n, setN] = useState(0), [box, setBox] = useState<DOMRect | null>(null), stop = stops[n]
  const end = useCallback(() => { savePref('ath.tour', '1'); onClose() }, [onClose])
  useEffect(() => { if (!stops.length) end() }, [stops, end])
  useLayoutEffect(() => {
    if (!stop) return
    const look = () => setBox(visible(stop.at)?.getBoundingClientRect() ?? null)
    look(); const timer = setInterval(look, 300); addEventListener('resize', look); addEventListener('scroll', look, true)
    return () => { clearInterval(timer); removeEventListener('resize', look); removeEventListener('scroll', look, true) }
  }, [stop])
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if (e.key === 'Escape') end(); else if (e.key === 'ArrowRight' || e.key === 'Enter') (n + 1 < stops.length ? setN(n + 1) : end()); else if (e.key === 'ArrowLeft') setN(Math.max(0, n - 1)); else return
      e.preventDefault(); e.stopPropagation()
    }
    addEventListener('keydown', key, true); return () => removeEventListener('keydown', key, true)
  }, [n, stops, end])
  if (!stop || !box) return null
  const pad = 8, hole = { left: Math.max(4, box.left - pad), top: Math.max(4, box.top - pad), width: Math.min(innerWidth - 8, box.width + pad * 2), height: Math.min(innerHeight * .6, box.height + pad * 2) }
  const wide = Math.min(340, innerWidth - 24), below = hole.top + hole.height + 210 < innerHeight, left = Math.min(Math.max(12, hole.left + hole.width / 2 - wide / 2), innerWidth - wide - 12)
  return createPortal(
    <div className="tour" role="dialog" aria-modal="true" aria-label={t(stop.title)} onClick={end}>
      <span className="tour-hole" style={hole} />
      <div className="tour-say pop" style={{ width: wide, left, ...(below ? { top: hole.top + hole.height + 14 } : { bottom: innerHeight - hole.top + 14 }) }} onClick={e => e.stopPropagation()}>
        <b>{t(stop.title)}</b><p>{t(stop.text)}</p>
        <div className="flex items-center justify-between gap-3">
          <span className="tour-dots" aria-label={`${n + 1} / ${stops.length}`}>{stops.map((s, i) => <i key={s.at} data-on={i === n} />)}</span>
          <span className="flex gap-2"><button className="btn btn-ghost h-9" onClick={end}>{t('Passer')}</button><button autoFocus className="btn btn-primary h-9" onClick={() => (n + 1 < stops.length ? setN(n + 1) : end())}>{n + 1 < stops.length ? t('Suivant') : t('C\'est compris')}</button></span>
        </div>
      </div>
    </div>, document.body)
}

// ------------------------------------------------------------------ on the home page

const read = (k: string) => { try { return localStorage.getItem(k) } catch { return null } }
export const isNew = (since?: string | null) => !!since && Date.now() - new Date(since).getTime() < 21 * 86400_000

/** For somebody who has just arrived: a few first steps that tick themselves. For the others, a line about what an update brought. Both leave for good. */
export function Welcome({ home }: { home: Home }) {
  const me = useMe(), fresh = isNew(me.since), [, draw] = useState(0), [open, setOpen] = useState<'news' | 'tour' | null>(null)
  useEffect(() => { const f = () => draw(n => n + 1); for (const e of ['ath:prefs', 'ath:news']) addEventListener(e, f); return () => { for (const e of ['ath:prefs', 'ath:news']) removeEventListener(e, f) } }, [])
  const steps = fresh && read('ath.steps') !== 'off', asks = me.isAdmin && steps
  const house = useQuery({ queryKey: ['admin', 'map'], queryFn: () => api.get<{ people: number }>('api/admin/map'), enabled: asks, staleTime: 60_000 }).data
  // Whoever is new has no need to be told what changed.
  useEffect(() => { if (fresh && seen() !== VERSION) markSeen() }, [fresh])
  const list: { done: boolean; name: string; to?: string; hash?: string; run?: () => void }[] = !steps ? [] : [
    ...(me.isAdmin ? [{ done: home.libraries.length > 0, name: 'Ajouter une bibliothèque', to: '/admin/libraries' }] : []),
    { done: !!me.avatar, name: 'Choisir son hibou et son thème', to: '/profile' },
    { done: read('ath.tour') === '1', name: 'Faire le tour', run: () => setOpen('tour') },
    { done: home.continueItems.length > 0, name: 'Ouvrir un premier livre', to: home.libraries[0] ? `/library/${home.libraries[0].library.id}` : undefined },
    ...(me.isAdmin ? [{ done: (house?.people ?? 0) > 1, name: 'Inviter quelqu\'un', to: '/admin/users' }] : []),
    { done: standing() || read('ath.apps') === '1', name: 'L\'avoir sur son téléphone', to: '/profile', hash: 'apps' },
  ]
  const left = list.filter(s => !s.done).length
  return (
    <>
      {steps && left > 0 && (
        <section className="mx-4 mb-8 sm:mx-8"><div className="steps surface">
          <Owl pose="welcome" size={104} className="!mx-0 hidden shrink-0 sm:block" />
          <div className="min-w-0 flex-1">
            <h2>{t('Bienvenue, {name}', { name: me.name })}</h2>
            <ul>{list.map(s => { const body = <><i>{s.done && <Check size={13} strokeWidth={3} />}</i>{t(s.name)}</>; return <li key={s.name} data-done={s.done}>{s.done || !(s.to || s.run) ? <span>{body}</span> : s.run ? <button onClick={s.run}>{body}</button> : <Link to={s.to} hash={s.hash}>{body}</Link>}</li> })}</ul>
          </div>
          <button className="btn btn-icon h-8 w-8 self-start hover:bg-fg/10" title={t('Masquer')} aria-label={t('Masquer')} onClick={() => { savePref('ath.steps', 'off'); draw(n => n + 1) }}><X size={17} /></button>
        </div></section>
      )}
      {!fresh && seen() !== VERSION && (
        <section className="mx-4 mb-7 sm:mx-8"><div className="fresh surface">
          <Sparkles size={20} className="shrink-0 text-accent" />
          <button className="min-w-0 flex-1 text-start" onClick={() => setOpen('news')}><b>{t('Athenaeum {v} est là', { v: VERSION })}</b><span>{t('Voir ce qui est nouveau')}</span></button>
          <button className="btn btn-icon h-8 w-8 hover:bg-fg/10" title={t('Masquer')} aria-label={t('Masquer')} onClick={markSeen}><X size={17} /></button>
        </div></section>
      )}
      {open === 'news' && <NewsDialog onClose={() => setOpen(null)} onTour={() => setOpen('tour')} />}
      {open === 'tour' && <Tour onClose={() => setOpen(null)} />}
    </>
  )
}
