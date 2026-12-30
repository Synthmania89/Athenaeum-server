import { useMutation } from '@tanstack/react-query'
import { AlertTriangle, Folder, FolderOpen, Globe, Save, Trash2 } from 'lucide-react'
import { useEffect, useState } from 'react'
import { api, ApiError, kindLabel, type Category, type LibraryKind } from '../api'
import { Fold } from '../components/Fold'
import { kindIcon, LIBRARY_ICONS } from '../components/LibraryIcon'
import { Modal } from '../components/Modal'
import { LANGUAGES, num, t } from '../i18n'
import { ProviderOrderList, useProviders } from './Sources'
import { FolderPicker, KINDS, NO_RULES, Toggle, type AdminLibrary, type LibraryRules } from './ui'

export type LibraryDraft = Omit<AdminLibrary, 'id' | 'series' | 'items' | 'coverKey' | 'lastScanAt' | 'sortOrder' | 'besideError' | 'bytes' | 'formats'> & { id?: number }

export const emptyLib = (kind: LibraryKind = 'comic'): LibraryDraft => ({
  name: '', kind, category: kind === 'manga' ? 'manga' : null, paths: [], visible: true, adult: false, grouping: 'folder', useLocalMetadata: true, imageFolders: true, fetchMetadata: true,
  metadataProviders: null, metadataLanguage: null, readingMode: null, keepBeside: true, sagaPages: true, rules: NO_RULES,
})

/** What each content type reads, shown under the type picker. */
export const KIND_HELP: Record<LibraryKind, string> = {
  comic: 'BD et comics : CBZ, CBR, CB7, PDF et dossiers d\'images. Une série par dossier, lecture de gauche à droite.',
  manga: 'Mangas, manhwas, manhuas et webtoons : CBZ, CBR, PDF et dossiers d\'images. Chaque série se lit dans son sens : un manga de droite à gauche, un manhwa vers le bas.',
  book: 'Livres : EPUB et PDF, lus dans le navigateur. Les fichiers OPF sont reconnus.',
  audiobook: 'Livres audio : M4B, MP3, M4A, FLAC, OGG, OPUS. Un livre par dossier ; chapitres et metadata.json lus.',
  podcast: 'Podcasts : un dossier par émission avec ses épisodes audio.',
}

/** "Hentai", "Collection adulte", "BD 18+"...: 18+ by itself, until the switch is touched. Same rule as the server (AdultContent.cs). */
const ADULT_NAME = /hentai|porn|\bxxx\b|erotic|érotique|erotique|(?<!young[\s_-]*)\badults?\b|(?<!jeunes?[\s_-]*)\badultes?\b|18\s*\+/i

/** Default name for a new library of this type: the type itself, until the name is typed. */
const defaultName = (k: LibraryKind, c?: Category | null) => kindLabel(k, c)

