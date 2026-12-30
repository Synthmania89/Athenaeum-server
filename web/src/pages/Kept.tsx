import { useNavigate } from '@tanstack/react-router'
import { BookOpen, CloudOff, Headphones, RotateCcw, Smartphone, Trash2 } from 'lucide-react'
import { useState } from 'react'
import { formatHours, isSquare, itemLabel, type ItemDetail, type SeriesDetail } from '../api'
import { binding } from '../components/Cards'
import { Img } from '../components/Img'
import { Owl } from '../components/Logo'
import { Modal } from '../components/Modal'
import { Toggle } from '../admin/ui'
import { locale, t } from '../i18n'
import { canKeep, hasWifi, inBrowser, keep, keepCards, keptId, keptOf, retryKept, setWifiOnly, unkeep, useOffline, type Kept } from '../offline'
import { placeOf } from '../places'
import { playItem, useNow } from '../player/Player'

export function size(bytes: number) {
  const mb = bytes / 1048576
  return mb >= 1024 ? `${(mb / 1024).toLocaleString(locale(), { maximumFractionDigits: 1 })} ${t('Go')}` : `${mb.toLocaleString(locale(), { maximumFractionDigits: mb < 10 ? 1 : 0 })} ${t('Mo')}`
}

const WRONG: Record<string, string> = { space: 'Plus assez de place sur l\'appareil.', signin: 'Reconnectez-vous au serveur, puis réessayez.', missing: 'Le fichier n\'est plus sur le serveur.' }

/** The books kept on this device. Also what every page becomes when the server is out of reach. */
export function KeptPage() {
  const s = useOffline()
  const player = useNow()
  const navigate = useNavigate()
  const books = s.items.filter(k => k.info)
  const done = books.filter(k => k.state === 'done'), coming = books.filter(k => k.state !== 'done')
  const by = new Map<number, Kept[]>()
  for (const k of done) { const id = k.info!.item.card.seriesId; by.set(id, [...by.get(id) ?? [], k]) }
  const alone = [...by.values()].filter(l => l.length === 1).flat().sort((a, b) => a.info!.title.localeCompare(b.info!.title))
  const series = [...by.values()].filter(l => l.length > 1).sort((a, b) => a[0].info!.item.seriesName.localeCompare(b[0].info!.item.seriesName))
  const wifi = hasWifi && <div className="mb-4"><Toggle checked={s.wifiOnly} onChange={setWifiOnly} label={t('Télécharger seulement en Wi-Fi')} /></div>
  const open = (item: ItemDetail) => { if (item.card.format === 'audio') void playItem(player, item.card.id); else void navigate({ to: '/read/$id', params: { id: String(item.card.id) } }) }
  return (
    <div className="page max-w-5xl">
      <h1 className="page-title">{t('Sur cet appareil')}</h1>
      {books.length > 0 && <p className="mt-1.5 text-dim">{t('{size} utilisés, {free} libres', { size: size(books.reduce((n, k) => n + k.bytes, 0)), free: size(s.free) })}</p>}
      {s.offline && (
        <p className="surface mt-6 flex items-start gap-3 p-4 text-[.95rem]"><CloudOff size={20} className="mt-0.5 shrink-0 text-accent" />{t('Le serveur est hors de portée. Ces livres s\'ouvrent quand même, et votre place lui sera envoyée à son retour.')}</p>
      )}

      {books.length === 0 && (
        <div className="py-14 text-center text-dim">
          <Owl pose="searching" size={220} className="mb-5" />
          <p className="mx-auto max-w-[44ch]">{t('Rien n\'est encore gardé ici. Sur la page d\'un livre, touchez « Garder sur l\'appareil » pour le lire ou l\'écouter sans connexion.')}</p>
        </div>
      )}

      {coming.length > 0 && (
        <section className="mt-9">
          <h2 className="sect-title mb-4">{t('En téléchargement')}<small>{coming.length}</small></h2>
          {s.waiting && <p className="mb-3 text-sm text-dim">{s.waiting === 'wifi' ? t('En attente du Wi-Fi.') : t('En attente du réseau.')}</p>}
          {s.waiting === 'wifi' && wifi}
          {!s.waiting && inBrowser && <p className="mb-3 text-sm text-dim">{t('Gardez cette page ouverte pendant le téléchargement.')}</p>}
          <ul className="surface divide-y divide-[var(--hair)]">{coming.map(k => <Row key={k.id} k={k} />)}</ul>
        </section>
      )}

      {alone.length > 0 && <ul className="surface mt-9 divide-y divide-[var(--hair)]">{alone.map(k => <Row key={k.id} k={k} whole onOpen={() => open(k.info!.item)} />)}</ul>}

      {series.map(list => (
        <section key={list[0].info!.item.card.seriesId} className="mt-9">
          <h2 className="sect-title mb-4">{list[0].info!.item.seriesName}<small>{list.length}</small></h2>
          <ul className="surface divide-y divide-[var(--hair)]">
            {list.sort((a, b) => (a.info!.item.card.number ?? 0) - (b.info!.item.card.number ?? 0)).map(k => <Row key={k.id} k={k} onOpen={() => open(k.info!.item)} />)}
          </ul>
        </section>
      ))}

      {s.waiting !== 'wifi' && <div className="mt-8">{wifi}</div>}
    </div>
  )
}

