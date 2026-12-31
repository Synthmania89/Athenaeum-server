import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from '@tanstack/react-router'
import { BookOpen, Check, ChevronDown, ExternalLink, Headphones, Info } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { api, formatHours, isSquare, itemLabel, type About, type ContinueEntry, type Edition, type PictureCredit, type SagaVolume } from '../api'
import { getLang, t, tn } from '../i18n'
import { ItemPoster } from './Cards'
import { Img } from './Img'
import { Row } from './Row'
import { Modal, Spinner } from './Modal'

/** People, series of books, other forms and credits. Nothing is shown while it is on its way, or when the device is offline. */
export function useAbout(type: 'series' | 'item', id: number | undefined) {
  const qc = useQueryClient()
  // While the server looks for the people and asks the other sources, the page asks it again: portraits come one after the other.
  const asked = useRef(0)
  useEffect(() => { asked.current = 0 }, [type, id])
  const { data } = useQuery({
    queryKey: [type, id, 'about'], queryFn: () => { asked.current++; return api.get<About>(`api/${type === 'series' ? 'series' : 'items'}/${id}/about`) }, enabled: id != null, retry: false,
    staleTime: q => (q.state.data?.more ? 0 : 60_000), refetchInterval: q => (q.state.data?.more && asked.current < 40 ? (asked.current < 12 ? 2500 : 6000) : false),
  })
  // It is done: the summary, the title and the cover may have changed too.
  const more = useRef(false)
  useEffect(() => {
    if (more.current && data && !data.more) void qc.invalidateQueries({ queryKey: [type, id], exact: true })
    more.current = data?.more ?? false
  }, [data, qc, type, id])
  return data
}

/** "fr" in the language of the reader: "français". */
export function languageName(code: string | null) {
  if (!code) return null
  try { return new Intl.DisplayNames([getLang()], { type: 'language' }).of(code) ?? code } catch { return code }
}

/** The other books of the same series, in their order, wherever they are on the shelves. */
export function SagaSection({ about, itemId }: { about: About | undefined; itemId: number | undefined }) {
  const saga = about?.saga
  if (!saga || saga.books.length < 2) return null
  return (
    <Row inside title={<>{saga.name}<small>{tn('{n} livre', '{n} livres', saga.books.length)}</small></>}>
        {saga.books.map(({ number, book }) => (
          <div key={book.item.id} className={book.item.id === itemId ? 'saga-here' : ''} aria-current={book.item.id === itemId ? 'true' : undefined}>
            <ItemPoster i={{ ...book.item, sagaNumber: number, title: book.item.title ?? book.seriesName }} square={isSquare(book.kind)} kind={book.kind} seriesName={book.seriesName} alone={book.alone} />
          </div>
        ))}
    </Row>
  )
}

/** The same book as a text, a recording or a translation, elsewhere in the libraries. */
/** `linked`, `pages`: books and series that the page names already. */
export function SameSection({ about, linked, pages }: { about: About | undefined; linked: number[]; pages?: number[] }) {
  const list = (about?.same ?? []).filter(s => !linked.includes(s.item.id) && !pages?.includes(s.item.seriesId))
  if (list.length === 0) return null
  return (
    <section className="mt-10">
      <h2 className="sect-title mb-4">{t('Le même livre, autrement')}</h2>
      <div className="grid gap-3 sm:grid-cols-2">{list.map(s => <SameCard key={s.item.id} s={s} />)}</div>
    </section>
  )
}

function SameCard({ s }: { s: ContinueEntry }) {
  const audio = s.item.format === 'audio'
  const Icon = audio ? Headphones : BookOpen
  return (
    <Link to="/item/$id" params={{ id: String(s.item.id) }} className="surface flex items-center gap-4 p-3 transition hover:border-[var(--hair-strong)]">
      <span className={`shrink-0 overflow-hidden rounded-md bg-well ${audio ? 'h-16 w-16' : 'h-[4.8rem] w-[3.2rem]'}`}><Img k={s.item.cover} hash={s.item.blurhash} width={200} title={s.item.title ?? s.seriesName} className="h-full w-full" /></span>
      <span className="min-w-0">
        <span className="line-clamp-2 font-semibold leading-snug">{itemLabel(s.item, { series: s.seriesName, kind: s.kind, alone: s.alone })}</span>
        <span className="mt-1 flex items-center gap-1.5 text-sm text-dim"><Icon size={14} className="text-accent" />{audio ? formatHours(s.item.duration) : s.item.pageCount > 0 ? tn('{n} page', '{n} pages', s.item.pageCount) : s.item.format.toUpperCase()}{s.item.year ? `, ${s.item.year}` : ''}</span>
      </span>
    </Link>
  )
}

