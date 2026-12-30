// Every text of the interface, with where it is used. French is the language of the source.
//   node deploy/tools/i18n/collect.mjs            what is not in the English table, and what no longer serves
//   node deploy/tools/i18n/collect.mjs --json     all of it
import { readFileSync, readdirSync, statSync } from 'node:fs'
import { createRequire } from 'node:module'
import { dirname, join, relative } from 'node:path'
import { fileURLToPath } from 'node:url'
const root = join(dirname(fileURLToPath(import.meta.url)), '../../..')
const ts = createRequire(join(root, 'web/package.json'))('typescript')
const walk = d => readdirSync(d).flatMap(n => { const p = join(d, n); return statSync(p).isDirectory() ? (/^(bin|obj|node_modules|i18n|Migrations)$/.test(n) ? [] : walk(p)) : [p] })

export function table(file) {
  const out = {}
  const src = ts.createSourceFile(file, readFileSync(file, 'utf8'), ts.ScriptTarget.Latest, true)
  const visit = n => { if (ts.isPropertyAssignment(n) && (ts.isStringLiteral(n.name) || ts.isIdentifier(n.name)) && ts.isStringLiteralLike(n.initializer)) out[n.name.text] = n.initializer.text; ts.forEachChild(n, visit) }
  visit(src)
  return out
}

const used = new Map(), other = new Map()
const add = (map, s, where) => { if ((map === used ? /\p{L}/u : /\p{L}{2}/u).test(s)) map.set(s, map.get(s) ?? where) }
for (const f of walk(join(root, 'web/src')).filter(f => /\.tsx?$/.test(f))) {
  const src = ts.createSourceFile(f, readFileSync(f, 'utf8'), ts.ScriptTarget.Latest, true, f.endsWith('x') ? ts.ScriptKind.TSX : ts.ScriptKind.TS)
  const where = relative(join(root, 'web/src'), f)
  const visit = n => {
    if (ts.isCallExpression(n) && ts.isIdentifier(n.expression) && (n.expression.text === 't' || n.expression.text === 'tn')) {
      const lits = a => ts.isStringLiteralLike(a) ? add(used, a.text, where) : ts.isConditionalExpression(a) ? (lits(a.whenTrue), lits(a.whenFalse)) : ts.isParenthesizedExpression(a) ? lits(a.expression) : ts.isBinaryExpression(a) ? (lits(a.left), lits(a.right)) : null
      n.arguments.slice(0, n.expression.text === 'tn' ? 2 : 1).forEach(lits)
    }
    if (ts.isStringLiteralLike(n) || ts.isJsxText(n)) add(other, n.text.trim(), where)
    ts.forEachChild(n, visit)
  }
  visit(src)
}
for (const f of [...walk(join(root, 'src/AthenaeumServer')), ...walk(join(root, 'plugins'))].filter(f => f.endsWith('.cs')))
  for (const m of readFileSync(f, 'utf8').matchAll(/"((?:[^"\\\n]|\\.)*)"/g)) add(other, m[1].replace(/\\(["\\])/g, '$1').replace(/\\u([0-9a-f]{4})/gi, (_, h) => String.fromCharCode(parseInt(h, 16))), relative(root, f))

const en = table(join(root, 'web/src/i18n/en.ts'))
const all = new Map(used)
for (const k of Object.keys(en)) if (other.has(k)) all.set(k, all.get(k) ?? other.get(k))
if (process.argv.includes('--json')) console.log(JSON.stringify([...all].map(([fr, where]) => ({ fr, en: en[fr] ?? null, where })), null, 1))
else {
  const missing = [...all].filter(([k]) => !(k in en)), dead = Object.keys(en).filter(k => !all.has(k) && !k.includes('{x}'))
  console.log(`${all.size} texts, ${missing.length} not in English:`); for (const [k, w] of missing) console.log(`  ${w}\t${k}`)
  console.log(`${dead.length} no longer used:`); for (const k of dead) console.log(`  ${k}`)
  const french = [...other].filter(([k]) => !all.has(k) && (/[àâçéèêëîïôûùœ]/i.test(k) || /\b(le|la|les|un|une|des|du|pour|avec|sur|est|vous|votre|sans|dans)\b/.test(k)) && /\s/.test(k))
  console.log(`${french.length} that look French and are not translated:`); for (const [k, w] of french) console.log(`  ${w}\t${k.slice(0, 160)}`)
}
