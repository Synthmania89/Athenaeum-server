import { Camera, Check, Dices } from 'lucide-react'
import { useRef, useState } from 'react'
import { t } from '../i18n'
import { BACKDROPS, isPhoto, LOOKS, owlKey, parseOwl, PLUMAGES, randomOwl, type OwlKey } from '../owls'
import { OwlFace } from './Avatar'
import { Modal } from './Modal'

const swatch = (c: string[]) => `conic-gradient(${c.map((x, i) => `${x} ${i / c.length * 360}deg ${(i + 1) / c.length * 360}deg`).join(', ')})`
const ring = (on: boolean) => on ? 'ring-[3px] ring-[var(--accent)]' : 'ring-2 ring-transparent hover:ring-white/35'

/** A picture for an account: one of the owls, in any plumage and before any glass, or a photo. */
export function OwlPicker({ value, onPick, onPhoto, onClose }: { value: string | null | undefined; onPick: (key: string) => Promise<void>; onPhoto: (file: File) => Promise<void>; onClose: () => void }) {
  const [owl, setOwl] = useState<OwlKey>(() => parseOwl(value))
  const [busy, setBusy] = useState(false)
  const file = useRef<HTMLInputElement>(null)
  const set = (part: Partial<OwlKey>) => setOwl(o => ({ ...o, ...part }))
  const run = async (work: Promise<void>) => { setBusy(true); try { await work; onClose() } finally { setBusy(false) } }
  const name = LOOKS.flatMap(g => g.looks).find(l => l.id === owl.look)?.name ?? ''

  return (
    <Modal wide title={t('Choisir une chouette')} onClose={onClose} footer={<>
      <button className="btn btn-ghost me-auto" disabled={busy} onClick={() => file.current?.click()}><Camera size={16} />{t('Mettre ma photo')}</button>
      <button className="btn btn-primary" disabled={busy || (!isPhoto(value) && value === owlKey(owl))} onClick={() => void run(onPick(owlKey(owl)))}><Check size={16} />{t('Prendre cette chouette')}</button>
      <input ref={file} type="file" accept="image/*" className="hidden" onChange={e => { const f = e.target.files?.[0]; if (f) void run(onPhoto(f)); e.target.value = '' }} />
    </>}>
      <div className="gap-8 md:grid md:grid-cols-[15rem_1fr]">
        <div className="mb-6 md:sticky md:top-0 md:mb-0 md:self-start">
          <div className="flex items-center gap-5 md:block md:text-center">
            <OwlFace owl={owl} className="h-28 w-28 md:mx-auto md:h-48 md:w-48" />
            <div className="md:mt-3">
              <p className="text-lg font-bold leading-tight">{t(name)}</p>
              <button className="btn btn-ghost mt-2 h-9 px-3 text-sm" onClick={() => setOwl(randomOwl())}><Dices size={16} />{t('Au hasard')}</button>
            </div>
          </div>
          <Swatches title={t('Plumage')} list={PLUMAGES.map(p => ({ id: p.id, name: p.name, background: swatch(p.colours) }))} value={owl.plumage} onPick={plumage => set({ plumage })} />
          <Swatches title={t('Fond')} list={BACKDROPS.map(b => ({ ...b, background: `url(avatars/back-${b.id}.webp) center / cover` }))} value={owl.backdrop} onPick={backdrop => set({ backdrop })} />
        </div>
        <div className="space-y-6">
          {LOOKS.map(g => (
            <section key={g.title}>
              <h3 className="mb-3 font-semibold">{t(g.title)}</h3>
              <ul className="grid grid-cols-[repeat(auto-fill,minmax(4.75rem,1fr))] gap-x-2 sm:grid-cols-[repeat(auto-fill,minmax(5.5rem,1fr))] gap-y-4">
                {g.looks.map(l => (
                  <li key={l.id}>
                    <button className="group w-full text-center" aria-pressed={owl.look === l.id} onClick={() => set({ look: l.id })}>
                      <OwlFace owl={{ ...owl, look: l.id }} className={`mx-auto h-[4.4rem] w-[4.4rem] sm:h-[4.75rem] sm:w-[4.75rem] transition ${ring(owl.look === l.id)}`} />
                      <span className={`mt-2 block text-xs leading-tight ${owl.look === l.id ? 'font-semibold text-accent' : 'text-dim'}`}>{t(l.name)}</span>
                    </button>
                  </li>
                ))}
              </ul>
            </section>
          ))}
        </div>
      </div>
    </Modal>
  )
}

function Swatches({ title, list, value, onPick }: { title: string; list: { id: string; name: string; background: string }[]; value: string; onPick: (id: string) => void }) {
  return (
    <div className="mt-5" role="group" aria-label={title}>
      <h3 className="mb-2.5 text-sm font-semibold">{title}</h3>
      <div className="grid grid-cols-10 gap-2 md:grid-cols-5 md:gap-2.5">
        {list.map(s => <button key={s.id} title={t(s.name)} aria-label={t(s.name)} aria-pressed={value === s.id} onClick={() => onPick(s.id)} className={`aspect-square w-full max-w-9 rounded-full transition ${ring(value === s.id)}`} style={{ background: s.background }} />)}
      </div>
    </div>
  )
}