/** Add or edit a library: content type, display name, folders, options, metadata sources. */
export function LibraryDialog({ lib, onClose, onSaved }: { lib: LibraryDraft; onClose: () => void; onSaved: (msg: string) => void }) {
  const isNew = lib.id == null
  const [v, setV] = useState<LibraryDraft>(() => (isNew && !lib.name ? { ...lib, name: defaultName(lib.kind, lib.category) } : lib))
  const [named, setNamed] = useState(!isNew || !!lib.name)
  const [adultChosen, setAdultChosen] = useState(!isNew)
  const [error, setError] = useState<string | null>(null)
  const [browse, setBrowse] = useState(false)
  const [manual, setManual] = useState('')
  const [clear, setClear] = useState(false)
  const prov = useProviders()
  const set = <K extends keyof LibraryDraft>(k: K, value: LibraryDraft[K]) => setV(o => ({ ...o, [k]: value }))
  const pickKind = (k: LibraryKind) => setV(o => ({
    ...o, kind: k, category: k !== 'manga' ? null : o.kind === 'manga' ? o.category : 'manga', name: named ? o.name : defaultName(k, k === 'manga' ? 'manga' : null),
    // Another type has other sources: back to that type's defaults.
    metadataProviders: o.kind === k ? o.metadataProviders : null,
    imageFolders: k === 'audiobook' || k === 'podcast' ? false : o.imageFolders,
  }))
  const pickCategory = (c: Category | null) => {
    if (v.kind === 'comic') { setV(o => ({ ...o, category: c, name: named ? o.name : defaultName('comic', c), fetchMetadata: c === 'magazine' ? false : o.fetchMetadata })); return }
    setV(o => ({ ...o, category: c, name: named ? o.name : defaultName('manga', c), adult: c === 'hentai' ? true : adultChosen ? o.adult : false }))
    if (c === 'hentai') setAdultChosen(true)
  }
  const kindChanged = !isNew && lib.kind !== v.kind
  const save = useMutation({
    mutationFn: () => {
      const body = { name: v.name.trim(), kind: v.kind, category: v.category ?? '', paths: v.paths, visible: v.visible, adult: v.adult, grouping: v.grouping, useLocalMetadata: v.useLocalMetadata, imageFolders: v.imageFolders, fetchMetadata: v.fetchMetadata,
        metadataProviders: v.metadataProviders ? v.metadataProviders.split(',') : [], metadataLanguage: v.metadataLanguage ?? '', readingMode: v.readingMode ?? '', keepBeside: v.keepBeside, sagaPages: v.sagaPages, rules: v.rules }
      if (!v.id) return api.post('api/admin/libraries', body)
      return api.put(`api/admin/libraries/${v.id}`, body).then(() => clear && !v.keepBeside ? api.del(`api/admin/libraries/${v.id}/beside`) : undefined)
    },
    onSuccess: () => { onSaved(v.id ? t('Bibliothèque enregistrée.') : t('Bibliothèque créée, scan lancé.')); onClose() },
    onError: e => setError(e instanceof ApiError ? e.message : t('Erreur')),
  })
  const addPath = (p: string) => { const x = p.trim(); if (x && !v.paths.includes(x)) set('paths', [...v.paths, x]) }
  const visual = v.kind !== 'audiobook' && v.kind !== 'podcast'
  const own = v.metadataProviders != null
  const order = own ? v.metadataProviders!.split(',').filter(Boolean) : prov.data?.order[v.kind] ?? []

  return (
    <Modal title={isNew ? t('Ajouter une bibliothèque') : t('Modifier « {name} »', { name: lib.name })} onClose={onClose}
      footer={<><button className="btn btn-ghost" onClick={onClose}>{t('Annuler')}</button><button className="btn btn-primary" disabled={!v.name.trim() || v.paths.length === 0 || save.isPending} onClick={() => save.mutate()}><Save size={16} />{isNew ? t('Ajouter') : t('Enregistrer')}</button></>}>
      <div className="space-y-5">
        <div>
          <label className="label">{t('Type de contenu')}</label>
          <div className="grid grid-cols-3 gap-2 sm:grid-cols-5">
            {KINDS.map(k => { const Icon = kindIcon(k); return (
              <button key={k} type="button" onClick={() => pickKind(k)} className={`flex flex-col items-center gap-1 rounded-xl border p-3 text-xs ${v.kind === k ? 'border-accent bg-accent-soft text-accent' : 'border-line-dark hover:bg-fg/5'}`}><Icon size={20} />{kindLabel(k)}</button>
            ) })}
          </div>
          {v.kind === 'manga' && (
            <div className="mt-3 flex flex-wrap items-center gap-2" role="radiogroup" aria-label={t('Sorte de mangas')}>
              {(['manga', 'manhwa', 'hentai'] as Category[]).map(c => <button key={c} type="button" role="radio" aria-checked={v.category === c} className={`chip h-9 px-4 text-[.88rem] ${v.category === c ? 'chip-accent' : ''}`} onClick={() => pickCategory(c)}>{kindLabel('manga', c)}</button>)}
              <span className="text-xs text-dim">{t(v.category === 'manhwa' ? 'Se lit vers le bas.' : v.category === 'hentai' ? 'Réservé aux comptes qui ont le droit au 18+.' : 'Se lit de droite à gauche.')}</span>
            </div>
          )}
          {v.kind === 'comic' && (
            <div className="mt-3 flex flex-wrap items-center gap-2" role="radiogroup" aria-label={t('Sorte de publications')}>
              {([null, 'magazine'] as const).map(c => <button key={c ?? 'comic'} type="button" role="radio" aria-checked={(v.category ?? null) === c} className={`chip h-9 px-4 text-[.88rem] ${(v.category ?? null) === c ? 'chip-accent' : ''}`} onClick={() => pickCategory(c)}>{kindLabel('comic', c)}</button>)}
              {v.category === 'magazine' && <span className="text-xs text-dim">{t('Rangés par date de parution, le plus récent d\'abord. La date se lit dans le nom : « Science 2024-06 », « juin 2024 ».')}</span>}
            </div>
          )}
          <p className="mt-2 text-xs leading-relaxed text-dim">{t(KIND_HELP[v.kind])}</p>
          {kindChanged && <p className="mt-2 flex items-start gap-1.5 text-xs text-amber-300"><AlertTriangle size={14} className="mt-px shrink-0" />{t('Changer le type relit toute la bibliothèque : séries et progression de lecture de cette bibliothèque sont recréées.')}</p>}
        </div>

        <div>
          <label className="label">{t('Nom d\'affichage')}</label>
          <div className="flex gap-2"><IconPicker kind={v.kind} category={v.category} value={v.rules.icon} onPick={icon => set('rules', { ...v.rules, icon })} /><input className="input" value={v.name} onChange={e => { setNamed(true); if (!adultChosen) set('adult', ADULT_NAME.test(e.target.value)); set('name', e.target.value) }} placeholder={defaultName(v.kind, v.category)} /></div>
          <p className="mt-1 text-xs text-dim">{t('Affiché dans le menu du haut et sur l\'accueil. Modifiable à tout moment.')}</p>
        </div>

        <div>
          <label className="label">{t('Dossiers')}</label>
          {v.paths.map((p, n) => (
            <div key={p} className="mb-1.5 flex items-center gap-2 rounded-lg bg-well px-3 py-2 text-sm">
              <Folder size={15} className="text-accent" /><span className="flex-1 truncate font-mono text-xs">{p}</span>
              <button className="text-dim hover:text-red-300" onClick={() => set('paths', v.paths.filter((_, i) => i !== n))}><Trash2 size={14} /></button>
            </div>
          ))}
          <div className="flex flex-wrap gap-2">
            <button className="btn btn-ghost h-9 text-sm" onClick={() => setBrowse(true)}><FolderOpen size={16} />{t('Parcourir…')}</button>
            <form className="flex min-w-[14rem] flex-1 gap-2" onSubmit={e => { e.preventDefault(); addPath(manual); setManual('') }}>
              <input className="input h-9 flex-1 font-mono text-xs" placeholder={t('ou collez un chemin : D:\\Livres\\BD')} value={manual} onChange={e => setManual(e.target.value)} />
              {manual.trim() && <button className="btn btn-ghost h-9 text-sm">{t('Ajouter')}</button>}
            </form>
          </div>
        </div>

        <div className="rounded-xl bg-well p-3">
          <div className="mb-1 text-sm font-semibold">{t('Options')}</div>
          <Toggle checked={v.useLocalMetadata} onChange={x => set('useLocalMetadata', x)} label={t('Lire les métadonnées des fichiers')}
            help={visual ? t('ComicInfo.xml et OPF ; prioritaires sur le premier rapprochement.') : t('Balises des fichiers audio et metadata.json.')} />
          <Toggle checked={v.keepBeside} onChange={x => set('keepBeside', x)} label={t('Garder les fiches et les images dans les dossiers')} help={t('Un fichier .info et les images choisies, à côté de chaque livre. Une bibliothèque ajoutée de nouveau, ici ou sur un autre serveur, retrouve tout.')} />
          {!isNew && lib.keepBeside && !v.keepBeside && <div className="ps-14"><Toggle checked={clear} onChange={setClear} label={t('Effacer ce qui y est déjà')} help={t('Seulement les fichiers écrits par le serveur. Vos livres et vos images restent.')} /></div>}
          {(v.kind === 'book' || v.kind === 'audiobook') && <Toggle checked={v.grouping === 'embeddedMetadata'} onChange={x => set('grouping', x ? 'embeddedMetadata' : 'folder')} label={t('Regrouper par série des métadonnées')} help={t('La série écrite dans l\'OPF plutôt que le dossier.')} />}
          {(v.kind === 'book' || v.kind === 'audiobook') && v.grouping === 'folder' && <Toggle checked={v.sagaPages} onChange={x => set('sagaPages', x)} label={t('Une page pour chaque saga')} help={t('Les livres d\'une même saga qui sont chacun dans leur dossier sont réunis sur une page.')} />}
          {visual && <Toggle checked={v.imageFolders} onChange={x => set('imageFolders', x)} label={t('Dossiers d\'images = un livre')} help={t('Un dossier d\'au moins 10 images devient un tome.')} />}
          {(v.kind === 'manga' || v.kind === 'comic') && (
            <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-1.5 py-2">
              <div><div className="text-sm font-semibold">{t('Sens de lecture')}</div><p className="text-xs text-dim">{t('Automatique : selon chaque série. Chacun peut lire autrement.')}</p></div>
              <select className="input h-9 w-56 text-sm" value={v.readingMode ?? ''} onChange={e => set('readingMode', e.target.value || null)} aria-label={t('Sens de lecture')}>
                <option value="">{t('Automatique')}</option><option value="rtl">{t('Droite → gauche')}</option><option value="ltr">{t('Gauche → droite')}</option><option value="vertical">{t('Vers le bas, en continu')}</option>
              </select>
            </div>
          )}
          <Toggle checked={v.visible} onChange={x => set('visible', x)} label={t('Visible')} help={t('Décochée : retirée des menus et de l\'accueil, sans être supprimée.')} />
          <Toggle checked={v.adult} onChange={x => { setAdultChosen(true); set('adult', x) }} label={t('Contenu 18+')} help={t('Seulement pour les comptes qui ont le droit au 18+ (Administration › Utilisateurs).')} />
        </div>

        <div className="rounded-xl bg-well p-3">
          <Toggle checked={v.fetchMetadata} onChange={x => set('fetchMetadata', x)} label={t('Chercher les métadonnées en ligne')} help={t('Résumés, genres, couvertures et bannières.')} />
          {v.fetchMetadata && prov.data && (
            <div className="mt-2 space-y-3">
              <div className="flex items-center justify-between gap-2">
                <span className="text-sm font-semibold">{t('Sources de métadonnées')}</span>
                <Toggle checked={!own} onChange={x => set('metadataProviders', x ? null : (prov.data.order[v.kind] ?? []).join(','))} label={t('Celles du type')} />
              </div>
              {own
                ? <ProviderOrderList kind={v.kind} all={prov.data.providers} order={order} onChange={list => set('metadataProviders', list.join(','))} />
                : <p className="text-xs text-dim">{order.map(k => prov.data.providers.find(p => p.key === k)?.name).filter(Boolean).join(' → ') || t('Aucune')}</p>}
              <div className="flex items-center gap-2">
                <Globe size={15} className="text-dim" />
                <label className="text-sm">{t('Langue des métadonnées')}</label>
                <select className="input h-8 w-40 text-xs" value={v.metadataLanguage ?? ''} onChange={e => set('metadataLanguage', e.target.value || null)}>
                  <option value="">{t('Par défaut')}</option>{LANGUAGES.map(l => <option key={l.id} value={l.id}>{l.name}</option>)}
                </select>
              </div>
            </div>
          )}
        </div>
        <Fold id="lib-rules" inside title={t('Fichiers, heure et suivi')} value={ruleWords(v.rules)}><RulesPart v={v} set={r => set('rules', r)} /></Fold>
        {error && <p className="text-sm text-red-400">{error}</p>}
      </div>
      {browse && <FolderPicker onClose={() => setBrowse(false)} onPick={p => { addPath(p); setBrowse(false) }} />}
    </Modal>
  )
}

