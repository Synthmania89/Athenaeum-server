import { useQuery } from '@tanstack/react-query'
import { ArrowRight, Lock, RotateCcw, UserMinus, UserRoundPen } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, ApiError, img, type Candidate, type Compared, type LibraryKind, type Role, type Touched } from '../api'
import { Toggle } from '../admin/ui'
import { locale, t, tn } from '../i18n'
import { FIELD_NAMES, FIELDS_OF } from '../fields'
import { base, type Target } from './MetaDialogs'
import { Modal, Spinner } from './Modal'
import { roleName } from './People'
import { PeopleFound } from './PeopleEditor'
import { countBooks } from './Shelf'

// Putting a wrong entry right: somebody who is not of this book, fields that are not its own, another entry of a source.

const FIELD: Record<Role, string> = { author: 'authors', host: 'authors', artist: 'artists', narrator: 'narrators', guest: 'guests', studio: 'studios' }

/** Where somebody is taken out of. `books`: how many it goes to, when it is not only the page. */
export interface Scope { key: string; label: string; help?: string; url: string; body?: object; books?: number }
/** The page of a series: it alone, or with all of its books. A book: it alone, or its whole series. A collection: all that is in it. */
export function scopesOf(of: Target | { type: 'group'; id: number; name: string; books: number; kind: LibraryKind }): Scope[] {
  if (of.type === 'group') return [{ key: 'all', label: t('Toute la collection et ses {books}', { books: countBooks(of.books, of.kind) }), url: `api/admin/groups/${of.id}`, books: of.books }]
  if (of.type === 'item') return [{ key: 'one', label: of.data.kind === 'podcast' ? t('Cet épisode seulement') : t('Ce livre seulement'), url: base(of) },
    ...(of.data.standalone ? [] : [{ key: 'all', label: t('Toute la série « {name} » et ses livres', { name: of.data.seriesName }), url: `api/admin/series/${of.data.card.seriesId}`, body: { books: true }, books: 2 }])]
  const n = of.data.items.length
  return n < 2 ? [{ key: 'one', label: t('Ce livre'), url: base(of) }] : [
    { key: 'page', label: t('Cette page seulement'), help: t('Ses livres gardent ce nom.'), url: base(of), body: { books: false } },
    { key: 'all', label: t('Cette page et ses {books}', { books: countBooks(n, of.data.kind) }), help: t('Le nom est retiré de chaque livre de la série, en une seule fois.'), url: base(of), body: { books: true }, books: n }]
}

