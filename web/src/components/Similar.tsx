import { useQuery } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { api, isSquare, type SeriesCard } from '../api'
import { t } from '../i18n'
import { SeriesPoster, seriesInfo, useVisible } from './Cards'
import { Row } from './Row'

/** What looks like this one, among what is here. It is asked for when one comes near it. */
export function Similar({ of, id }: { of: 'item' | 'series'; id: number }) {
  const mark = useRef<HTMLDivElement>(null), [near, setNear] = useState(false), visible = useVisible()
  useEffect(() => { setNear(false); const el = mark.current; if (!el) return; const o = new IntersectionObserver(x => { if (x.some(e => e.isIntersecting)) { setNear(true); o.disconnect() } }, { rootMargin: '500px' }); o.observe(el); return () => o.disconnect() }, [id])
  const { data } = useQuery({ queryKey: ['like', of, id], queryFn: () => api.get<SeriesCard[]>(`api/${of === 'item' ? 'items' : 'series'}/${id}/like`), enabled: near, staleTime: 600_000 })
  const all = (data ?? []).filter(s => visible(seriesInfo(s, 'library')))
  return <div><div ref={mark} aria-hidden />{all.length > 0 && <Row inside title={t('Dans le même esprit')}>{all.map(s => <div key={s.id}><SeriesPoster s={s} square={!!s.kind && isSquare(s.kind)} /></div>)}</Row>}</div>
}