/** The drawing of the library in the menus: that of its kind, or one of these. */
function IconPicker({ kind, category, value, onPick }: { kind: LibraryKind; category: Category | null; value?: string | null; onPick: (v: string | null) => void }) {
  const [open, setOpen] = useState(false), Icon = kindIcon(kind, category, value), Plain = kindIcon(kind, category)
  return (
    <div className="relative">
      <button type="button" className="btn btn-ghost btn-icon h-full min-h-11 w-11 text-accent" onClick={() => setOpen(o => !o)} aria-expanded={open} title={t('Icône dans les menus')} aria-label={t('Icône dans les menus')}><Icon size={20} /></button>
      {open && <><div className="fixed inset-0 z-40" onClick={() => setOpen(false)} />
        <div className="pop absolute start-0 top-[calc(100%+.4rem)] z-50 grid w-72 grid-cols-7 gap-1 p-2.5 fade-in">
          <button type="button" className="icon-tile" aria-pressed={!value} title={t('Celle du type')} aria-label={t('Celle du type')} onClick={() => { onPick(null); setOpen(false) }}><Plain /></button>
          {Object.entries(LIBRARY_ICONS).map(([k, I]) => <button key={k} type="button" className="icon-tile" aria-pressed={value === k} aria-label={k} onClick={() => { onPick(k); setOpen(false) }}><I /></button>)}
        </div></>}
    </div>
  )
}