/** The X on somebody: from here only, or from all of the books. Nothing is done before it is confirmed; the other collections and the person are not touched. */
export function PersonOut({ name, roles, scopes, onClose, onDone }: { name: string; roles: Role[]; scopes: Scope[]; onClose: () => void; onDone: (scope: Scope, by: string | null, done: Touched) => void }) {
  const [scope, setScope] = useState(scopes[0].key)
  const [picked, setPicked] = useState<Role[]>(roles)
  const [swap, setSwap] = useState(false)
  const [by, setBy] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const s = scopes.find(x => x.key === scope)!
  const ask = (sure: boolean) => ({ do: swap ? 'replace' : 'remove', name, by: swap ? by.trim() || null : null, fields: [...new Set(picked.map(r => FIELD[r]))], sure, ...s.body })
  // How many exactly: said by the server, which knows whose name is on what.
  const count = useQuery({ queryKey: ['admin', 'person-out', s.url, name, picked.join(), scope], queryFn: () => api.post<Touched>(`${s.url}/people/change`, { ...ask(false), do: 'remove', by: null }), enabled: picked.length > 0, gcTime: 0, staleTime: 0 })
  const n = count.data
  const go = async () => {
    setBusy(true); setError(null)
    try { onDone(s, swap ? by.trim() : null, await api.post<Touched>(`${s.url}/people/change`, ask(true))); onClose() }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  return (
    <Modal title={swap ? t('Remplacer {name}', { name }) : t('Retirer {name}', { name })} onClose={onClose} footer={<>
      <button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button>
      <button className={`btn ${swap ? 'btn-primary' : 'btn-danger'}`} disabled={busy || picked.length === 0 || (swap && by.trim().length < 2) || !n || n.series + n.books === 0} onClick={() => void go()}>
        {swap ? <UserRoundPen size={16} /> : <UserMinus size={16} />}{swap ? t('Remplacer') : n && n.books > 1 ? tn('Retirer de {n} livre', 'Retirer de {n} livres', n.books) : t('Retirer')}</button>
    </>}>
      <div className="segments mb-5" role="tablist">
        <button role="tab" aria-selected={!swap} onClick={() => setSwap(false)}><UserMinus size={16} />{t('Retirer')}</button>
        <button role="tab" aria-selected={swap} onClick={() => setSwap(true)}><UserRoundPen size={16} />{t('Remplacer')}</button>
      </div>
      {swap && <div className="mb-5"><label className="label" htmlFor="po-by">{t('Par')}</label><input id="po-by" className="input" autoFocus value={by} onChange={e => setBy(e.target.value)} placeholder={t('Chercher ou écrire un nom…')} /><PeopleFound q={by} online={false} onPick={p => setBy(p.name)} /></div>}
      <div className="grid gap-2" role="radiogroup" aria-label={t('D\'où ?')}>
        {scopes.map(x => (
          <button key={x.key} type="button" role="radio" aria-checked={scope === x.key} onClick={() => setScope(x.key)} className={`choice ${scope === x.key ? 'choice-on' : ''}`}><b>{x.label}</b>{x.help && <span>{x.help}</span>}</button>
        ))}
      </div>
      {roles.length > 1 && <div className="mt-5"><div className="label">{t('Comme')}</div><div className="flex flex-wrap gap-2">{roles.map(r => <button key={r} type="button" className={`chip h-8 ${picked.includes(r) ? 'chip-accent' : ''}`} aria-pressed={picked.includes(r)} onClick={() => setPicked(p => (p.includes(r) ? p.filter(v => v !== r) : [...p, r]))}>{roleName(r)}</button>)}</div></div>}
      <p className="mt-5 min-h-6 font-semibold" aria-live="polite">{picked.length === 0 ? '\u00a0' : count.isFetching ? t('Calcul…') : n && said(n)}</p>
      <p className="mt-1 text-sm text-dim">{t('La fiche de {name} reste, et ses autres livres et collections aussi. Aucun fichier n\'est touché.', { name })}</p>
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}
/** "1 page and 12 books" */
export const said = (n: Touched) => {
  const parts = [n.series > 0 && tn('{n} page', '{n} pages', n.series), n.books > 0 && tn('{n} livre', '{n} livres', n.books)].filter((x): x is string => !!x)
  return parts.length ? new Intl.ListFormat(locale(), { type: 'conjunction' }).format(parts) : t('Rien à changer.')
}

// ------------------------------------------------------------------ forgetting fields

/** Some fields, or everything. What somebody wrote stays, unless it is asked for. */
export function ForgetDialog({ target, onClose, onDone }: { target: Target; onClose: () => void; onDone: (all: boolean) => void }) {
  const several = target.type === 'series' && target.data.items.length > 1
  const fields = FIELDS_OF(target.type, target.data.kind)
  const [all, setAll] = useState(true)
  const [some, setSome] = useState<string[]>([])
  const [books, setBooks] = useState(false)
  const [hand, setHand] = useState(false)
  const [look, setLook] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const body = { fields: some, books, hand, look }
  const n = useQuery({ queryKey: ['admin', 'forget', base(target), JSON.stringify(body)], queryFn: () => api.post<Touched>(`${base(target)}/metadata/forget`, { ...body, sure: false }), enabled: !all && some.length > 0, gcTime: 0, staleTime: 0, placeholderData: x => x }).data
  const run = async () => {
    setBusy(true); setError(null)
    try { if (all) await api.del(`${base(target)}/metadata?books=${books}`); else await api.post(`${base(target)}/metadata/forget`, { ...body, sure: true }); onDone(all || look); onClose() }
    catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  return (
    <Modal title={t('Remettre à zéro')} onClose={onClose} footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-danger" disabled={busy || (!all && (some.length === 0 || !n || n.series + n.books === 0))} onClick={() => void run()}><RotateCcw size={16} />{all ? t('Tout remettre à zéro') : t('Vider ces champs')}</button></>}>
      <div className="grid gap-2" role="radiogroup" aria-label={t('Quoi ?')}>
        <button type="button" role="radio" aria-checked={all} onClick={() => setAll(true)} className={`choice ${all ? 'choice-on' : ''}`}><b>{t('Toute la fiche')}</b><span>{t('Ce que vous avez écrit, la saga, les identifiants et les images choisies sont oubliés. Le fichier est relu, puis la fiche est identifiée de nouveau.')}</span></button>
        <button type="button" role="radio" aria-checked={!all} onClick={() => setAll(false)} className={`choice ${all ? '' : 'choice-on'}`}><b>{t('Seulement certains champs')}</b><span>{t('Le reste de la fiche ne bouge pas.')}</span></button>
      </div>
      {!all && <div className="mt-4"><FieldPick fields={fields} value={some} onChange={setSome} />
        <div className="mt-4"><Toggle checked={hand} onChange={setHand} label={t('Aussi ce qui a été écrit à la main')} help={t('Sinon, les champs au cadenas fermé sont gardés.')} /><Toggle checked={look} onChange={setLook} label={t('Chercher de nouveau ensuite')} /></div></div>}
      {several && <div className="mt-2"><Toggle checked={books} onChange={setBooks} label={t('Ses livres aussi')} help={t('Sinon, seule la page de la série repart à zéro.')} /></div>}
      {!all && some.length > 0 && n && <p className="mt-3 font-semibold">{said(n)}{n.kept > 0 && <span className="ms-2 font-normal text-dim">{tn('{n} gardé, écrit à la main', '{n} gardés, écrits à la main', n.kept)}</span>}</p>}
      <p className="mt-3 text-dim">{t('Les lectures en cours sont gardées, et aucun fichier n\'est touché.')}</p>
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
    </Modal>
  )
}

export function FieldPick({ fields, value, onChange }: { fields: string[]; value: string[]; onChange: (v: string[]) => void }) {
  return (
    <div>
      <div className="mb-2 flex items-center justify-between"><span className="label mb-0">{t('Champs')}</span><button type="button" className="text-sm font-semibold text-accent hover:underline" onClick={() => onChange(value.length === fields.length ? [] : fields)}>{value.length === fields.length ? t('Aucun') : t('Tous')}</button></div>
      <div className="flex flex-wrap gap-2">{fields.map(f => <button key={f} type="button" className={`chip h-8 px-3 ${value.includes(f) ? 'chip-accent' : ''}`} aria-pressed={value.includes(f)} onClick={() => onChange(value.includes(f) ? value.filter(x => x !== f) : [...value, f])}>{t(FIELD_NAMES[f] ?? f)}</button>)}</div>
    </div>
  )
}

// ------------------------------------------------------------------ another entry, field by field

/** What is written now next to what a source has. Each field is taken or left; one written by hand is left, unless it is ticked. */
export function Compare({ target, c, saga, language, name, onBack, onApplied }: { target: Target; c: Candidate; saga: boolean; language: string; name: string; onBack: () => void; onApplied: () => void }) {
  const q = useQuery({ queryKey: ['admin', 'compare', base(target), c.provider, c.externalId, saga, language], staleTime: 300_000, retry: false,
    queryFn: () => api.post<Compared>(`${base(target)}/metadata/compare`, { provider: c.provider, externalId: c.externalId, saga, language: language || null }) })
  const [take, setTake] = useState<Set<string> | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const d = q.data
  const lines = (d?.lines ?? []).filter(l => l.now != null || l.next != null), able = [...lines.filter(l => l.next != null && l.next !== l.now), ...(d?.cover.next ? [{ field: 'cover', locked: d.cover.locked, now: d.cover.now }] : [])]
  useEffect(() => { if (d && !take) setTake(new Set(able.filter(l => !l.locked).map(l => l.field))) // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [d])
  if (q.isError) return <div className="py-10 text-center"><p className="mb-4 text-dim">{t('Cette fiche ne répond pas.')}</p><button className="btn btn-ghost" onClick={onBack}>{t('Retour aux résultats')}</button></div>
  if (!d || !take) return <Spinner label={t('Lecture de la fiche…')} />
  const flip = (f: string) => setTake(s => { const n = new Set(s); if (n.has(f)) n.delete(f); else n.add(f); return n })
  const whole = able.every(l => take.has(l.field)), hand = able.some(l => l.locked && take.has(l.field))
  const apply = async () => {
    setBusy(true); setError(null)
    try {
      // Everything: the entry as a whole, with its wide pictures too. Otherwise what is ticked, and nothing else.
      await api.post(`${base(target)}/metadata/apply`, { provider: c.provider, externalId: c.externalId, also: c.also ?? [], saga, language: language || null, hand, ...(whole ? {} : { fields: [...take, 'ids'] }) }); onApplied()
    } catch (e) { setError(e instanceof ApiError ? e.message : t('Erreur')); setBusy(false) }
  }
  const same = lines.length - lines.filter(l => able.some(a => a.field === l.field)).length
  return (
    <div>
      <div className="mb-4 flex flex-wrap items-center gap-2">
        <button className="btn btn-ghost h-9 text-sm" onClick={onBack}>{t('Retour aux résultats')}</button>
        <span className="me-auto text-sm text-dim">{name}</span>
        <button type="button" className="chip h-8" onClick={() => setTake(new Set(able.map(l => l.field)))}>{t('Tout prendre')}</button>
        <button type="button" className="chip h-8" onClick={() => setTake(new Set(able.filter(l => l.now == null).map(l => l.field)))}>{t('Seulement ce qui manque')}</button>
        <button type="button" className="chip h-8" onClick={() => setTake(new Set())}>{t('Rien')}</button>
      </div>
      {able.length === 0 && <p className="py-8 text-center text-dim">{t('Cette fiche dit la même chose que la vôtre.')}</p>}
      <div className="compare" role="group" aria-label={t('Champs')}>
        {d.cover.next && <Pair field="cover" on={take.has('cover')} flip={flip} locked={d.cover.locked}
          now={d.cover.now ? <img src={img(d.cover.now, 200)} alt="" /> : null} next={<img src={d.cover.next} alt="" referrerPolicy="no-referrer" />} />}
        {able.filter(l => l.field !== 'cover').map(l => { const x = l as Compared['lines'][number]; return <Pair key={x.field} field={x.field} on={take.has(x.field)} flip={flip} locked={x.locked} now={x.now} next={x.next} /> })}
      </div>
      {same > 0 && able.length > 0 && <p className="mt-3 text-sm text-dim">{tn('{n} champ est déjà pareil ou absent de cette fiche.', '{n} champs sont déjà pareils ou absents de cette fiche.', same)}</p>}
      {error && <p className="mt-3 text-sm text-red-400">{error}</p>}
      <div className="sticky bottom-0 mt-5 flex justify-end gap-2 bg-[var(--drawer)] py-2">
        <button className="btn btn-primary" disabled={busy || (take.size === 0 && able.length > 0)} onClick={() => void apply()}>{busy ? '…' : whole ? t('Prendre cette fiche') : tn('Prendre {n} champ', 'Prendre {n} champs', take.size)}</button>
      </div>
    </div>
  )
}
function Pair({ field, on, flip, locked, now, next }: { field: string; on: boolean; flip: (f: string) => void; locked: boolean; now: React.ReactNode; next: React.ReactNode }) {
  return (
    <button type="button" role="checkbox" aria-checked={on} className={`pair ${on ? 'pair-on' : ''}`} onClick={() => flip(field)}>
      <span className="pair-name">{t(FIELD_NAMES[field] ?? field)}{locked && <Lock size={13} className="text-accent" aria-label={t('Écrit à la main')} />}</span>
      <span className="pair-now">{now ?? <i>{t('vide')}</i>}</span>
      <ArrowRight size={16} className="flip pair-to" aria-hidden />
      <span className="pair-next">{next}</span>
    </button>
  )
}
