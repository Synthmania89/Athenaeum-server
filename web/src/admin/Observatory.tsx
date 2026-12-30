import { useQuery } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { RefreshCw } from 'lucide-react'
import { useMemo, useState, type ReactNode } from 'react'
import { api } from '../api'
import { Avatar } from '../components/Avatar'
import { Chart, Heat, Ranks, Spark } from '../components/Chart'
import { Spinner } from '../components/Modal'
import { locale, num, t, tn } from '../i18n'
import { weigh } from '../size'
import { useProviders } from './Sources'
import { ago, Card, Page, type AdminLibrary } from './ui'

type Range = 'day' | 'week' | 'month' | 'year'
interface Now { requests: number[]; bytes: number[]; cpu: number[]; memory: number[]; open: number; startedAt: string; cores: number; machine: number }
interface Line { count: number[]; bytes: number[]; ms: number[] }
interface Past { range: Range; step: number; at: string[]; series: Record<string, Line>; week: number[]; before: Record<string, { count: number; bytes: number }>; countries: { code: string; n: number }[] }
interface State {
  disks: { name: string; free: number; total: number; uses: string[]; libraries: string[] }[]; database: number; cache: { bytes: number; files: number; at: string } | null
  accounts: { all: number; active: number; local: number; portal: number; disabled: number; admins: number; asking: { id: number; name: string; avatar: string | null; why: 'locked' | 'never' }[] }
  sources: { answers: number; bytes: number; saved: number; asked: number; broken: { key: string; error: string | null; at: string }[] }
  scans: { library: number; at: string; seconds: number; errors: number; added: number; removed: number }[]; errors: string[]
}

const RANGES: [Range, string][] = [['day', '24 heures'], ['week', '7 jours'], ['month', '30 jours'], ['year', 'Un an']]
// A thing keeps its colour, whatever is shown beside it.
const SENT: [string, string, number][] = [['kind.pages', 'Pages', 1], ['kind.sound', 'Son', 2], ['kind.books', 'Livres entiers', 3], ['kind.covers', 'Couvertures', 4]]
const APPS: Record<string, string> = { web: 'Navigateur', android: 'App Android', desktop: 'App pour ordinateur', koreader: 'KOReader', mihon: 'Mihon', opds: 'Lecteurs OPDS', other: 'Autres' }
const USES: Record<string, string> = { data: 'base de données', metadata: 'images', cache: 'cache' }
const last = (a: number[], n = a.length) => a.slice(-n), sum = (a: number[] = []) => a.reduce((x, y) => x + y, 0)
const since = (iso: string) => { const h = (Date.now() - new Date(iso).getTime()) / 36e5; return h < 1 ? t('{n} min', { n: Math.max(1, Math.round(h * 60)) }) : h < 48 ? t('{n} h', { n: Math.round(h) }) : tn('{n} jour', '{n} jours', Math.round(h / 24)) }

