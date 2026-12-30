import { useEffect, useSyncExternalStore } from 'react'
import { getLang, t } from './i18n'
import { builtInTheme, THEMES, type Theme } from './themes'

const KEY = 'ath.theme'
// Before 1.4 the first visit stored 'dark-cinema' as if it had been picked, which hid the server's default theme.
const CHOSEN = 'ath.theme.chosen'
// The colours of the theme in use when a plugin gave it: the page is drawn before the list of the themes is there.
const COLOURS = 'ath.theme.colours'
const DEFAULT = 'ath.theme.default'
let applied = 'dark-cinema'
/** The theme on screen (the saved one, or the server's default). */
export const currentTheme = () => applied

const get = (k: string) => { try { return localStorage.getItem(k) } catch { return null } }
const put = (k: string, v: string | null) => { try { if (v == null) localStorage.removeItem(k); else localStorage.setItem(k, v) } catch { /* storage off */ } }

// ------------------------------------------------------------------ colours

type Rgb = [number, number, number]
const rgb = (hex: string): Rgb => [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16)) as Rgb
const hex = (c: number[]) => `#${c.map(v => Math.round(Math.min(255, Math.max(0, v))).toString(16).padStart(2, '0')).join('')}`
/** `part` of b in a. */
const mix = (a: string, b: string, part: number) => { const x = rgb(a), y = rgb(b); return hex(x.map((v, i) => v + (y[i] - v) * part)) }
const alpha = (c: string, a: number) => `rgba(${rgb(c).join(',')},${a})`

/** 0 (black) to 1 (white), for a colour written #rrggbb. */
export function luminance(c: string) {
  const [r, g, b] = rgb(c).map(v => v / 255).map(v => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4))
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}
export const contrast = (a: string, b: string) => { const [x, y] = [luminance(a), luminance(b)].sort((m, n) => n - m); return (x + 0.05) / (y + 0.05) }
/** The same colour, lighter or darker: towards black or white in lightness only, so that a pastel does not turn grey on the way. */
function shade(c: string, part: number, light: boolean) {
  const [r, g, b] = rgb(c).map(v => v / 255), hi = Math.max(r, g, b), lo = Math.min(r, g, b), d = hi - lo, l = (hi + lo) / 2
  const s = d === 0 ? 0 : d / (1 - Math.abs(2 * l - 1))
  const h = d === 0 ? 0 : hi === r ? ((g - b) / d + 6) % 6 : hi === g ? (b - r) / d + 2 : (r - g) / d + 4
  const to = light ? l + (1 - l) * part : l * (1 - part), k = (1 - Math.abs(2 * to - 1)) * s
  const x = k * (1 - Math.abs((h % 2) - 1)), m = to - k / 2
  return hex([[k, x, 0], [x, k, 0], [0, k, x], [0, x, k], [x, 0, k], [k, 0, x]][Math.floor(h) % 6].map(v => (v + m) * 255))
}
/** The colour, made lighter or darker until it can be read on every one of these grounds. */
function readable(c: string, grounds: string[], light: boolean, least = 4.6) {
  for (let i = 0; i <= 40; i++) { const x = shade(c, i / 40, light); if (grounds.every(g => contrast(x, g) >= least)) return x }
  return light ? '#ffffff' : '#000000'
}
const INK = '#14110a'

// ------------------------------------------------------------------ themes that plugins add

/** A theme as a plugin writes it: four colours are enough, the rest is worked out from them. */
export interface PluginTheme {
  id: string; name: string; names?: Record<string, string> | null; group?: string | null; family?: string | null
  background: string; surface?: string | null; text: string; dim?: string | null
  accent: string; accentLight?: string | null; accentDark?: string | null; accent2?: string | null; accent3?: string | null
  gradient?: string | null; logo?: string | null
}