const ENDINGS: Record<LibraryKind, string[]> = { comic: ['cbz', 'cbr', 'cb7', 'zip', 'rar', 'pdf', 'epub'], manga: ['cbz', 'cbr', 'cb7', 'zip', 'rar', 'pdf', 'epub'], book: ['epub', 'pdf', 'cbz', 'cbr'], audiobook: ['m4b', 'mp3', 'm4a', 'flac', 'ogg', 'opus'], podcast: ['mp3', 'm4a', 'ogg', 'opus'] }
const ruleWords = (r: LibraryRules) => [r.formats.length > 0 && r.formats.map(f => f.toUpperCase()).join(', '), r.ignore.length > 0 && t('{n} à ignorer', { n: r.ignore.length }), r.scan === 'off' ? t('à la demande') : r.scan].filter(Boolean).join(', ') || null

/** Which files, when, and from where to where a book is one that is being read. What would be left out is counted at once. */
function RulesPart({ v, set }: { v: LibraryDraft; set: (r: LibraryRules) => void }) {
  const r = v.rules, [ignore, setIgnore] = useState(r.ignore.join('\n')), [seen, setSeen] = useState<{ files: number; left: number; some: string[]; whole: boolean } | null>(null)
  const key = JSON.stringify([v.paths, r.formats, r.ignore])
  useEffect(() => {
    if (!v.paths.length || (!r.formats.length && !r.ignore.length)) { setSeen(null); return }
    let on = true; const w = window.setTimeout(() => void api.post<typeof seen>('api/admin/libraries/try', { name: v.name || '-', kind: v.kind, paths: v.paths, rules: r }).then(x => { if (on) setSeen(x) }, () => {}), 500)
    return () => { on = false; window.clearTimeout(w) }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])
  const daily = /^\d/.test(r.scan)
  return (
    <div className="space-y-4">
      <div><div className="label">{t('Formats acceptés')}</div><div className="flex flex-wrap gap-1.5">
        {ENDINGS[v.kind].map(f => <button key={f} type="button" className={`chip h-8 px-3 ${r.formats.includes(f) ? 'chip-accent' : ''}`} aria-pressed={r.formats.includes(f)} onClick={() => set({ ...r, formats: r.formats.includes(f) ? r.formats.filter(x => x !== f) : [...r.formats, f] })}>{f.toUpperCase()}</button>)}</div>
        <p className="mt-1.5 text-xs text-dim">{r.formats.length ? t('Seulement ceux-là. Les autres fichiers sont laissés de côté.') : t('Rien de choisi : tous ceux que le serveur sait lire.')}</p></div>
      <div><label className="label" htmlFor="lib-ignore">{t('Fichiers et dossiers à ignorer')}</label>
        <textarea id="lib-ignore" className="input font-mono text-xs" rows={3} spellCheck={false} value={ignore} placeholder={'*.sample.*\nRaw/*'} onChange={e => { setIgnore(e.target.value); set({ ...r, ignore: e.target.value.split('\n').map(x => x.trim()).filter(Boolean) }) }} />
        <p className="mt-1.5 text-xs text-dim">{t('Un par ligne. L\'étoile remplace n\'importe quoi. Un nom suffit pour laisser un dossier entier de côté.')}</p></div>
      {seen && seen.files > 0 && <div className={`rounded-xl p-3 text-sm ${seen.left === seen.files ? 'bg-red-500/15' : 'bg-well'}`} aria-live="polite"><b>{seen.left === 0 ? t('Aucun fichier n\'est laissé de côté.') : t('{n} fichiers sur {total} seraient laissés de côté.', { n: num(seen.left), total: num(seen.files) })}</b>{!seen.whole && ` ${t('(compté sur une partie)')}`}
        {seen.some.map(x => <div key={x} className="truncate font-mono text-xs text-dim" title={x}>{x}</div>)}{seen.left > 0 && v.id && <p className="mt-1 text-xs text-dim">{t('Ceux qui sont déjà dans la bibliothèque en sortent au prochain scan. Les fichiers restent où ils sont.')}</p>}</div>}
      <div className="flex flex-wrap items-center justify-between gap-3"><div><div className="text-sm font-semibold">{t('Quand relire les dossiers')}</div><p className="text-xs text-dim">{t('À l\'heure de l\'ordinateur qui fait tourner le serveur.')}</p></div>
        <div className="flex gap-2"><select className="input h-9 w-52 text-sm" aria-label={t('Quand relire les dossiers')} value={daily ? 'daily' : r.scan} onChange={e => set({ ...r, scan: e.target.value === 'daily' ? '03:30' : e.target.value })}><option value="">{t('Comme le serveur')}</option><option value="daily">{t('Une fois par jour')}</option><option value="off">{t('Seulement à la demande')}</option></select>
          {daily && <input type="time" className="input h-9 w-28 text-sm" aria-label={t('Heure')} value={r.scan} onChange={e => e.target.value && set({ ...r, scan: e.target.value })} />}</div></div>
      <div className="grid gap-4 sm:grid-cols-2">
        <label className="text-sm font-semibold">{t('Commencé à partir de {n} %', { n: num(r.started) })}<input type="range" className="mt-2 w-full accent-[var(--accent)]" min={0} max={10} step={.5} value={r.started} onChange={e => set({ ...r, started: +e.target.value })} /></label>
        <label className="text-sm font-semibold">{t('Terminé à partir de {n} %', { n: num(r.finished) })}<input type="range" className="mt-2 w-full accent-[var(--accent)]" min={80} max={100} step={.5} value={r.finished} onChange={e => set({ ...r, finished: +e.target.value })} /></label>
      </div>
    </div>
  )
}