/** "whole": with the name of the series, when no heading says it. */
function Row({ k, whole, onOpen }: { k: Kept; whole?: boolean; onOpen?: () => void }) {
  const [sure, setSure] = useState(false)
  const item = k.info!.item, i = item.card, square = isSquare(item.kind)
  const place = placeOf(i.id)?.progress ?? i.progress
  const share = place?.finished ? 1 : place?.percent ?? 0
  const label = itemLabel(i, { series: item.seriesName, kind: item.kind, alone: item.alone, here: !!onOpen && !whole })
  return (
    <li className="flex items-center gap-4 p-3 sm:p-4">
      <button onClick={onOpen} disabled={!onOpen} className={`card-img shrink-0 ${square ? 'w-16' : 'w-12'} ${binding(square, item.kind)}`} style={{ aspectRatio: square ? '1' : '2 / 3' }} tabIndex={-1} aria-hidden>
        <Img k={i.cover ?? item.seriesCover} hash={i.blurhash} width={800} title="" className="h-full w-full" />
      </button>
      <div className="min-w-0 flex-1">
        <p className="font-semibold leading-snug [overflow-wrap:anywhere]">{item.kind === 'podcast' && (whole || !onOpen) ? `${item.seriesName} · ${label}` : label}</p>
        <p className="mt-0.5 text-sm text-dim">{k.state === 'error' ? <span className="text-red-400">{t(WRONG[k.error ?? ''] ?? 'Le téléchargement a échoué.')}</span>
          : k.state === 'done' ? [item.authors?.split(',')[0], i.duration > 0 ? formatHours(i.duration) : null, size(k.bytes)].filter(Boolean).join(', ')
          : k.state === 'running' ? `${Math.floor(k.share * 100)} %` : t('En attente')}</p>
        {(k.state === 'running' || share > 0) && <div className="meter mt-2 max-w-sm" role="progressbar" aria-valuenow={Math.round((k.state === 'done' ? share : k.share) * 100)}><span style={{ width: `${(k.state === 'done' ? share : k.share) * 100}%` }} /></div>}
      </div>
      {onOpen && <button className="btn btn-primary btn-icon shrink-0" onClick={onOpen} title={i.format === 'audio' ? t('Écouter') : t('Lire')} aria-label={i.format === 'audio' ? t('Écouter') : t('Lire')}>{i.format === 'audio' ? <Headphones size={19} /> : <BookOpen size={19} />}</button>}
      {k.state === 'error' && <button className="btn btn-ghost btn-icon shrink-0" onClick={retryKept} title={t('Réessayer')} aria-label={t('Réessayer')}><RotateCcw size={18} /></button>}
      <button className="btn btn-ghost btn-icon shrink-0" onClick={() => setSure(true)} title={t('Retirer de l\'appareil')} aria-label={t('Retirer de l\'appareil')}><Trash2 size={18} /></button>
      {sure && (
        <Modal title={t('Retirer de l\'appareil')} onClose={() => setSure(false)} footer={<><button className="btn btn-ghost" onClick={() => setSure(false)}>{t('Annuler')}</button><button className="btn btn-primary" onClick={() => { setSure(false); unkeep(k.id) }}>{t('Retirer')}</button></>}>
          <p>{t('« {title} » reste sur le serveur, avec votre place.', { title: k.info!.title })}</p>
        </Modal>
      )}
    </li>
  )
}

