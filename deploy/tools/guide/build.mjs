// The guide of docs/maintaining.md, as a PDF to print or to read: docs/Athenaeum-guide.pdf.
//   npm install && npx playwright install chromium      once, in this folder
//   node build.mjs                                      docs/maintaining.md > docs/Athenaeum-guide.pdf
//   node build.mjs another.md another.pdf               the same for a translation; its first lines say its words
// In the text: "<!-- owl: wizard, hue: 290 -->" before a chapter chooses its owl (web/public/avatars, web/public/logo) and the colour of its glass.
import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, extname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { createRequire } from 'node:module'
import { Marked } from 'marked'
import { chromium } from 'playwright'
import { getDocument } from 'pdfjs-dist/legacy/build/pdf.mjs'

const here = dirname(fileURLToPath(import.meta.url)), root = join(here, '../../..')
const from = resolve(process.argv[2] ?? join(root, 'docs/maintaining.md')), to = resolve(process.argv[3] ?? join(root, 'docs/Athenaeum-guide.pdf'))
const need = createRequire(import.meta.url).resolve
const TYPES = { '.webp': 'image/webp', '.png': 'image/png', '.svg': 'image/svg+xml', '.woff2': 'font/woff2' }
const uri = f => `data:${TYPES[extname(f)]};base64,${readFileSync(f).toString('base64')}`
const module = f => join(here, 'node_modules', f)
const esc = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')

// ---------------------------------------------------------------- the text
const text = readFileSync(from, 'utf8').replace(/\r\n/g, '\n')
const head = Object.fromEntries(/^<!--\n([\s\S]*?)\n-->/.exec(text)[1].split('\n').map(l => { const i = l.indexOf(': '); return [l.slice(0, i), l.slice(i + 2)] }))
const lang = head.lang ?? 'en'
// In French, a space that does not break goes before : ; ? ! » and after «. Not in the code.
const spaces = s => lang !== 'fr' ? s : s.split(/(```[\s\S]*?```|`[^`]*`)/).map((x, i) => i % 2 ? x : x.replace(/ ([:;?!»])(?=[\s*.,)<|]|$)/gm, '\u00a0$1').replace(/« /g, '«\u00a0')).join('')
// What says where to find the PDF is for GitHub only.
const [intro, ...parts] = spaces(text).replace(/^<!--[\s\S]*?-->\n+# .*\n/, '').replace(/\n[^\n]*\]\([\w-]+\.pdf\)\.?\n/, '\n').split(/\n(?=<!-- owl: )/)
const version = /<Version>(.*?)</.exec(readFileSync(join(root, 'src/AthenaeumServer/AthenaeumServer.csproj'), 'utf8'))[1]

// The same names for the titles as on GitHub, so that the links of the text work in both.
const slug = s => s.toLowerCase().split(/<[^>]*>/).join('').replace(/[^\p{L}\p{N}\s_-]/gu, '').trim().replace(/\s/g, '-')
const alerts = Object.fromEntries(['NOTE', 'TIP', 'IMPORTANT', 'WARNING', 'CAUTION'].map((k, i) => [k, head.alerts.split(', ')[i]]))
const SIGNS = {
  NOTE: '<circle cx="12" cy="12" r="9"/><path d="M12 11v5M12 8h.01"/>', TIP: '<path d="M9 18h6M10 21h4M8.500 14.500A6 6 0 1 1 15.500 14.500c-.8.7-1 1.300-1 2.500h-5c0-1.200-.2-1.800-1-2.500z"/>',
  IMPORTANT: '<path d="M12 3l2.600 5.700 6.100.7-4.500 4.200 1.200 6.100L12 16.700 6.600 19.700l1.200-6.100L3.300 9.400l6.100-.7z"/>', WARNING: '<path d="M12 4 2.500 20h19zM12 10v4M12 17h.01"/>', CAUTION: '<path d="M8.300 3h7.400L21 8.300v7.400L15.700 21H8.300L3 15.700V8.300zM12 8v5M12 16h.01"/>',
}
const md = new Marked({ gfm: true })
md.use({ renderer: {
  heading({ tokens, depth, text }) { return `<h${depth} id="${slug(text)}">${this.parser.parseInline(tokens)}</h${depth}>\n` },
  code({ text, lang }) { return lang === 'mermaid' ? `<div class="flow"><pre class="mermaid">${esc(text)}</pre></div>` : `<pre class="code">${esc(text).split('\n').map(l => `<span class="l">${/^\s*#/.test(l) && lang !== 'text' ? `<i>${l}</i>` : l || ' '}</span>`).join('')}</pre>` },
  image({ href, text }) { return `<img src="${uri([resolve(dirname(from), href), join(root, 'docs', href)].find(existsSync))}" alt="${esc(text)}">` },
  link({ href, tokens }) {
    // A link to another file of the project goes to GitHub.
    const url = /^(#|https?:|mailto:)/.test(href) ? href : `https://github.com/Synthmania89/Athenaeum-server/blob/main/docs/${href}`
    return `<a href="${url}">${this.parser.parseInline(tokens)}</a>`
  },
  table(t) {
    const cell = c => this.parser.parseInline(c.tokens), named = t.header.some(c => c.text)
    return `<table class="c${t.header.length}">${named ? `<thead><tr>${t.header.map(c => `<th>${cell(c)}</th>`).join('')}</tr></thead>` : ''}<tbody>${t.rows.map(r => `<tr>${r.map(c => `<td>${cell(c)}</td>`).join('')}</tr>`).join('')}</tbody></table>`
  },
  blockquote({ tokens }) {
    const body = this.parser.parse(tokens), m = /^<p>\[!(\w+)\]\n?/.exec(body)
    return m ? `<aside class="${m[1].toLowerCase()}"><svg viewBox="0 0 24 24">${SIGNS[m[1]]}</svg><div><b>${alerts[m[1]]}</b><p>${body.slice(m[0].length)}</div></aside>` : `<blockquote>${body}</blockquote>`
  },
} })

