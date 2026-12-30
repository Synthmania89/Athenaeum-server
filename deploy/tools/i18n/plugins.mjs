// The words of the plugins (plugins/<name>/web/words/<language>.json): what each language lacks, what no longer serves, what is not whole.
//   node deploy/tools/i18n/plugins.mjs            all of them
//   node deploy/tools/i18n/plugins.mjs Journal    one
// A text is found when it is written in a script of the page: tr('…'), a name in a list, or a message of the server ("….").
// "|few" and "|two" after a text are the forms that Russian and Arabic have for two, three or four; Arabic says one and two without a number.
import { existsSync, readFileSync, readdirSync } from 'node:fs'
import { createRequire } from 'node:module'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
const root = join(dirname(fileURLToPath(import.meta.url)), '../../..')
const ts = createRequire(join(root, 'web/package.json'))('typescript')
const LANGUAGES = ['en', 'es', 'it', 'pt', 'de', 'ru', 'ja', 'ar']
const files = (d, end) => readdirSync(d, { withFileTypes: true }).flatMap(e => (e.isDirectory() ? (/^(bin|obj|web)$/.test(e.name) ? [] : files(join(d, e.name), end)) : e.name.endsWith(end) ? [join(d, e.name)] : []))
/** What the site itself knows: a message that both say is translated there. */
const core = Object.fromEntries([...readFileSync(join(root, 'web/src/i18n/en.ts'), 'utf8').matchAll(/^  '((?:[^'\\]|\\.)*)':/gm)].map(m => [m[1].replace(/\\(.)/g, '$1'), 1]))
const marks = s => (s.match(/\{\w+\}/g) ?? []).sort().join()

let wrong = 0
for (const folder of readdirSync(join(root, 'plugins')).filter(f => existsSync(join(root, 'plugins', f, 'web/words')) && (!process.argv[2] || f.endsWith(process.argv[2])))) {
  const d = join(root, 'plugins', folder), words = Object.fromEntries(LANGUAGES.map(l => [l, JSON.parse(readFileSync(join(d, 'web/words', `${l}.json`), 'utf8'))]))
  const asked = new Set(), written = new Set()
  const texts = n => (ts.isStringLiteralLike(n) ? [n.text] : ts.isConditionalExpression(n) ? [...texts(n.whenTrue), ...texts(n.whenFalse)] : ts.isParenthesizedExpression(n) ? texts(n.expression) : ts.isBinaryExpression(n) ? [...texts(n.left), ...texts(n.right)] : [])
  for (const f of readdirSync(join(d, 'web')).filter(f => f.endsWith('.js'))) {
    const visit = n => {
      if (ts.isStringLiteralLike(n)) written.add(n.text)
      if (ts.isCallExpression(n) && ts.isIdentifier(n.expression)) {
        if (n.expression.text === 'tr' && n.arguments[0]) texts(n.arguments[0]).forEach(t => asked.add(t))
        if (/^(many|tn)$/.test(n.expression.text) && n.arguments.length > 2) [n.arguments[1], n.arguments[2]].forEach(a => texts(a).forEach(t => asked.add(t)))
      }
      ts.forEachChild(n, visit)
    }
    visit(ts.createSourceFile(f, readFileSync(join(d, 'web', f), 'utf8'), ts.ScriptTarget.Latest, true, ts.ScriptKind.JS))
  }
  const server = files(d, '.cs').map(f => readFileSync(f, 'utf8')).join('\n').replaceAll('\\"', '"')
  const known = new Set(Object.keys(words.en)), problems = []
  for (const t of asked) if (t && !known.has(t)) problems.push(`not translated: ${t}`)
  // Some sentences are the same for every application that a plugin talks to: their name is a value there.
  const about = t => t.replace(/\b(Kapowarr|Mylar3|Suwayomi|Uchiyomi|KamiYomu|Readarr|Shelfarr)\b/, '{name}')
  // Names in lists, and what the server answers: they reach tr() by a variable. Anything French among them has to be known.
  const NAMES = /^(Français|Português|Wikipédia|Bédéthèque|Les libraires|Aé)$/
  const french = t => t.length > 1 && !NAMES.test(t) && !known.has(t) && !/^(\W|[a-z-]+$)|[<>;]|sans-serif/.test(t) && (/[éèêëàâçùûîïôœ«»]|[ldnscjm]['’][a-zà-ÿ]/i.test(t) || /\b(les|des|une|est|sont|avec|dans|pour|vous|votre|cette?|qui|sur)\b/i.test(t))
  for (const t of written) if (!asked.has(t) && french(t) && !t.split(' ').every(w => /^[a-zà-ÿ]/.test(w))) problems.push(`perhaps not translated: ${t}`)
  for (const [, t] of server.matchAll(/(?:error = |Exception\()\$?"((?:[^"\\]|\\.)*)"/g)) if (french(t) && !known.has(t.replace(/\{[^}]*\}/g, '{n}')) && ![...known].some(k => k.includes('{') === false && about(k) === t.replace('{Name}', '{name}')) && !(t in core)) problems.push(`the server says: ${t}`)
  // A message of the server with a value in it is written with an expression there: its first words are looked for.
  for (const t of known) if (!server.replaceAll('{Name}', '{name}').includes(about(t)) && !/\|(few|two)$/.test(t) && !written.has(t) && !server.includes(t) && !server.includes(t.split(/\{\w+\}/).sort((a, b) => b.length - a.length)[0])) problems.push(`no longer used: ${t}`)
  for (const l of LANGUAGES) for (const t of new Set([...known, ...Object.keys(words[l])])) {
    const plain = t.replace(/\|\w+$/, '')
    if (!(t in words[l])) { if (!/\|(few|two)$/.test(t)) problems.push(`${l} lacks: ${t}`) } else if (marks(words[l][t]) !== marks(plain) && !(l === 'ar' && marks(plain) === '{n}' && !marks(words[l][t]))) problems.push(`${l}, not the same {values}: ${t}`)
  }
  wrong += problems.length
  console.log(`${folder}: ${known.size} texts, ${problems.length} to look at`); for (const p of problems.slice(0, 40)) console.log(`  ${p}`)
}
process.exitCode = wrong ? 1 : 0
