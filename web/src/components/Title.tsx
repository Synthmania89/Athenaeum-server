import type { Part } from '../titles'

/** The name of a book, its own title a little brighter than the saga and the volume that come with it. */
export function Title({ parts }: { parts: Part[] }) {
  const many = parts.length > 1 && parts.some(p => p.part === 'title')
  return <>{parts.map(p => <span key={p.part}>{p.before}<span className={[many && p.part !== 'title' && 'title-around', p.part === 'volume' && 'whitespace-nowrap'].filter(Boolean).join(' ') || undefined}>{p.text}</span></span>)}</>
}
