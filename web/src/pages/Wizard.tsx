import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Folder, Plus, Trash2 } from 'lucide-react'
import { useState } from 'react'
import { api, kindLabel } from '../api'
import { Brand, Center, Steps, WIZARD_KEY } from '../auth'
import { kindIcon } from '../components/Layout'
import { Spinner } from '../components/Modal'
import { t } from '../i18n'
import { emptyLib, LibraryDialog, type LibraryDraft } from '../admin/LibraryDialog'
import type { AdminLibrary, ProvidersInfo } from '../admin/ui'

/** First start, after the administrator account: libraries, then metadata, then done. */
export default function SetupWizard() {
  const qc = useQueryClient()
  const [step, setStep] = useState(2)
  const [editing, setEditing] = useState<LibraryDraft | null>(null)
  const libs = useQuery({ queryKey: ['admin', 'libraries'], queryFn: () => api.get<AdminLibrary[]>('api/admin/libraries') })
  const prov = useQuery({ queryKey: ['admin', 'providers'], queryFn: () => api.get<ProvidersInfo>('api/admin/metadata/providers') })
  const [language, setLanguage] = useState(() => (navigator.language || 'fr').slice(0, 2) === 'en' ? 'en' : 'fr')
  const [auto, setAuto] = useState(true)
  const [busy, setBusy] = useState(false)

  const finish = () => {
    try { sessionStorage.removeItem(WIZARD_KEY) } catch { /* private mode */ }
    void qc.invalidateQueries()
    location.replace(document.baseURI)
  }
  const saveMetadata = async () => {
    setBusy(true)
    try {
      const pluginId = prov.data?.providers.find(p => p.pluginId)?.pluginId
      if (pluginId) await api.put(`api/admin/plugins/${pluginId}/settings`, { language })
      await api.put('api/admin/settings', { 'metadata.autoAfterScan': String(auto) })
      setStep(4)
    } finally { setBusy(false) }
  }
  const remove = async (l: AdminLibrary) => { await api.del(`api/admin/libraries/${l.id}`); void libs.refetch() }

  return (
    <Center>
      <Steps current={step} />
      {step === 2 && (
        <>
          <Brand siteName={t('Bibliothèques')} subtitle={t('Ajoutez vos dossiers de BD, mangas, livres, livres audio ou podcasts. Autant que vous voulez, maintenant ou plus tard.')} />
          {libs.isLoading ? <Spinner /> : (
            <div className="mb-4 space-y-2">
              {libs.data?.map(l => {
                const Icon = kindIcon(l.kind)
                return (
                  <div key={l.id} className="flex items-center gap-3 rounded-xl bg-black/20 px-3 py-2.5">
                    <Icon size={18} className="text-accent" />
                    <div className="min-w-0 flex-1">
                      <div className="truncate text-sm font-semibold">{l.name}</div>
                      <div className="flex items-center gap-1 truncate text-xs text-dim"><Folder size={11} />{kindLabel(l.kind)} · {l.paths.join(' · ')}</div>
                    </div>
                    <button className="text-sm text-dim hover:text-accent" onClick={() => setEditing({ ...l })}>{t('Modifier')}</button>
                    <button className="text-dim hover:text-red-300" onClick={() => void remove(l)}><Trash2 size={15} /></button>
                  </div>
                )
              })}
              {libs.data?.length === 0 && <p className="rounded-xl border border-dashed border-line-dark p-4 text-center text-sm text-dim">{t('Aucune bibliothèque pour l\'instant.')}</p>}
            </div>
          )}
          <button className="btn btn-ghost mb-3 w-full" onClick={() => setEditing(emptyLib())}><Plus size={16} />{t('Ajouter une bibliothèque')}</button>
          <button className="btn btn-primary w-full" onClick={() => setStep(3)}>{libs.data?.length ? t('Suivant') : t('Passer cette étape')}</button>
        </>
      )}
      {step === 3 && (
        <>
          <Brand siteName={t('Métadonnées')} subtitle={t('Résumés, genres, couvertures et bannières viennent de sources en ligne (AniList, MangaDex, Audible, Google Books…).')} />
          <div className="space-y-4">
            <div>
              <label className="label">{t('Langue préférée des descriptions')}</label>
              <select className="input" value={language} onChange={e => setLanguage(e.target.value)}>
                <option value="fr">Français</option><option value="en">English</option>
              </select>
              <p className="mt-1 text-xs text-dim">{t('Utilisée quand une source propose plusieurs langues. Chaque bibliothèque peut avoir la sienne.')}</p>
            </div>
            <label className="flex cursor-pointer items-start gap-3">
              <input type="checkbox" className="mt-1 accent-[var(--accent)]" checked={auto} onChange={e => setAuto(e.target.checked)} />
              <span className="text-sm">{t('Chercher les métadonnées après chaque scan')}<span className="block text-xs text-dim">{t('Les nouvelles séries sont identifiées automatiquement.')}</span></span>
            </label>
            <p className="rounded-lg bg-black/20 p-3 text-xs leading-relaxed text-dim">{t('Certaines sources demandent une clé gratuite (ComicVine pour les comics, Hardcover, Podcast Index…). Ajoutez-les plus tard dans Administration › Métadonnées, avec un bouton pour les tester.')}</p>
          </div>
          <div className="mt-6 flex gap-2">
            <button className="btn btn-ghost" onClick={() => setStep(2)}>{t('Retour')}</button>
            <button className="btn btn-primary flex-1" disabled={busy} onClick={() => void saveMetadata()}>{t('Suivant')}</button>
          </div>
        </>
      )}
      {step === 4 && (
        <>
          <Brand owl="bravo" siteName={t('C\'est prêt !')} subtitle={libs.data?.length ? t('Le scan de vos bibliothèques a commencé ; elles se remplissent pendant que vous naviguez.') : t('Ajoutez vos bibliothèques quand vous voulez dans Administration › Bibliothèques.')} />
          <button className="btn btn-primary w-full" onClick={finish}>{t('Terminer')}</button>
        </>
      )}
      {editing && <LibraryDialog lib={editing} onClose={() => setEditing(null)} onSaved={() => void libs.refetch()} />}
    </Center>
  )
}
