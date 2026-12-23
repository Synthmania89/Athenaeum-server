import { img } from '../api'

/** User picture, or the initial on the accent colour. */
export function Avatar({ name, k, size = 36 }: { name: string; k: string | null | undefined; size?: number }) {
  return k
    ? <img src={img(k, size > 100 ? 400 : 200)} alt={name} className="shrink-0 rounded-full object-cover ring-2 ring-white/10" style={{ width: size, height: size }} />
    : <span className="grid shrink-0 place-items-center rounded-full bg-accent font-bold uppercase text-black" style={{ width: size, height: size, fontSize: size * 0.42 }}>{name.slice(0, 1)}</span>
}