/** Every book of a saga in its order, those that are not in the library too. The sources are asked when the list is opened. */
export function VolumesSection({ seriesId }: { seriesId: number }) {
  const [open, setOpen] = useState(false)
  const { data, isLoading, isError } = useQuery({ queryKey: ['series', seriesId, 'volumes'], queryFn: () => api.get<SagaVolume[]>(`api/series/${seriesId}/volumes`), enabled: open, staleTime: 3_600_000, retry: false })
  return (
    <section className="mt-10">
      <button className="flex w-full items-center gap-2 text-start" aria-expanded={open} onClick={() => setOpen(v => !v)}>
        <h2 className="sect-title">{t('Tous les livres de la saga')}{data && data.length > 0 && <small>{t('{n} sur {total} dans la bibliothèque', { n: data.filter(v => v.itemId != null).length, total: data.length })}</small>}</h2>
        <ChevronDown size={19} className={`shrink-0 text-dim transition ${open ? 'rotate-180' : ''}`} />
      </button>
      {open && (isLoading ? <Spinner label={t('Recherche…')} /> : isError || !data || data.length === 0 ? <p className="mt-3 text-sm text-dim">{t('Aucune source ne connaît la liste des livres de cette série.')}</p> : (
        <ol className="surface mt-4 gap-0 overflow-hidden md:columns-2 xl:columns-3">
          {data.map((v, n) => {
            const line = <><span className="w-9 shrink-0 text-end tabular-nums text-dim">{v.number}</span><span className="min-w-0 flex-1">{v.title}{v.year && <span className="ms-2 text-[.84rem] text-dim">{v.year}</span>}</span></>
            return (
              <li key={n} className="break-inside-avoid border-b border-[var(--hair)]">{v.itemId != null
                ? <Link to="/item/$id" params={{ id: String(v.itemId) }} className="flex items-baseline gap-4 px-4 py-2.5 font-semibold hover:text-accent">{line}<Check size={16} className="shrink-0 self-center text-accent" aria-label={t('Dans la bibliothèque')} /></Link>
                : <span className="flex items-baseline gap-4 px-4 py-2.5 text-dim">{line}</span>}</li>
            )
          })}
        </ol>
      ))}
    </section>
  )
}

const FORMATS: Record<Edition['format'], string> = { print: 'Papier', ebook: 'Livre numérique', audiobook: 'Livre audio' }

