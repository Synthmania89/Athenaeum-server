import { FileJson, FileSpreadsheet, Layers2, ListChecks } from 'lucide-react'
import { t } from '../i18n'
import { usePicks } from '../picks'
import { DotsMenu } from './Menu'

/** What is done with a list as a whole: choose in it, take it away as a file. */
export function ListMenu({ params, one, canPick = true }: { params: URLSearchParams; /** One card for a book in all its forms. */ one?: { on: boolean; set: (v: boolean) => void }; canPick?: boolean }) {
  const p = usePicks()
  const file = (kind: 'csv' | 'json') => { const q = new URLSearchParams(params); for (const k of ['sort', 'dir', 'limit', 'then', 'thenDir', 'one']) q.delete(k); q.set('file', kind); location.href = new URL(`api/find/export?${q}`, document.baseURI).href }
  return <DotsMenu className="btn btn-ghost btn-icon shrink-0" label={t('Choisir plusieurs, exporter')} groups={[
    [canPick ? { label: p.on() ? t('Ne plus choisir') : t('Choisir plusieurs'), Icon: ListChecks, run: () => (p.on() ? p.end() : p.begin()) } : null, one ? { label: one.on ? t('Une carte pour chaque version') : t('Une seule carte par livre'), Icon: Layers2, run: () => one.set(!one.on) } : null],
    [{ label: t('Exporter en CSV'), Icon: FileSpreadsheet, hint: 'Excel', run: () => file('csv') }, { label: t('Exporter en JSON'), Icon: FileJson, run: () => file('json') }]]} />
}
