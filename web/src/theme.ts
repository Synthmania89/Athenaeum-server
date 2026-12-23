import { THEMES, getTheme, type Theme } from './themes'

export { THEMES }

const KEY = 'ath.theme'
// Before 1.4 the first visit stored 'dark-cinema' as if it had been picked, which hid the server's default theme.
const CHOSEN = 'ath.theme.chosen'
let applied = 'dark-cinema'
/** The theme on screen (the saved one, or the server's default). */
export const currentTheme = () => applied

/** 0 (black) to 1 (white), for a colour written #rrggbb. */
function luminance(hex: string) {
  const [r, g, b] = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255).map(c => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4))
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}

/**
 * Writes the theme as CSS variables in a <style> of its own; every component reads var(--...).
 * A stylesheet rather than inline styles, so the admin's custom CSS (loaded after it) can override any of them.
 */
export function applyTheme(id: string, chosen = true) {
  const t: Theme = getTheme(id)
  const vars: string[] = []
  const set = (k: string, v: string) => { vars.push(`${k}:${v}`) }
  set('--bg', t.bg); set('--bg2', t.bgSecondary); set('--bg-gradient', t.backgroundGradient)
  set('--card', t.card); set('--card-gradient', t.cardGradient)
  set('--header', t.headerColor); set('--drawer', t.drawerColor)
  set('--border', t.border); set('--border-dark', t.darkerBorder)
  set('--text', t.text); set('--dim', t.dimText); set('--muted', t.muted)
  set('--accent', t.accent); set('--accent-light', t.accentLight); set('--accent-dark', t.accentDark); set('--accent-alpha', t.accentAlpha)
  set('--darker', t.darkerGradient); set('--lighter', t.lighterGradient)
  set('--darker-a', t.darkerGradientAlpha); set('--lighter-a', t.lighterGradientAlpha)
  set('--shadow', t.shadow)
  // Three themes are light: written accents need a darker shade there. The text on an accent button takes whichever reads best.
  const light = luminance(t.bg) > 0.5
  set('--accent-text', light ? t.accentDark : t.accent)
  set('--on-accent', luminance(t.accent) > 0.19 ? '#14110a' : '#ffffff')
  set('color-scheme', light ? 'light' : 'dark')
  document.documentElement.dataset.tone = light ? 'light' : 'dark'
  let el = document.getElementById('ath-theme') as HTMLStyleElement | null
  if (!el) {
    el = document.createElement('style'); el.id = 'ath-theme'
    // Before the custom CSS when it is already there, otherwise at the end of <head>.
    document.head.insertBefore(el, document.getElementById('ath-custom-css'))
  }
  el.textContent = `:root{${vars.join(';')}}`
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', t.bg)
  if (chosen) try { localStorage.setItem(KEY, t.id); localStorage.setItem(CHOSEN, '1') } catch { /* storage off */ }
  if (applied !== t.id) { applied = t.id; window.dispatchEvent(new Event('ath:look')) }
}

/** The theme picked in this browser or on the account, if any. */
function pickedTheme() {
  try {
    const v = localStorage.getItem(KEY)
    return v === 'dark-cinema' && !localStorage.getItem(CHOSEN) ? null : v
  } catch { return null }
}

export function savedTheme() { return pickedTheme() ?? 'dark-cinema' }

/** The server's default (admin setting), used until the user picks one. */
export function setServerDefaultTheme(id: string | undefined) {
  if (id && !pickedTheme()) applyTheme(id, false)
}