/** Every edition the sources know. They are asked when the list is opened, not before. */
export function EditionsSection({ itemId, workId }: { itemId: number | undefined; workId: number | null | undefined }) {
  const [open, setOpen] = useState(false)
  const { data, isLoading, isError } = useQuery({ queryKey: ['item', itemId, 'editions'], queryFn: () => api.get<Edition[]>(`api/items/${itemId}/editions`), enabled: open && itemId != null, staleTime: 3_600_000, retry: false })
  const [all, setAll] = useState(false)
  if (!workId || itemId == null) return null
  const list = data ? (all ? data : data.slice(0, 8)) : []
  return (
    <section className="mt-10">
      <button className="flex w-full items-center gap-2 text-start" aria-expanded={open} onClick={() => setOpen(v => !v)}>
        <h2 className="sect-title">{t('Éditions connues')}{data && <small>{data.length}</small>}</h2><ChevronDown size={19} className={`text-dim transition ${open ? 'rotate-180' : ''}`} />
      </button>
      {open && (isLoading ? <Spinner label={t('Recherche…')} /> : isError || !data || data.length === 0 ? <p className="mt-3 text-sm text-dim">{t('Aucune source ne connaît d\'autre édition.')}</p> : (
        <>
          <ul className="surface mt-4 divide-y divide-[var(--hair)] overflow-hidden">
            {list.map(e => (
              <li key={e.id} className="flex flex-wrap items-baseline gap-x-4 gap-y-1 px-4 py-3 text-[.92rem]">
                <span className="w-28 shrink-0 font-semibold">{t(FORMATS[e.format])}</span>
                <span className="min-w-0 flex-[1_1_16rem]">
                  {[e.publisher, e.year, languageName(e.language)].filter(Boolean).join(', ')}
                  <span className="block text-[.84rem] text-dim">{[e.narrators && t('Lu par {name}', { name: e.narrators }), e.duration ? formatHours(e.duration) : null, e.abridged ? t('version abrégée') : null, e.pages ? tn('{n} page', '{n} pages', e.pages) : null, e.isbn ? `ISBN ${e.isbn}` : e.asin ? `ASIN ${e.asin}` : null].filter(Boolean).join(', ')}</span>
                </span>
                {e.mine && <span className="chip chip-accent">{t('La vôtre')}</span>}
                {e.url && <a href={e.url} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1 text-[.84rem] text-dim hover:text-accent">{e.providerName}<ExternalLink size={12} /></a>}
              </li>
            ))}
          </ul>
          {data.length > 8 && <button className="mt-3 text-[.95rem] font-semibold text-accent hover:underline" onClick={() => setAll(v => !v)}>{all ? t('Moins') : t('Toutes ({n})', { n: data.length })}</button>}
        </>
      ))}
    </section>
  )
}

// ------------------------------------------------------------------ credits

const USES: Record<string, string> = { cover: 'Couverture', backdrop: 'Fond', banner: 'Bandeau', poster: 'Affiche', portrait: 'Portrait' }
const FIELDS: Record<string, string> = { summary: 'Résumé', authors: 'Auteurs', artists: 'Artistes', narrators: 'Narrateurs', guests: 'Invités', genres: 'Genres', tags: 'Étiquettes', publisher: 'Éditeur', rating: 'Note', title: 'Titre', saga: 'Série', isbn: 'ISBN', language: 'Langue', year: 'Année', status: 'Statut', ageRating: 'Classification', originalName: 'Titre original' }

export function PictureCreditLine({ c }: { c: PictureCredit }) {
  if (c.generated) return <span>{t('Dessiné par Athenaeum à partir de la couverture. Ce n\'est pas une image de l\'éditeur.')}</span>
  if (c.provider === 'file') return <span>{t('Prise dans le fichier du livre.')}</span>
  if (!c.provider) return <span className="text-dim">{t('Origine non notée.')}</span>
  const from = c.provider === 'upload' ? t('Envoyée par un administrateur') : c.provider === 'link' ? t('Choisie par un administrateur') : c.providerName
  return (
    <span>
      {c.author && <>{c.author}, </>}{c.page ? <a href={c.page} target="_blank" rel="noreferrer" className="text-accent hover:underline">{from}</a> : from}
      <span className="block text-[.84rem] text-dim">{c.license ? c.licenseUrl ? <a href={c.licenseUrl} target="_blank" rel="noreferrer" className="hover:underline">{c.license}</a> : c.license : t('Droits réservés à leur propriétaire')}</span>
    </span>
  )
}

/** "Sources and credits": each picture that is shown, with its author and licence, and where the texts were found. */
export function CreditsButton({ about }: { about: About | undefined }) {
  const [open, setOpen] = useState(false)
  if (!about || (about.pictures.length === 0 && about.texts.length === 0)) return null
  const by = new Map<string, string[]>()
  for (const x of about.texts) { const f = FIELDS[x.field]; if (f) by.set(x.providerName, [...(by.get(x.providerName) ?? []), t(f)]) }
  return (
    <>
      <button className="wide flex items-center gap-1.5 text-start text-[.88rem] font-semibold text-dim hover:text-accent" onClick={() => setOpen(true)}><Info size={15} />{t('Sources et crédits')}</button>
      {open && (
        <Modal title={t('Sources et crédits')} onClose={() => setOpen(false)}>
          <dl className="credits">
            {about.pictures.map(p => <div key={p.use}><dt>{t(USES[p.use] ?? p.use)}</dt><dd><PictureCreditLine c={p} /></dd></div>)}
            {[...by.entries()].map(([name, fields]) => <div key={name}><dt>{name}</dt><dd>{fields.join(', ')}</dd></div>)}
          </dl>
          <p className="mt-5 text-sm text-dim"><Link to="/sources" className="text-accent hover:underline">{t('Toutes les sources et leurs conditions')}</Link></p>
        </Modal>
      )}
    </>
  )
}
