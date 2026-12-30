import { useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { Anchor, BookOpenText, Folder, FolderX, Globe, KeyRound, Mail, Rss, Smartphone, Tablet, type LucideIcon } from 'lucide-react'
import { useLayoutEffect, useRef, useState } from 'react'
import { api, type LibraryKind } from '../api'
import { kindIcon } from '../components/LibraryIcon'
import { Spinner } from '../components/Modal'
import { locale, t, tn } from '../i18n'

interface House {
  folders: { library: number; path: string; there: boolean }[]; libraries: { id: number; name: string; kind: LibraryKind; count: number }[]
  feeds: number; quay: number; brought: number; browsers: number; keys: number; ways: Record<string, number>; people: number; mail: boolean; plugins: number
}
const WAYS: Record<string, [LucideIcon, string]> = { android: [Smartphone, 'L\'app Android'], mihon: [Tablet, 'Mihon'], koreader: [BookOpenText, 'KOReader'], kobo: [BookOpenText, 'Kobo'] }

/** Where the books come from, where they stand, and where they are read: every box opens the page where it is taken care of. */
export function HouseMap() {
  const h = useQuery({ queryKey: ['admin', 'map'], queryFn: () => api.get<House>('api/admin/map'), staleTime: 30_000 }).data
  const box = useRef<HTMLDivElement>(null), [lines, setLines] = useState<{ d: string; bad?: boolean }[]>([])
  const pairs: [string, string, boolean?][] = !h ? [] : [
    ...h.folders.map((f, i) => [`f${i}`, `l${f.library}`, !f.there] as [string, string, boolean]),
    ...(h.feeds > 0 ? h.libraries.filter(l => String(l.kind) === 'podcast').slice(0, 1).map(l => ['feeds', `l${l.id}`] as [string, string]) : []),
    ['quay', 'house'], ...['web', 'keys', 'mail', ...Object.keys(h.ways).filter(w => WAYS[w])].map(o => ['house', o] as [string, string]),
  ]
  const key = JSON.stringify(pairs)
  useLayoutEffect(() => {
    const el = box.current; if (!el) return
    const draw = () => {
      const at = el.getBoundingClientRect(), of = (n: string) => el.querySelector(`[data-node="${n}"]`)?.getBoundingClientRect(), wide = at.width > 760
      setLines((JSON.parse(key) as typeof pairs).flatMap(([a, b, bad]) => {
        const x = of(a), y = of(b); if (!x || !y) return []
        if (!wide) return []
        const rtl = document.dir === 'rtl', x1 = (rtl ? x.left : x.right) - at.left, x2 = (rtl ? y.right : y.left) - at.left, y1 = x.top + x.height / 2 - at.top, y2 = y.top + y.height / 2 - at.top, m = (x1 + x2) / 2
        return [{ d: `M${x1} ${y1}C${m} ${y1} ${m} ${y2} ${x2} ${y2}`, bad }]
      }))
    }
    draw(); const ro = new ResizeObserver(draw); ro.observe(el); return () => ro.disconnect()
  }, [key])
  if (!h) return <Spinner />
  const n = (v: number) => v.toLocaleString(locale())
  const Box = ({ id, to, icon, name, text, bad, mark }: { id: string; to: string; icon: React.ReactNode; name: string; text?: string; bad?: boolean; mark?: number }) => (
    <Link to={to} data-node={id} data-bad={bad || undefined} className="house-box">{icon}<span className="min-w-0"><b title={name}>{name}</b>{text && <small>{text}</small>}</span>{!!mark && <em>{n(mark)}</em>}</Link>
  )
  return (
    <div ref={box} className="house">
      <svg aria-hidden className="house-lines">{lines.map((l, i) => <path key={i} d={l.d} data-bad={l.bad || undefined} />)}</svg>
      <section><h3>{t('D\'où ils viennent')}</h3>
        {h.folders.map((f, i) => <Box key={i} id={`f${i}`} to="/admin/libraries" icon={f.there ? <Folder size={18} /> : <FolderX size={18} />} name={f.path.split(/[\\/]/).filter(Boolean).pop() ?? f.path} text={f.there ? f.path : t('Introuvable : {path}', { path: f.path })} bad={!f.there} />)}
        {h.feeds > 0 && <Box id="feeds" to="/admin/tasks" icon={<Rss size={18} />} name={t('Podcasts suivis')} text={tn('{n} émission', '{n} émissions', h.feeds)} />}
        <Box id="quay" to="/admin/quay" icon={<Anchor size={18} />} name={t('Le quai')} text={h.quay ? tn('{n} fichier attend', '{n} fichiers attendent', h.quay) : h.brought ? tn('{n} arrivé ce mois-ci', '{n} arrivés ce mois-ci', h.brought) : t('Rien n\'attend')} mark={h.quay} />
      </section>
      <section data-node="house" className="house-mid"><h3>{t('Ici')}</h3>
        {h.libraries.map(l => { const I = kindIcon(l.kind); return <Box key={l.id} id={`l${l.id}`} to={`/library/${l.id}`} icon={<I size={18} />} name={l.name} text={tn('{n} livre', '{n} livres', l.count)} /> })}
        <p className="house-foot">{tn('{n} compte', '{n} comptes', h.people)} · {tn('{n} plugin', '{n} plugins', h.plugins)}</p>
      </section>
      <section><h3>{t('Où ils se lisent')}</h3>
        <Box id="web" to="/admin/users" icon={<Globe size={18} />} name={t('Navigateurs et apps')} text={tn('{n} appareil ce mois-ci', '{n} appareils ce mois-ci', h.browsers)} />
        {Object.entries(h.ways).filter(([w]) => WAYS[w]).map(([w, p]) => { const [I, name] = WAYS[w]; return <Box key={w} id={w} to="/admin/observatory" icon={<I size={18} />} name={t(name)} text={tn('{n} personne ce mois-ci', '{n} personnes ce mois-ci', p)} /> })}
        <Box id="keys" to="/admin/apikeys" icon={<KeyRound size={18} />} name={t('Autres programmes')} text={h.keys ? tn('{n} clé en service', '{n} clés en service', h.keys) : t('Aucune clé en service')} />
        <Box id="mail" to="/admin/settings" icon={<Mail size={18} />} name={t('Par courriel')} text={h.mail ? t('Prêt') : t('Pas réglé')} />
      </section>
    </div>
  )
}
