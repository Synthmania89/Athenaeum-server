import { useSyncExternalStore } from 'react'
import { coloursOf, drawn, framed, isDrawn, markPicture, useLogoGroups, wordPicture, wordRatio } from '../logos'
import { currentTheme, logoPalette } from '../theme'

// The stained-glass owl. Every image is drawn once per interface theme by deploy/tools/logo (public/logo/<theme>-<style>-<part>.webp).
// Those that plugins bring are "drawing.mix" (logos.ts).
export type Glass = 'a' | 'b' | 'rainbow'
export type LogoStyle = Glass | `${string}.${string}`
export const LOGO_STYLES: { id: Glass; name: string }[] = [
  { id: 'rainbow', name: 'Arc-en-ciel' }, { id: 'b', name: 'Lettres royales' }, { id: 'a', name: 'Lettres anciennes' },
]
const KEY = 'ath.logo'
let serverDefault: LogoStyle = 'rainbow'
const valid = (v: unknown): v is LogoStyle => typeof v === 'string' && (LOGO_STYLES.some(s => s.id === v) || isDrawn(v))
export function savedLogo(): LogoStyle | null {
  try { const v = localStorage.getItem(KEY); return valid(v) ? v : null } catch { return null }
}
/** The server's default (admin setting), used until the user picks one. */
export function setServerDefaultLogo(id: string | undefined) { if (valid(id) && id !== serverDefault) { serverDefault = id; window.dispatchEvent(new Event('ath:look')) } }

const subscribe = (cb: () => void) => {
  window.addEventListener('ath:look', cb); window.addEventListener('ath:prefs', cb)
  return () => { window.removeEventListener('ath:look', cb); window.removeEventListener('ath:prefs', cb) }
}
const useStyle = () => useSyncExternalStore(subscribe, () => savedLogo() ?? serverDefault)
const useThemeId = () => useSyncExternalStore(subscribe, currentTheme)
/** One of stained glass, also for a logo whose plugin is gone; the files of a logo, for a device that keeps them. */
const glass = (s: LogoStyle): Glass => (LOGO_STYLES.some(x => x.id === s) ? s as Glass : 'rainbow')
export const logoFiles = (theme: string, style: LogoStyle) => (['mark', 'word', 'small'] as const).map(p => logoUrl(logoPalette(theme), glass(style), p))
export const logoUrl = (theme: string, style: Glass, part: 'mark' | 'word' | 'small') => `logo/${style === 'rainbow' ? 'rainbow-a' : `${theme}-${style}`}-${style === 'b' && part === 'small' ? 'word' : part}.webp`

/** The owl in its round window, in the colours of the theme. */
export function LogoMark({ size = 44, className = '', style }: { size?: number; className?: string; style?: LogoStyle }) {
  useLogoGroups()
  const own = useStyle(), theme = useThemeId(), which = style ?? own, d = isDrawn(which) ? drawn(which) : null
  // A drawing without a round window around it looks as large when it is a little smaller.
  if (d !== null) return <span className={`grid shrink-0 place-items-center ${className}`} style={{ width: size, height: size }}>{d && <img src={markPicture(d.drawing, coloursOf(d.mix, theme))} data-logo={which} alt="" width={size * (framed(d.drawing) ? 1 : .84)} height={size * (framed(d.drawing) ? 1 : .84)} draggable={false} />}</span>
  return <img src={logoUrl(logoPalette(theme), glass(which), 'mark')} alt="" width={size} height={size} draggable={false} className={`shrink-0 ${className}`} style={{ width: size, height: size }} />
}

/** "Athenaeum" cut in glass. The image has a margin for its glow: the letters are about 2/3 of the height. The ancient letters have a simpler drawing for small sizes. */
export function Wordmark({ height = 44, className = '', style }: { height?: number; className?: string; style?: LogoStyle }) {
  useLogoGroups()
  const own = useStyle(), theme = useThemeId(), which = style ?? own, d = isDrawn(which) ? drawn(which) : null
  if (d !== null) return (
    <span className={`max-w-full ${className.includes('block') ? '' : 'block'} ${className}`} style={{ height }}>
      <span className={`flex h-full items-center ${className.includes('mx-auto') ? 'justify-center' : 'ps-2.5'}`}>{d && <img src={wordPicture(d.drawing, coloursOf(d.mix, theme))} alt="Athenaeum" draggable={false} className="max-w-full object-contain" style={{ height: height * .66, width: height * .66 * wordRatio(d.drawing) }} />}</span>
    </span>
  )
  return <img src={logoUrl(logoPalette(theme), glass(which), height < 60 ? 'small' : 'word')} alt="Athenaeum" width={height * 4.1} height={height} draggable={false} className={`max-w-full object-contain ${className}`} style={{ height }} />
}

/** Another server name than Athenaeum: gilded, in the letters of the chosen logo. */
export function SiteName({ name }: { name: string }) {
  const s = useStyle()
  return <span className={`site-name ${s === 'b' ? 'site-name-royal' : ''}`}>{name}</span>
}

export type OwlPose = 'welcome' | 'listening' | 'searching' | 'asleep' | 'oops' | 'bravo'
/** The mascot. */
export function Owl({ pose, size = 180, className = '' }: { pose: OwlPose; size?: number; className?: string }) {
  return <img src={`logo/owl-${pose}.webp`} alt="" width={size} height={size * 420 / 440} draggable={false} className={`mx-auto max-w-full ${className}`} />
}