// ---------------------------------------------------------------- the glass: panes between two edges, or rays around a point
let sd = 1; const r = () => (sd = (sd * 16807) % 2147483647) / 2147483647
function band(hue, seed, W, H) {
  sd = seed; const cols = 11, rows = 3, X = [], Y = []
  for (let j = 0; j <= rows; j++) { X.push([]); Y.push([]); for (let i = 0; i <= cols; i++) { X[j].push(i * W / cols + (i % cols ? (r() - .5) * W / cols * .75 : 0)); Y[j].push(j * H / rows + (j % rows ? (r() - .5) * H / rows * .8 : 0)) } }
  let o = ''
  for (let j = 0; j < rows; j++) for (let i = 0; i < cols; i++) {
    const h = hue + [0, 14, 30, -18][Math.floor(r() * 4)], l = 31 + r() * 19
    o += `<path d="M${X[j][i]} ${Y[j][i]}L${X[j][i + 1]} ${Y[j][i + 1]}L${X[j + 1][i + 1]} ${Y[j + 1][i + 1]}L${X[j + 1][i]} ${Y[j + 1][i]}Z" fill="hsl(${h} 66% ${l}%)"/>`
  }
  return `<svg class="glass" viewBox="0 0 ${W} ${H}" preserveAspectRatio="none"><g stroke="#0f0819" stroke-width="5" stroke-linejoin="round">${o}</g></svg>`
}
function rose(W, H) {
  sd = 41; const cx = W / 2, cy = H * .37, N = 24, rings = [0, 150, 270, 400, 560, 760, 1100], hues = [268, 284, 246, 300, 226]
  const A = rings.map(() => Array.from({ length: N }, (_, i) => (i + (r() - .5) * .55) / N * Math.PI * 2)), R = rings.map(v => Array.from({ length: N }, () => v * (.93 + r() * .14)))
  const pt = (k, i) => { const j = i % N, a = A[k][j] + (i >= N ? Math.PI * 2 : 0); return `${(cx + Math.cos(a) * R[k][j]).toFixed(1)} ${(cy + Math.sin(a) * R[k][j]).toFixed(1)}` }
  let o = ''
  for (let k = 0; k < rings.length - 1; k++) for (let i = 0; i < N; i++) {
    const gold = r() < .05, l = Math.max(9, 44 - k * 6.500 + (r() - .5) * 11)
    o += `<path d="M${pt(k, i)}L${pt(k + 1, i)}L${pt(k + 1, i + 1)}L${pt(k, i + 1)}Z" fill="hsl(${gold ? 40 : hues[Math.floor(r() * 5)]} ${gold ? 78 : 58}% ${gold ? l + 6 : l}%)"/>`
  }
  return `<svg class="rose" viewBox="0 0 ${W} ${H}" preserveAspectRatio="xMidYMid slice"><g stroke="#0c0615" stroke-width="5" stroke-linejoin="round">${o}</g></svg>`
}

