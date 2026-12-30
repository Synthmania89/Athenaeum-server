import { useEffect, useRef } from 'react'
import { bars, cells, lines, ranks, spark, type ChartOptions, type Drawn } from '../charts'

/** The charts of charts.ts inside a page made with React. */
export function Chart({ kind, ...o }: { kind: 'bars' | 'lines' } & ChartOptions) {
  const box = useRef<HTMLDivElement>(null), drawn = useRef<Drawn | null>(null), key = JSON.stringify([o.labels, o.series, o.height])
  useEffect(() => { drawn.current = (kind === 'bars' ? bars : lines)(box.current!, o); return () => { drawn.current?.end(); drawn.current = null } /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [kind])
  useEffect(() => { drawn.current?.set(o) /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [key])
  return <div ref={box} />
}
export function Heat(o: Parameters<typeof cells>[1]) {
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => { cells(box.current!, o) /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [JSON.stringify([o.values, o.rows, o.columns])])
  return <div ref={box} />
}
export function Ranks({ rows, format }: { rows: Parameters<typeof ranks>[1]; format?: (n: number) => string }) {
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => { ranks(box.current!, rows, format) /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [JSON.stringify(rows)])
  return <div ref={box} />
}
export function Spark({ values, max }: { values: number[]; max?: number }) {
  const box = useRef<HTMLSpanElement>(null)
  useEffect(() => { spark(box.current!, values, max) }, [values, max])
  return <span ref={box} className="spark-box" />
}
