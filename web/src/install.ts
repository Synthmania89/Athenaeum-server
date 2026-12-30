import { useSyncExternalStore } from 'react'

/** The site as an app of the device: what the browser offers is kept until somebody asks for it. */
interface Offer extends Event { prompt(): Promise<void>; userChoice: Promise<{ outcome: string }> }
let offer: Offer | null = null
const subs = new Set<() => void>(), tell = () => subs.forEach(f => f())
window.addEventListener('beforeinstallprompt', e => { e.preventDefault(); offer = e as Offer; tell() })
window.addEventListener('appinstalled', () => { offer = null; tell() })

const app = !!(window as unknown as { AthenaeumApp?: unknown }).AthenaeumApp
/** Already one: installed, or one of our apps. */
export const standing = () => app || matchMedia('(display-mode: standalone)').matches || (navigator as unknown as { standalone?: boolean }).standalone === true
export const apple = /iPhone|iPad/.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1)
/** "ask": one press installs it. "hand": Safari wants it done by hand. Null: nothing to offer here. */
export const useInstall = () => useSyncExternalStore(f => { subs.add(f); return () => { subs.delete(f) } }, () => (standing() ? null : offer ? 'ask' : apple ? 'hand' : null))
export async function install() { const o = offer; if (!o) return; offer = null; tell(); await o.prompt(); if ((await o.userChoice).outcome !== 'accepted') { offer = o; tell() } }
