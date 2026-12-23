/*
 * First page of the apps: choose the server. The same files on Windows, Linux and Android; only the way to talk to
 * the app differs (host()). The app answers:
 *   state            { servers: [{url, name}], version, lang, problem: {url, code} | null, opening: url | null }
 *   check {address}  { url, name, version }   or an error with a code
 *   scan             [{ url, name, version }] servers on the local network
 *   open  {url,name} goes to the server and remembers it
 *   forget {url}
 */
'use strict'
/** The words for a language of the system ("de-CH", "pt_BR.UTF-8"), else English. */
const language = tag => { const l = (tag || '').toLowerCase().slice(0, 2); return TEXT[l] ? l : 'en' }
let T = TEXT[language(navigator.language)]
const $ = id => document.getElementById(id)

// ------------------------------------------------------------------ talking to the app

const host = (() => {
  if (window.__TAURI_INTERNALS__) return (method, args = {}) => window.__TAURI_INTERNALS__.invoke('host', { method, args })
  const waiting = new Map()
  let next = 1
  if (window.AthNative) window.AthNative.onmessage = e => {
    const m = JSON.parse(e.data), w = waiting.get(m.id)
    if (!w) return
    waiting.delete(m.id)
    if (m.error) w[1](m.error); else w[0](m.result)
  }
  return (method, args = {}) => new Promise((ok, no) => {
    if (!window.AthNative) { no('unreachable'); return }
    waiting.set(next, [ok, no])
    window.AthNative.postMessage(JSON.stringify({ id: next++, method, args }))
  })
})()
const codeOf = e => (typeof e === 'string' ? e : e?.code || e?.message || 'unreachable')

// ------------------------------------------------------------------ page

function busy(on) { document.body.classList.toggle('busy', on); $('go').disabled = on; $('address').readOnly = on }
function error(code) { $('error').hidden = !code; $('error').textContent = code ? T[code] || T.unreachable : ''; $('hint').hidden = !!code }

async function go(address) {
  error(null)
  if (!address.trim()) { error('empty'); $('address').focus(); return }
  busy(true)
  try {
    const s = await host('check', { address: address.trim() })
    await host('open', { url: s.url, name: s.name })
  } catch (e) { busy(false); error(codeOf(e)) }
}

function row(s, forget) {
  const li = document.createElement('li'), b = document.createElement('button'), name = document.createElement('b'), url = document.createElement('span')
  b.type = 'button'; b.className = 'server'
  name.textContent = s.name || 'Athenaeum'; url.textContent = s.url.replace(/^https?:\/\//, '').replace(/\/$/, '')
  b.append(name, url); b.onclick = () => { $('address').value = s.url; void go(s.url) }
  li.append(b)
  if (forget) {
    const x = document.createElement('button')
    x.type = 'button'; x.className = 'forget'; x.textContent = '×'; x.title = T.forget; x.setAttribute('aria-label', `${T.forget} : ${s.name || s.url}`)
    x.onclick = async () => { await host('forget', { url: s.url }); li.remove(); $('known').hidden = !$('known-list').children.length }
    li.append(x)
  }
  return li
}

let known = []
async function scan() {
  $('rescan').hidden = true; $('near-list').replaceChildren(); $('near-status').hidden = false; $('near-status').textContent = T.scanning
  let found = []
  try { found = await host('scan') } catch { /* no network */ }
  $('near-list').replaceChildren(...found.map(s => row(s)))
  $('near-status').hidden = found.length > 0; $('near-status').textContent = T.none
  $('rescan').hidden = false
}

function choose() {
  $('problem').hidden = true; $('choose').hidden = false
  $('known-list').replaceChildren(...known.map(s => row(s, true))); $('known').hidden = !known.length
  void scan()
}

async function start() {
  let state = { servers: [], version: '', problem: null }
  try { state = await host('state') } catch { /* opened outside an app */ }
  const lang = language(state.lang || navigator.language)
  T = TEXT[lang]
  document.documentElement.lang = lang
  document.documentElement.dir = lang === 'ar' ? 'rtl' : 'ltr'
  for (const [id, key] of [['address-label', 'label'], ['go', 'go'], ['hint', 'hint'], ['known-title', 'known'], ['near-title', 'near'], ['rescan', 'rescan'], ['retry', 'retry'], ['other', 'other'], ['coffee-title', 'coffee'], ['coffee-text', 'thanks']]) $(id).textContent = T[key]
  $('version').textContent = state.version ? T.version.replace('{v}', state.version) : ''
  known = state.servers || []
  $('form').onsubmit = e => { e.preventDefault(); void go($('address').value) }
  $('rescan').onclick = () => void scan()
  $('other').onclick = choose
  if (state.opening) void usual(state.opening)
  else if (state.problem) trouble(state.problem.url, state.problem.code)
  else choose()
}

const short = url => url.replace(/^https?:\/\//, '').replace(/\/$/, '')

/** The server of last time: opened by itself; when it does not answer, say so and offer to try again in one tap. */
async function usual(url) {
  $('choose').hidden = true; $('problem').hidden = true
  $('status').hidden = false; $('status').textContent = T.opening.replace('{s}', short(url))
  document.body.classList.add('busy')
  try { const s = await host('check', { address: url }); await host('open', { url: s.url, name: s.name }) }
  catch (e) { document.body.classList.remove('busy'); trouble(url, codeOf(e)) }
}
function trouble(url, code) {
  $('status').hidden = true; $('choose').hidden = true; $('problem').hidden = false
  $('problem-title').textContent = T.problem
  $('problem-text').textContent = `${short(url)}. ${T[code === 'unreachable' ? 'gone' : code] || T.gone}`
  $('retry').onclick = () => void usual(url)
}
void start()
