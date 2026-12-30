import { useQueryClient } from '@tanstack/react-query'
import { Plus, Trash2 } from 'lucide-react'
import { useRef, useState } from 'react'
import { api, ApiError } from '../api'
import { useMe } from '../auth'
import { FONTS, forgetOwnFonts, useOwnFonts, type OwnFont } from '../fonts'
import { t } from '../i18n'

/** The letters of the interface: ours, and those that people bring. The reader offers the same ones for books. */
export function FontPicker({ value, onPick }: { value: string; onPick: (id: string) => void }) {
  const me = useMe(), own = useOwnFonts()
  const one = (id: string, name: string, family: string, note: string | null, f?: OwnFont) => (
    <div key={id} className="group relative">
      <button aria-pressed={value === id} onClick={() => onPick(id)} className={`choice w-full ${value === id ? 'choice-on' : ''}`} style={{ fontFamily: family }}>
        <span className="block truncate pe-6 text-[.92rem] leading-snug sm:text-[1.05rem]">{name}</span>
        <span className="mt-0.5 block text-sm font-normal text-dim">{note ?? 'Aa Bb 123'}</span>
      </button>
      {f && (f.mine || me.isAdmin) && <Remove f={f} />}
    </div>
  )
  return (
    <>
      <div className="grid grid-cols-2 gap-2.5 sm:grid-cols-3 xl:grid-cols-4">
        {own.map(f => one(f.id, f.name, `"${f.family}"`, f.mine ? t('la vôtre') : t('du serveur'), f))}
        {FONTS.map(f => one(f.id, f.name, f.family, f.note ? t(f.note) : null))}
      </div>
      <AddFont />
    </>
  )
}

function Remove({ f }: { f: OwnFont }) {
  const qc = useQueryClient()
  const go = async () => { for (const x of f.faces) await api.del(x.url).catch(() => {}); forgetOwnFonts(); await qc.invalidateQueries({ queryKey: ['fonts'] }) }
  return <button className="absolute end-1.5 top-1.5 grid h-7 w-7 place-items-center rounded-lg text-dim opacity-0 transition hover:bg-fg/10 hover:text-fg focus-visible:opacity-100 group-hover:opacity-100 [@media(hover:none)]:opacity-100" title={t('Enlever')} aria-label={`${t('Enlever')} : ${f.name}`} onClick={() => void go()}><Trash2 size={14} /></button>
}

/** A file from the computer or the phone. An administrator may give it to everybody. */
export function AddFont({ onAdded, small }: { /** The font that has just arrived, as it is called in the settings. */ onAdded?: (id: string) => void; small?: boolean } = {}) {
  const me = useMe(), qc = useQueryClient(), file = useRef<HTMLInputElement>(null)
  const [all, setAll] = useState(false), [said, setSaid] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const send = async (files: FileList | null) => {
    if (!files?.length) return
    setBusy(true); setSaid(null); let came = ''
    for (const f of [...files]) {
      const form = new FormData(); form.append('file', f)
      try { const f = await api.post<{ name?: string }>(`api/fonts${all ? '?everybody=true' : ''}`, form); if (f?.name) came = `own:${f.name}` } catch (e) { setSaid(`${f.name} : ${e instanceof ApiError ? e.message : t('Erreur')}`) }
    }
    if (file.current) file.current.value = ''
    forgetOwnFonts(); await qc.invalidateQueries({ queryKey: ['fonts'] }); setBusy(false); if (came) onAdded?.(came)
  }
  return (
    <div className={`flex flex-wrap items-center gap-y-2 text-dim ${small ? 'gap-x-3 text-xs' : 'mt-4 gap-x-4 text-sm'}`}>
      <input ref={file} type="file" multiple accept=".ttf,.otf,.woff,.woff2" className="hidden" onChange={e => void send(e.target.files)} />
      <button className={`btn btn-ghost ${small ? 'h-8 text-xs' : 'h-9'}`} disabled={busy} onClick={() => file.current?.click()}><Plus size={16} />{t('Ajouter une police')}</button>
      {me.isAdmin && <label className="inline-flex cursor-pointer items-center gap-2"><input type="checkbox" className="h-4 w-4 accent-[var(--accent)]" checked={all} onChange={e => setAll(e.target.checked)} />{t('pour tout le monde')}</label>}
      <span role="status">{said ?? 'TTF, OTF, WOFF, WOFF2'}</span>
    </div>
  )
}