// ---------------------------------------------------------------- the pages
const chapters = parts.map((p, i) => {
  const [, owl, hue] = /<!-- owl: (\w+), hue: (\d+) -->/.exec(p), [, title] = /\n## (.+)/.exec(p)
  return { n: i + 1, owl, hue: +hue, title, id: slug(title), body: p.slice(p.indexOf('-->\n') + 4).replace(/^\s*## .+\n/, '') }
})
const letter = head.paper === 'letter', size = letter ? '216mm 279mm' : '210mm 297mm'
// A portrait (web/public/avatars), or the whole owl with its wings (web/public/logo/owl-…).
const owl = n => { const f = join(root, `web/public/logo/owl-${n}.webp`); return uri(existsSync(f) ? f : join(root, `web/public/avatars/${n}-rainbow.webp`)) }, logo = n => uri(join(root, `web/public/logo/${n}.webp`))
const font = (family, file, more = '') => `@font-face{font-family:${family};src:url(${uri(module(file))});${more}}`
const css = readFileSync(join(here, 'style.css'), 'utf8')

const html = pages => `<!DOCTYPE html><html lang="${lang}"><head><meta charset="utf-8"><title>${esc(head.title)}</title><style>
${font('Outfit', '@fontsource-variable/outfit/files/outfit-latin-wght-normal.woff2', 'font-weight:100 900')}
${font('Literata', '@fontsource-variable/literata/files/literata-latin-wght-normal.woff2', 'font-weight:200 900')}
${font('Literata', '@fontsource-variable/literata/files/literata-latin-wght-italic.woff2', 'font-weight:200 900;font-style:italic')}
${font('Mono', '@fontsource-variable/jetbrains-mono/files/jetbrains-mono-latin-wght-normal.woff2', 'font-weight:100 800')}
${font('Uncial', '@fontsource/uncial-antiqua/files/uncial-antiqua-latin-400-normal.woff2')}

${css}
@page { size:${size}${letter ? '; margin-top:16mm; margin-bottom:17mm' : ''} }
@page cover { margin:0 }
${chapters.map(c => `@page c${c.n} { @bottom-left { content:"${c.title.replace(/[\\"]/g, '\\$&')}" } }\n.c-${c.n} { page:c${c.n}; --h:${c.hue} }`).join('\n')}
</style></head><body>
<section class="cover">${rose(letter ? 816 : 794, letter ? 1054 : 1122)}<div class="shade"></div>
  <img class="mark" src="${logo('rainbow-a-mark')}" alt=""><img class="word" src="${logo('rainbow-a-word')}" alt="Athenaeum">
  <h1>${esc(head.title)}</h1><p class="sub">${esc(head.subtitle)}</p><p class="for">${esc(head.for)}</p>
  <p class="foot"><span>Athenaeum Server ${version}</span><span>Synthmania &amp; Nyx</span></p></section>
<section class="front"><div class="intro">${md.parse(intro)}</div><h2 class="toc-title">${esc(head.contents)}</h2>
  <ol class="toc">${chapters.map(c => `<li style="--h:${c.hue}"><a href="#${c.id}"><img src="${owl(c.owl)}" alt=""><span class="t">${esc(c.title)}</span><span class="p">${pages?.[c.title] ?? ''}</span></a></li>`).join('')}</ol></section>
${chapters.map(c => `<section class="chapter c-${c.n}"><header>${band(c.hue, c.n * 7 + 3, 1000, 230)}<img src="${owl(c.owl)}" alt=""><div><p>${esc(head.chapter)} ${c.n}</p><h2 id="${c.id}">${esc(c.title)}</h2></div></header>${md.parse(c.body)}</section>`).join('\n')}
</body></html>`

const browser = await chromium.launch({ executablePath: process.env.CHROME || undefined })   // CHROME: another Chrome than that of playwright
async function print(pages) {
  const page = await browser.newPage()
  await page.setContent(html(pages))
  await page.addScriptTag({ path: module('mermaid/dist/mermaid.min.js') })
  await page.evaluate(async () => {
    window.mermaid.initialize({ startOnLoad: false, theme: 'base', flowchart: { nodeSpacing: 26, rankSpacing: 34 } })   // its colours are in style.css
    await Promise.all(['500 14px Outfit', '400 11px Literata', '500 11px Mono'].map(f => document.fonts.load(f)))
    await window.mermaid.run()
    await document.fonts.ready
    await Promise.all([...document.images].map(i => i.decode().catch(() => {})))
  })
  const pdf = await page.pdf({ preferCSSPageSize: true, printBackground: true, outline: true, tagged: true })
  await page.close()
  return pdf
}
// Twice: the first one says on which page each chapter begins.
const first = await getDocument({ data: new Uint8Array(await print()), verbosity: 0 }).promise
const pages = {}
for (const o of await first.getOutline() ?? []) for (const x of [o, ...o.items]) {
  const dest = typeof x.dest === 'string' ? await first.getDestination(x.dest) : x.dest
  const c = chapters.find(c => c.title.replace(/\s/g, '') === x.title.replace(/\s/g, ''))
  if (dest && c) pages[c.title] ??= await first.getPageIndex(dest[0]) + 1
}
const missing = chapters.filter(c => !pages[c.title]).map(c => c.title)
if (missing.length) console.warn(`No page number for: ${missing.join(', ')}`)
writeFileSync(to, await print(pages))
// A link to a title that is not there goes nowhere.
const ids = new Set([...html().matchAll(/ id="([^"]+)"/g)].map(m => m[1]))
for (const [, a] of html().matchAll(/href="#([^"]+)"/g)) if (!ids.has(decodeURIComponent(a))) console.warn(`No title for the link #${a}`)
for (const [, f] of text.matchAll(/\]\(([\w-]+\.md)/g)) if (!existsSync(join(root, 'docs', f))) console.warn(`No file docs/${f}`)
console.log(`${to}: ${first.numPages} pages`)
await browser.close()
