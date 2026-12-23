import type { CSSProperties } from 'react'
import { img } from '../api'
import { isPhoto, parseOwl, type OwlKey } from '../owls'

/** An owl in its round window of glass. */
export function OwlFace({ owl, size, className = '', alt = '' }: { owl: OwlKey; size?: number; className?: string; alt?: string }) {
  const style: CSSProperties = { background: `url(avatars/back-${owl.backdrop}.webp) center / cover`, ...(size ? { width: size, height: size } : {}) }
  return <img src={`avatars/${owl.look}-${owl.plumage}.webp`} alt={alt} draggable={false} className={`shrink-0 rounded-full object-cover ${className}`} style={style} />
}

/** Someone's picture: their photo, or an owl. */
export function Avatar({ name, k, size = 36 }: { name: string; k: string | null | undefined; size?: number }) {
  return k && isPhoto(k)
    ? <img src={img(k, size > 100 ? 400 : 200)} alt={name} className="shrink-0 rounded-full object-cover ring-2 ring-white/10" style={{ width: size, height: size }} />
    : <OwlFace owl={parseOwl(k)} size={size} alt={name} className="ring-2 ring-white/10" />
}