export function fromPlugin(x: PluginTheme): Theme {
  const bg = x.background, light = luminance(bg) > luminance(x.text)
  const surface = x.surface ?? mix(bg, x.text, light ? 0.06 : 0.07)
  // Panels are drawn a little lighter than the page on a dark theme, and on a light one too: paper on a table.
  const card = light ? mix(bg, '#ffffff', luminance(bg) > 0.75 ? 0.62 : 0.2) : surface
  // The lights of its background are brightest at the edges of the page, where nothing is written.
  const lights = [...(x.gradient ?? '').matchAll(/#[0-9a-f]{6}/gi)].map(m => mix(bg, m[0], 0.7))
  const grounds = [bg, surface, card, ...lights]
  const accentText = readable(light ? x.accentDark ?? x.accent : x.accent, grounds, !light)
  return {
    id: x.id, name: x.name, names: x.names ?? undefined, group: x.group ?? undefined, family: x.family ?? undefined,
    darkerGradient: bg, lighterGradient: surface, darkerGradientAlpha: alpha(bg, 0.85), lighterGradientAlpha: alpha(surface, 0.85),
    card: alpha(card, light ? 0.86 : 0.9), cardGradient: `linear-gradient(180deg, ${surface}, ${bg})`,
    headerColor: alpha(light ? card : mix(bg, surface, 0.7), 0.9), drawerColor: alpha(light ? card : mix(bg, surface, 0.7), 0.97), sidebarBg: mix(bg, '#000000', light ? 0.03 : 0.2), navBg: alpha(bg, 0.95),
    border: mix(surface, x.text, 0.2), darkerBorder: mix(surface, x.text, 0.1),
    text: x.text, dimText: readable(x.dim ?? mix(x.text, bg, light ? 0.26 : 0.28), grounds, !light), muted: readable(mix(x.text, bg, 0.46), [bg], !light, 3.2),
    accent: x.accent, accentLight: x.accentLight ?? mix(x.accent, '#ffffff', 0.25), accentDark: x.accentDark ?? mix(x.accent, '#000000', 0.3), accentAlpha: alpha(x.accent, light ? 0.24 : 0.2),
    accent2: x.accent2 ?? undefined, accent3: x.accent3 ?? undefined, accentText,
    bg, bgSecondary: surface, backgroundGradient: x.gradient ?? `linear-gradient(0deg, ${bg} 35%, ${surface})`,
    blur: 'blur(10px)', scanlines: false, shadow: light ? '0 0.1em 0.15em rgba(0,0,0,0.15)' : '0 0.1em 0.15em rgba(0,0,0,0.4)',
    logo: x.logo ?? undefined,
  }
}

let list: Theme[] = THEMES
let asked: Promise<void> | null = null
/** Those of the plugins, once per visit. */
export function loadThemes() {
  return asked ??= fetch('api/themes').then(r => (r.ok ? r.json() as Promise<PluginTheme[]> : [])).then(more => {
    const given = more.filter(x => !builtInTheme(x.id))
    list = [...THEMES, ...given.map(fromPlugin)]
    raw = new Map(given.map(x => [x.id, x]))
    // The plugin may have changed its colours since the last visit, or be gone.
    if (wanted && !builtInTheme(wanted)) draw(find(wanted) ?? find(get(DEFAULT) ?? '') ?? THEMES[0])
    window.dispatchEvent(new Event('ath:look'))
  }).catch(() => { asked = null })
}
let raw: Map<string, PluginTheme> | null = null

function find(id: string): Theme | undefined {
  const known = list.find(x => x.id === id)
  if (known || raw) return known
  try { const kept = JSON.parse(get(COLOURS) ?? 'null') as PluginTheme | null; return kept?.id === id ? fromPlugin(kept) : undefined } catch { return undefined }
}
export const getTheme = (id: string): Theme => find(id) ?? THEMES[0]

const subscribe = (cb: () => void) => { window.addEventListener('ath:look', cb); return () => window.removeEventListener('ath:look', cb) }
/** All the themes of this server: its own, then those of its plugins. */
export function useThemes() {
  useEffect(() => { void loadThemes() }, [])
  return useSyncExternalStore(subscribe, () => list)
}
/** The one on screen, also when it only arrives after the page. */
export const useCurrentTheme = () => useSyncExternalStore(subscribe, currentTheme)
export const themeName = (x: Theme) => (x.group == null && !x.names ? t(x.name) : x.names?.[getLang()] ?? x.names?.en ?? x.name)
export const isLight = (x: Theme) => luminance(x.bg) > luminance(x.text)

const GROUPS: [string, string][] = [['pastel', 'Doux'], ['light', 'Clairs'], ['dark', 'Sombres'], ['vivid', 'Vifs'], ['mixed', 'Mélangés']]
/** The shelves of the picker. The server's own come first. */
export function themeGroups(all: Theme[]) {
  const ids = [...new Set(all.map(x => x.group ?? ''))].sort((a, b) => place(a) - place(b))
  return ids.map(id => ({ id, name: id === '' ? 'Athenaeum' : t(GROUPS.find(g => g[0] === id)?.[1] ?? id), themes: all.filter(x => (x.group ?? '') === id) }))
}
const place = (id: string) => (id === '' ? -1 : (GROUPS.findIndex(g => g[0] === id) + 1 || 99))

/** The logo is drawn in the colours of the server's own themes: for another one, that whose colour is nearest. */
export function logoPalette(id: string) {
  const x = getTheme(id)
  if (!x.group && !x.names) return x.id
  if (x.logo && builtInTheme(x.logo)) return x.logo
  const tone = isLight(x), a = rgb(x.accent)
  return THEMES.filter(b => isLight(b) === tone).map(b => { const c = rgb(b.accent); return [b.id, (a[0] - c[0]) ** 2 + (a[1] - c[1]) ** 2 + (a[2] - c[2]) ** 2] as const }).sort((m, n) => m[1] - n[1])[0][0]
}

// ------------------------------------------------------------------ putting one on

let wanted = ''

/**
 * Writes the theme as CSS variables in a <style> of its own; every component reads var(--...).
 * A stylesheet rather than inline styles, so the admin's custom CSS (loaded after it) can override any of them.
 */
export function applyTheme(id: string, chosen = true) {
  wanted = id
  const x = find(id)
  if (chosen) { put(KEY, id); put(CHOSEN, '1') }
  // One that a plugin gives, not seen yet by this browser: drawn as soon as the list is there.
  if (!x) void loadThemes()
  draw(x ?? THEMES[0])
}

/** The variables of a theme: on the page, and on the sample of it in the picker. */
export function themeVars(x: Theme): Record<string, string> {
  const light = isLight(x)
  // Written accents need a darker shade on a light theme. The text on an accent button takes whichever reads best.
  const under = [x.accent, x.accent2].filter(Boolean) as string[]
  const worst = (c: string) => Math.min(...under.map(u => contrast(c, u)))
  const on = x.group || x.names ? (worst(INK) >= worst('#ffffff') ? INK : '#ffffff') : luminance(x.accent) > 0.19 ? INK : '#ffffff'
  return {
    '--bg': x.bg, '--bg2': x.bgSecondary, '--bg-gradient': x.backgroundGradient, '--card': x.card, '--card-gradient': x.cardGradient,
    '--header': x.headerColor, '--drawer': x.drawerColor, '--border': x.border, '--border-dark': x.darkerBorder,
    '--text': x.text, '--dim': x.dimText, '--muted': x.muted,
    '--accent': x.accent, '--accent-light': x.accentLight, '--accent-dark': x.accentDark, '--accent-alpha': x.accentAlpha,
    '--darker': x.darkerGradient, '--lighter': x.lighterGradient, '--darker-a': x.darkerGradientAlpha, '--lighter-a': x.lighterGradientAlpha, '--shadow': x.shadow,
    '--accent-text': x.accentText ?? (light ? x.accentDark : x.accent), '--on-accent': on,
    ...(x.accent2 ? {
      '--accent-2': x.accent2,
      '--fill-accent': `linear-gradient(105deg, ${x.accent}, ${x.accent2})`,
      '--run': [x.accent, x.accent2, x.accent3].filter(Boolean).join(', '),
      '--ribbon': `linear-gradient(180deg, ${x.accent}, ${x.accent2})`,
      '--spark': x.accent3 ?? x.accent2,
    } : {}),
    // The lamp at the top of the page takes the colour of the accent: a deep one on a bright page would make a stain.
    ...((x.group || x.names) && light && contrast(x.accent, x.bg) > 2.6 ? { '--lamp': 'rgba(255,255,255,.42)' } : {}),
    // A deep accent would vanish on the dark track of a progress bar.
    ...(x.group || x.names ? { '--run-dark': [x.accent, ...(x.accent2 ? [x.accent2, x.accent3 ?? x.accent2] : [x.accentLight])].map(c => readable(c, ['#33333c'], true, 3)).join(', ') } : {}),
    'color-scheme': light ? 'light' : 'dark',
  }
}

// ------------------------------------------------------------------ a touch of one's own, over any theme

export type Corners = 'round' | 'soft' | 'square'
export const PATTERNS = ['none', 'dots', 'grid', 'lines', 'stars', 'waves', 'paper'] as const
export type Pattern = (typeof PATTERNS)[number]
export interface Touch { accent: string | null; corners: Corners; pattern: Pattern }
const ACCENT = 'ath.accent', CORNERS = 'ath.corners', PATTERN = 'ath.pattern'
export const touch = (): Touch => { const a = get(ACCENT), c = get(CORNERS), p = get(PATTERN) as Pattern; return { accent: a && /^#[0-9a-f]{6}$/i.test(a) ? a : null, corners: c === 'soft' || c === 'square' ? c : 'round', pattern: PATTERNS.includes(p) ? p : 'none' } }
/** The theme with an accent that somebody chose: its shades, its written colour and the letters over it are worked out again, so that it stays readable. */
export function withAccent(x: Theme, accent: string | null): Theme {
  if (!accent) return x
  const light = isLight(x), grounds = [x.bg, x.bgSecondary].filter(c => /^#[0-9a-f]{6}$/i.test(c))
  return { ...x, group: x.group ?? 'own', accent, accentLight: shade(accent, .25, true), accentDark: shade(accent, .28, false), accentAlpha: alpha(accent, light ? .22 : .2), accentText: readable(accent, grounds.length ? grounds : [x.bg], !light), accent2: undefined, accent3: undefined }
}
/** Said again after a change: the page follows at once. */
export function touched() { const x = find(wanted) ?? THEMES[0]; draw(x); window.dispatchEvent(new Event('ath:look')) }

function draw(given: Theme) {
  const own = touch(), x = withAccent(given, own.accent)
  document.documentElement.dataset.corners = own.corners
  document.documentElement.dataset.pattern = own.pattern
  document.documentElement.dataset.tone = isLight(x) ? 'light' : 'dark'
  let el = document.getElementById('ath-theme') as HTMLStyleElement | null
  if (!el) {
    el = document.createElement('style'); el.id = 'ath-theme'
    // Before the custom CSS when it is already there, otherwise at the end of <head>.
    document.head.insertBefore(el, document.getElementById('ath-custom-css'))
  }
  el.textContent = `:root{${Object.entries(themeVars(x)).map(([k, v]) => `${k}:${v}`).join(';')}}`
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', x.bg)
  if (raw) put(COLOURS, raw.has(x.id) ? JSON.stringify(raw.get(x.id)) : null)
  if (applied !== x.id) { applied = x.id; window.dispatchEvent(new Event('ath:look')) }
}

/** The theme picked in this browser or on the account, if any. */
function pickedTheme() {
  const v = get(KEY)
  return v === 'dark-cinema' && !get(CHOSEN) ? null : v
}

/** Before the server has answered: the one picked, or what its default was the last time. */
export const savedTheme = () => pickedTheme() ?? get(DEFAULT) ?? 'dark-cinema'

/** The server's default (admin setting), used until the user picks one. */
export function setServerDefaultTheme(id: string | undefined) {
  if (!id) return
  put(DEFAULT, id)
  if (!pickedTheme()) applyTheme(id, false)
}