/** On the page of a book. In a browser it is a small button until it is used; an app is made for that, and says it in words. */
export function KeepButton({ item }: { item: ItemDetail }) {
  const s = useOffline()
  if (!canKeep) return null
  const k = s.items.find(x => x.id === keptId(item.card.id))
  const busy = k && k.state !== 'done' && k.state !== 'error'
  if (inBrowser && !k) return <button className="btn btn-ghost btn-icon" title={t('Garder sur l\'appareil')} aria-label={t('Garder sur l\'appareil')} onClick={() => keep(item)}><Smartphone size={18} /></button>
  return (
    <button className="btn btn-ghost" onClick={() => (!k ? keep(item) : k.state === 'error' ? retryKept() : unkeep(k.id))} title={busy ? t('Arrêter le téléchargement') : k?.state === 'done' ? t('Retirer de l\'appareil') : undefined}>
      <Smartphone size={18} className={k?.state === 'done' ? 'text-accent' : ''} />
      {!k ? t('Garder sur l\'appareil') : k.state === 'done' ? t('Sur cet appareil') : k.state === 'error' ? t('Réessayer') : k.state === 'running' ? `${Math.floor(k.share * 100)} %` : t('En attente')}
    </button>
  )
}

/** On the page of a series: how many. */
export function KeepSeries({ s }: { s: SeriesDetail }) {
  useOffline()
  const [open, setOpen] = useState(false)
  const [busy, setBusy] = useState(false)
  if (!canKeep) return null
  const fresh = s.items.filter(i => !keptOf(i.id)), next = fresh.filter(i => !i.progress?.finished)
  const choices: [string, typeof fresh][] = ([[t('Le prochain'), next.slice(0, 1)], [t('Les {n} prochains', { n: 5 }), next.slice(0, 5)], [t('Les {n} prochains', { n: 10 }), next.slice(0, 10)], [t('Tout ce qui reste à lire ({n})', { n: next.length }), next], [t('Tout ({n})', { n: fresh.length }), fresh]] as [string, typeof fresh][])
    .filter(([, l], n, all) => l.length > 0 && (n === 0 || l.length > all[n - 1][1].length))
  const go = async (list: typeof fresh) => { setBusy(true); try { await keepCards(list) } finally { setBusy(false); setOpen(false) } }
  return (
    <>
      <button className={`btn btn-ghost ${inBrowser ? 'btn-icon' : ''}`} title={inBrowser ? (fresh.length === 0 ? t('Sur cet appareil') : t('Garder sur l\'appareil')) : undefined} onClick={() => setOpen(true)} disabled={fresh.length === 0}><Smartphone size={18} className={fresh.length === 0 ? 'text-accent' : ''} />{inBrowser ? null : fresh.length === 0 ? t('Sur cet appareil') : t('Garder sur l\'appareil')}</button>
      {open && (
        <Modal title={t('Garder sur l\'appareil')} onClose={() => setOpen(false)}>
          <p className="mb-4 text-sm text-dim">{t('Pour lire ou écouter sans connexion.')}</p>
          <div className="space-y-2">{choices.map(([name, list]) => <button key={name} className="choice w-full" disabled={busy} onClick={() => void go(list)}>{name}</button>)}</div>
        </Modal>
      )}
    </>
  )
}
