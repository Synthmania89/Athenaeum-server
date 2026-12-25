import { useQuery } from '@tanstack/react-query'
import { Check, Library, Plus, X } from 'lucide-react'
import { useId, useRef, useState, type ReactNode } from 'react'
import { api, type LibraryKind } from '../api'
import { t, tn } from '../i18n'
import { sagaKey } from '../titles'

export interface KnownSaga { name: string; books: number; volumes: number[]; authors: string | null }

export const useSagas = (kind: LibraryKind, on = true) =>
  useQuery({ queryKey: ['admin', 'sagas', kind], queryFn: () => api.get<KnownSaga[]>(`api/admin/sagas?kind=${kind}`), enabled: on, staleTime: 30_000 })

const first = (authors: string | null | undefined) => (authors ?? '').split(',')[0].trim().toLowerCase()
const listed = (volumes: number[]) => volumes.length > 12 ? `${volumes.slice(0, 12).join(', ')}…` : volumes.join(', ')

/** The trilogy or the saga of a book: one that is on the server already, chosen in the list, or a new one, written as it is. */
export function SagaField({ kind, value, onChange, authors, tool, hint }: { kind: LibraryKind; value: string; onChange: (v: string) => void; authors: string | null; tool?: ReactNode; hint?: string }) {
  const id = useId(), box = useRef<HTMLDivElement>(null)
  const [open, setOpen] = useState(false)
  /** Opened on a book that has one already, the list shows them all: it is there to be changed. */
  const [typed, setTyped] = useState(false)
  const [at, setAt] = useState(-1)
  const sagas = useSagas(kind)
  const key = sagaKey(value), word = value.trim().toLowerCase()
  const now = (sagas.data ?? []).find(s => word !== '' && (s.name.toLowerCase() === word || (key !== '' && sagaKey(s.name) === key)))
  const near = (s: KnownSaga) => (first(authors) !== '' && first(s.authors) === first(authors) ? 0 : 1)
  const list = (sagas.data ?? []).filter(s => !typed || word === '' || s.name.toLowerCase().includes(word) || (key !== '' && sagaKey(s.name).includes(key)))
    .sort((a, b) => near(a) - near(b)).slice(0, 60)
  const fresh = typed && word !== '' && !list.some(s => s.name.toLowerCase() === word)
  const pick = (name: string) => { onChange(name); setOpen(false); setTyped(false); setAt(-1) }
  const rows = list.length + (fresh ? 1 : 0)
  return (
    <div ref={box} onBlur={e => { if (!e.currentTarget.contains(e.relatedTarget as Node | null)) { setOpen(false); setTyped(false); setAt(-1) } }}>
      <div className="mb-1.5 flex items-center justify-between gap-3"><label className="label mb-0" htmlFor={id}>{t('Saga ou trilogie')}</label>{tool}</div>
      <div className="relative">
        <input id={id} className="input pe-10" value={value} autoComplete="off" role="combobox" aria-expanded={open} aria-controls={`${id}-list`} aria-autocomplete="list" aria-activedescendant={at >= 0 ? `${id}-${at}` : undefined}
          placeholder={hint ?? t('Choisir ou écrire un nom…')}
          onFocus={() => setOpen(true)} onClick={() => setOpen(true)} onChange={e => { onChange(e.target.value); setTyped(true); setOpen(true); setAt(-1) }}
          onKeyDown={e => {
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); setOpen(true); if (rows > 0) setAt(n => (n + (e.key === 'ArrowDown' ? 1 : -1) + rows) % rows) }
            else if (e.key === 'Enter' && open) { e.preventDefault(); if (at >= 0 && at < list.length) pick(list[at].name); else pick(value.trim()) }
            else if (e.key === 'Escape' && open) { e.stopPropagation(); setOpen(false) }
          }} />
        {value !== '' && <button type="button" className="absolute end-1 top-1/2 grid h-8 w-8 -translate-y-1/2 place-items-center rounded-lg text-dim hover:text-fg" onClick={() => { onChange(''); setTyped(false) }} title={t('Retirer')} aria-label={t('Retirer')}><X size={16} /></button>}
      </div>
      {open && rows > 0 && (
        <div className="found" id={`${id}-list`} role="listbox" aria-label={t('Sagas déjà sur le serveur')} onMouseDown={e => e.preventDefault()}>
          {list.map((s, n) => (
            <button type="button" key={s.name} id={`${id}-${n}`} role="option" aria-selected={s === now} className={at === n ? 'on' : ''} onClick={() => pick(s.name)}>
              <Library size={17} className="shrink-0 text-accent" />
              <span className="min-w-0 flex-1"><b className="block truncate font-semibold">{s.name}</b><span className="block truncate text-[.84rem] text-dim">{[s.authors?.split(',')[0], tn('{n} livre', '{n} livres', s.books)].filter(Boolean).join(', ')}</span></span>
              {s === now && <Check size={17} className="shrink-0 text-accent" />}
            </button>
          ))}
          {fresh && (
            <button type="button" id={`${id}-${list.length}`} role="option" aria-selected={false} className={at === list.length ? 'on' : ''} onClick={() => pick(value.trim())}>
              <Plus size={17} className="shrink-0 text-accent" /><b className="min-w-0 truncate font-semibold">{t('Créer « {name} »', { name: value.trim() })}</b>
            </button>
          )}
        </div>
      )}
      {!open && now && now.volumes.length > 0 && <p className="mt-1.5 text-[.84rem] text-dim">{t('Déjà là : tomes {list}', { list: listed(now.volumes) })}</p>}
    </div>
  )
}
