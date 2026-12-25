import { useSyncExternalStore } from 'react'
import { currentTheme, logoPalette } from '../theme'

// The stained-glass owl. Every image is drawn once per interface theme by deploy/tools/logo (public/logo/<theme>-<style>-<part>.webp).
export type LogoStyle = 'a' | 'b' | 'rainbow'
export const LOGO_STYLES: { id: LogoStyle; name: string }[] = [
  { id: 'rainbow', name: 'Arc-en-ciel' }, { id: 'b', name: 'Lettres royales' }, { id: 'a', name: 'Lettres anciennes' },
]
const KEY = 'ath.logo'
let serverDefault: LogoStyle = 'rainbow'
const valid = (v: unknown): v is LogoStyle => LOGO_STYLES.some(s => s.id === v)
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
const useThemeId = () => logoPalette(useSyncExternalStore(subscribe, currentTheme))
export const logoUrl = (theme: string, style: LogoStyle, part: 'mark' | 'word' | 'small') => `logo/${style === 'rainbow' ? 'rainbow-a' : `${theme}-${style}`}-${style === 'b' && part === 'small' ? 'word' : part}.webp`

/** The owl in its round window, in the colours of the theme. */
export function LogoMark({ size = 44, className = '', style }: { size?: number; className?: string; style?: LogoStyle }) {
  const own = useStyle(), theme = useThemeId()
  return <img src={logoUrl(theme, style ?? own, 'mark')} alt="" width={size} height={size} draggable={false} className={`shrink-0 ${className}`} style={{ width: size, height: size }} />
}

/** "Athenaeum" cut in glass. The image has a margin for its glow: the letters are about 2/3 of the height. The ancient letters have a simpler drawing for small sizes. */
export function Wordmark({ height = 44, className = '', style }: { height?: number; className?: string; style?: LogoStyle }) {
  const own = useStyle(), theme = useThemeId()
  return <img src={logoUrl(theme, style ?? own, height < 60 ? 'small' : 'word')} alt="Athenaeum" width={height * 4.1} height={height} draggable={false} className={`max-w-full object-contain ${className}`} style={{ height }} />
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
