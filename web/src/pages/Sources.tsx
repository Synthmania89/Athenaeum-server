import { useQuery } from '@tanstack/react-query'
import { ExternalLink } from 'lucide-react'
import { api, type SourceTerms } from '../api'
import { Spinner } from '../components/Modal'
import { t } from '../i18n'

/** Who is asked for texts and pictures, and under what conditions: for everybody, because some of the sources ask to be named. */
export function SourcesPage() {
  const { data, isLoading } = useQuery({ queryKey: ['sources'], queryFn: () => api.get<{ key: string; name: string; terms: SourceTerms | null }[]>('api/sources') })
  return (
    <div className="page max-w-[62rem]">
      <h1 className="page-title">{t('Sources')}</h1>
      <p className="mb-8 mt-3 max-w-3xl text-pretty leading-relaxed text-dim">{t('Les résumés, les couvertures et les portraits viennent de ces bases. Merci à ceux qui les tiennent. Sur la page d\'un livre, « Sources et crédits » dit d\'où vient chaque image.')}</p>
      {isLoading || !data ? <Spinner /> : (
        <ul className="surface divide-y divide-[var(--hair)] overflow-hidden">
          {data.map(s => (
            <li key={s.key} className="grid gap-x-6 gap-y-1.5 px-5 py-4 sm:grid-cols-[13rem_1fr]">
              <div className="font-semibold">{s.terms?.site ? <a href={s.terms.site} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1.5 hover:text-accent">{s.name}<ExternalLink size={13} className="text-dim" /></a> : s.name}</div>
              <div className="text-[.94rem]">
                {s.terms?.credit && s.terms.credit !== s.name && <p>{s.key === 'audiobookdb' ? <a href="https://audiobookdb.org" target="_blank" rel="noreferrer" className="text-accent hover:underline">{s.terms.credit}</a> : s.terms.credit}</p>}
                <p className="text-dim">{s.terms ? <Licence x={s.terms} /> : t('Conditions non vérifiées')}</p>
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

/** "Data: CC0. Pictures: each has its own licence." */
export function Licence({ x }: { x: SourceTerms }) {
  return (
    <>
      {t('Données : {x}.', { x: t(x.data ?? 'Non précisée') })} {x.pictures && t('Images : {x}.', { x: t(x.pictures) })}{' '}
      {x.url && <a href={x.url} target="_blank" rel="noreferrer" className="whitespace-nowrap text-accent hover:underline">{t('Conditions')}</a>}
    </>
  )
}