/** The life of the server, as it goes: what it sends, who comes and when, how it feels, and what waits for somebody. Totals only: never who read what. */
export function AdminObservatory() {
  const [range, setRange] = useState<Range>('day'), zone = -new Date().getTimezoneOffset()
  const now = useQuery({ queryKey: ['obs', 'now'], queryFn: () => api.get<Now>('api/admin/observatory/now'), refetchInterval: 3000 })
  const past = useQuery({ queryKey: ['obs', range, zone], queryFn: () => api.get<Past>(`api/admin/observatory?range=${range}&zone=${zone}`), refetchInterval: 60_000, placeholderData: p => p })
  const state = useQuery({ queryKey: ['obs', 'state'], queryFn: () => api.get<State>('api/admin/observatory/state'), refetchInterval: 60_000 })
  const libs = useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') })
  const sources = useProviders()
  const d = past.data, s = state.data, n = now.data, zero = useMemo(() => (d ? d.at.map(() => 0) : []), [d])
  const [labels, full] = useMemo(() => {
    if (!d) return [[], []]
    const f = (o: Intl.DateTimeFormatOptions) => { const x = new Intl.DateTimeFormat(locale(), o); return d.at.map(a => x.format(new Date(a))) }
    return d.range === 'day' ? [f({ hour: 'numeric' }), f({ weekday: 'long', hour: 'numeric' })] : d.range === 'week' ? [f({ weekday: 'short', hour: 'numeric' }), f({ weekday: 'long', day: 'numeric', hour: 'numeric' })] : [f({ day: 'numeric', month: 'short' }), d.range === 'year' ? f({ day: 'numeric', month: 'long', year: 'numeric' }).map(x => t('Semaine du {d}', { d: x })) : f({ weekday: 'long', day: 'numeric', month: 'long' })]
  }, [d])
  const line = (k: string) => d?.series[k] ?? { count: zero, bytes: zero, ms: zero }
  const kinds = [...SENT.map(x => x[0]), 'kind.api'], asked = zero.map((_, i) => sum(kinds.map(k => line(k).count[i]))), quick = ['kind.pages', 'kind.covers', 'kind.api']
  const slow = zero.map((_, i) => { const c = sum(quick.map(k => line(k).count[i])); return c ? Math.round(sum(quick.map(k => line(k).ms[i])) / c) : 0 })
  const vital = line('vitals'), hours = (k: string) => line(k).count.map(v => Math.round(v / 360) / 10)
  /** More or less than the time before, in words: only when there is enough to compare. */
  const change = (k: string[], of: 'count' | 'bytes') => { const a = sum(k.map(x => sum(line(x)[of]))), b = sum(k.map(x => d?.before[x]?.[of] ?? 0)); if (!b || !a) return null; const p = Math.round((a / b - 1) * 100); return Math.abs(p) < 3 ? t('comme avant') : p > 0 ? t('{n} % de plus qu\'avant', { n: num(p) }) : t('{n} % de moins qu\'avant', { n: num(-p) }) }
  const apps = Object.entries(d?.series ?? {}).filter(([k]) => k.startsWith('from.')).map(([k, v]) => ({ name: t(APPS[k.slice(5)] ?? k.slice(5)), value: sum(v.bytes), note: t('{n} demandes', { n: num(sum(v.count)) }) })).sort((a, b) => b.value - a.value)
  const country = useMemo(() => { try { return new Intl.DisplayNames([locale()], { type: 'region' }) } catch { return null } }, [])
  const days = useMemo(() => { const f = new Intl.DateTimeFormat(locale(), { weekday: 'short' }), g = new Intl.DateTimeFormat(locale(), { weekday: 'long' }); return Array.from({ length: 7 }, (_, i) => { const x = new Date(2024, 0, 1 + i); return [f.format(x), g.format(x)] }) }, [])
  const failed = sum(line('errors').count), refused = sum(line('refused').count)
  const pulse = (name: string, value: ReactNode, values: number[], max?: number) => <div><span>{name}</span><b>{value}</b><Spark values={values} max={max} /></div>
  const memory = n ? n.memory[n.memory.length - 1] ?? 0 : 0
  return (
    <Page title={t('Observatoire')} subtitle={t('La vie du serveur en chiffres. Seulement des totaux : qui lit quoi n\'est écrit nulle part ici.')}
      actions={<div className="segments" role="group" aria-label={t('Période')}>{RANGES.map(([k, name]) => <button key={k} aria-pressed={range === k} onClick={() => setRange(k)}>{t(name)}</button>)}</div>}>
      {!d || !n || !s ? <Spinner /> : <div className="obs">
        <Card id="now" title={t('En ce moment')} actions={<span className="text-sm text-dim">{t('En marche depuis {time}', { time: since(n.startedAt) })}</span>}>
          <div className="pulse">
            {pulse(t('Envoyé par seconde'), weigh(Math.round(sum(last(n.bytes, 5)) / 5)), n.bytes)}
            {pulse(t('Demandes par minute'), num(sum(n.requests)), n.requests)}
            {pulse(t('Processeur'), <>{num(n.cpu[n.cpu.length - 1] ?? 0)} %</>, n.cpu, Math.max(20, ...n.cpu))}
            {pulse(t('Mémoire'), <>{weigh(memory)} <small>/ {weigh(n.machine)}</small></>, n.memory, Math.max(...n.memory, 1) * 1.3)}
          </div>
        </Card>
        <Card id="sent" title={t('Ce que le serveur envoie')} actions={<Say big={weigh(sum(SENT.map(x => sum(line(x[0]).bytes))))} small={change(SENT.map(x => x[0]), 'bytes')} />}>
          <Chart kind="bars" labels={labels} full={full} format={weigh} unit={1024} height={230} title={t('Ce que le serveur envoie')} series={SENT.map(([k, name, color]) => ({ name: t(name), color, values: line(k).bytes }))} />
        </Card>
        <div className="half"><Card id="people" title={t('Personnes')} actions={<Say big={num(Math.max(0, ...line(d.range === 'day' ? 'people' : 'people.day').count))} small={d.range === 'day' ? t('au plus dans une heure') : t('au plus dans une journée')} />}>
          <Chart kind="bars" labels={labels} full={full} title={t('Personnes')} series={[{ name: t('Personnes'), values: line(d.range === 'day' || d.range === 'week' ? 'people' : 'people.day').count }]} /></Card></div>
        <div className="half"><Card id="hours" title={t('Heures lues et écoutées')} actions={<Say big={t('{n} h', { n: num(Math.round((sum(line('read').count) + sum(line('listened').count)) / 3600)) })} small={change(['read', 'listened'], 'count')} />}>
          <Chart kind="bars" labels={labels} full={full} format={v => t('{n} h', { n: num(v) })} title={t('Heures lues et écoutées')} series={[{ name: t('Lues'), color: 1, values: hours('read') }, { name: t('Écoutées'), color: 2, values: hours('listened') }]} /></Card></div>
        <div className="half"><Card id="asked" title={t('Demandes reçues')} actions={<Say big={num(sum(asked))} small={failed ? tn('{n} erreur', '{n} erreurs', failed) : t('aucune erreur')} />}>
          <Chart kind="lines" labels={labels} full={full} title={t('Demandes reçues')} series={[{ name: t('Demandes'), values: asked }]} /></Card></div>
        <div className="half"><Card id="speed" title={t('Temps de réponse')} actions={<Say big={t('{n} ms', { n: num(Math.round(sum(quick.map(k => sum(line(k).ms))) / Math.max(1, sum(quick.map(k => sum(line(k).count)))))) })} small={t('en moyenne')} />}>
          <Chart kind="lines" labels={labels} full={full} format={v => t('{n} ms', { n: num(v) })} title={t('Temps de réponse')} series={[{ name: t('Temps de réponse'), values: slow }]} /></Card></div>
        <div className="two"><Card id="when" title={t('Quand on vient')}>
          <Heat title={t('Quand on vient')} rows={days.map(x => x[0])} columns={Array.from({ length: 24 }, (_, h) => new Intl.DateTimeFormat(locale(), { hour: 'numeric' }).format(new Date(2024, 0, 1, h)))} every={4} values={days.map((_, y) => d.week.slice(y * 24, y * 24 + 24))}
            tell={(y, x, v) => ({ title: `${days[y][1]}, ${new Intl.DateTimeFormat(locale(), { hour: 'numeric' }).format(new Date(2024, 0, 1, x))}`, value: t('{n} demandes', { n: num(v) }) })} />
        </Card></div>
        <div className="third"><Card id="with" title={t('Avec quoi')}>{apps.length ? <Ranks rows={apps} format={weigh} /> : <None />}</Card></div>
        <div className="half"><Card id="cpu" title={t('Processeur du serveur')} actions={<Say big={`${num(Math.round(sum(vital.ms) / Math.max(1, sum(vital.count)) / 100) / 10)} %`} small={t('en moyenne, sur {n} cœurs', { n: n.cores })} />}>
          <Chart kind="lines" labels={labels} full={full} format={v => `${num(v)} %`} title={t('Processeur du serveur')} series={[{ name: t('Processeur'), values: vital.ms.map((v, i) => (vital.count[i] ? Math.round(v / vital.count[i] / 100) / 10 : 0)) }]} height={160} /></Card></div>
        <div className="half"><Card id="disks" title={t('Disques')} actions={<Say big={null} small={`${t('base')} ${weigh(s.database)}${s.cache ? `, ${t('cache')} ${weigh(s.cache.bytes)}` : ''}`} />}>
          {s.disks.map(x => { const used = 1 - x.free / Math.max(1, x.total); return <div key={x.name} className="disk" data-low={used > .93}><div className="flex flex-wrap items-baseline justify-between gap-x-4"><b className="font-mono text-[.9rem]">{x.name}</b><span className="text-sm text-dim">{t('{free} libres sur {total}', { free: weigh(x.free), total: weigh(x.total) })}</span></div><div className="disk-bar"><i style={{ width: `${used * 100}%` }} /></div><p className="text-xs text-dim">{[...x.uses.map(u => t(USES[u] ?? u)), ...x.libraries].join(', ')}</p></div> })}
        </Card></div>
        <div className="half"><Card id="libraries" title={t('Bibliothèques')} actions={<Link to="/admin/libraries" className="text-sm font-semibold text-accent">{t('Régler')}</Link>}>
          <Ranks format={weigh} rows={(libs.data ?? []).map(l => { const r = s.scans.find(x => x.library === l.id); return { name: l.name, value: l.bytes, note: [tn('{n} livre', '{n} livres', l.items), r && t('scan {when}', { when: ago(r.at) }), r && r.added > 0 && t('{n} de plus en 30 jours', { n: num(r.added) }), r && r.errors > 0 && tn('{n} erreur', '{n} erreurs', r.errors)].filter(Boolean).join(', ') } })} />
        </Card></div>
        <div className="half"><Card id="accounts" title={t('Comptes')} actions={<Link to="/admin/users" className="text-sm font-semibold text-accent">{t('Régler')}</Link>}>
          <dl className="mb-4 grid grid-cols-3 gap-3">{([[s.accounts.active, t('venus ce mois-ci')], [s.accounts.all, t('en tout')], [s.accounts.admins, t('administrateurs')]] as const).map(([v, w]) => <div key={w} className="flex flex-col-reverse"><dt className="text-sm text-dim">{w}</dt><dd className="text-2xl font-bold tabular-nums">{num(v)}</dd></div>)}</dl>
          {s.accounts.asking.length ? <ul className="space-y-1.5">{s.accounts.asking.slice(0, 6).map(a => <li key={`${a.id}${a.why}`} className="flex items-center gap-3 rounded-xl bg-well px-3 py-2"><Avatar name={a.name} k={a.avatar} size={30} /><b className="flex-1 truncate font-semibold">{a.name}</b><span className="text-sm text-dim">{a.why === 'locked' ? t('bloqué après trop d\'essais') : t('n\'est jamais venu')}</span></li>)}</ul> : <p className="text-sm text-dim">{t('Aucun compte n\'attend quelque chose.')}</p>}
        </Card></div>
        <div className="half"><Card id="answers" title={t('Sources en ligne')} actions={<Link to="/admin/metadata" className="text-sm font-semibold text-accent">{t('Régler')}</Link>}>
          <p className="text-[.95rem]">{t('{saved} questions sur {all} ont eu leur réponse sans sortir d\'ici depuis le démarrage.', { saved: num(s.sources.saved), all: num(s.sources.saved + s.sources.asked) })}</p>
          <p className="mt-1 text-sm text-dim">{t('{n} réponses gardées, {size}.', { n: num(s.sources.answers), size: weigh(s.sources.bytes) })}</p>
          {s.sources.broken.map(b => <p key={b.key} className="mt-3 rounded-xl bg-well px-3 py-2 text-sm"><b>{sources.data?.providers.find(p => p.key === b.key)?.name ?? b.key}</b> {t('ne répond pas')} <span className="text-dim">({ago(b.at)}{b.error ? `, ${b.error.slice(0, 120)}` : ''})</span></p>)}
        </Card></div>
        <div className="half"><Card id="signins" title={t('Connexions')} actions={<Say big={num(sum(line('signins').count))} small={refused ? tn('{n} refus', '{n} refus', refused) : null} />}>
          {d.countries.length ? <Ranks rows={d.countries.slice(0, 8).map(c => ({ name: (/^[A-Z]{2}$/.test(c.code) && country?.of(c.code)) || c.code, value: c.n }))} /> : <p className="text-sm text-dim">{t('Le pays n\'est connu que derrière Cloudflare. L\'adresse, elle, n\'est jamais comptée.')}</p>}
        </Card></div>
        {s.errors.length > 0 && <Card id="errors" title={t('Derniers fichiers qui n\'ont pas pu être lus')} actions={<button className="btn btn-ghost h-9" onClick={() => void state.refetch()}><RefreshCw size={15} />{t('Regarder encore')}</button>}><ul className="space-y-1 font-mono text-xs text-dim">{s.errors.map((e, i) => <li key={i} className="break-words">{e}</li>)}</ul></Card>}
      </div>}
    </Page>
  )
}
const None = () => <p className="text-sm text-dim">{t('Rien à montrer sur cette période.')}</p>
const Say = ({ big, small }: { big: string | null; small?: string | null }) => <span className="flex items-baseline gap-2">{big && <b className="text-lg font-bold tabular-nums">{big}</b>}{small && <span className="text-sm text-dim">{small}</span>}</span>
