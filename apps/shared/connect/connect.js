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
const TEXT = {
  fr: {
    label: 'Adresse de votre serveur', go: 'Ouvrir', hint: 'La même que dans votre navigateur. Exemple : 192.168.0.10:8100', known: 'Mes serveurs', near: 'Sur votre réseau',
    scanning: 'Recherche en cours…', none: 'Aucun serveur trouvé sur ce réseau.', rescan: 'Chercher de nouveau', forget: 'Oublier ce serveur', retry: 'Réessayer', other: 'Changer de serveur',
    problem: 'Le serveur ne répond pas', opening: 'Ouverture de {s}…', version: 'Application {v}, construite par Synthmania et Nyx',
    coffee: 'Offrez un café à cette chouette', thanks: 'Fait le soir, après le travail. Merci !',
    empty: 'Tapez l\'adresse de votre serveur.', invalid: 'Cette adresse n\'est pas valide.', unreachable: 'Rien ne répond à cette adresse. Vérifiez qu\'Athenaeum Server est démarré et que cet appareil est sur le bon réseau.',
    timeout: 'Le serveur met trop de temps à répondre.', tls: 'Le certificat https de cette adresse n\'est pas valide.', notathenaeum: 'Il y a bien un site à cette adresse, mais ce n\'est pas Athenaeum Server.', gone: 'Athenaeum Server est peut-être arrêté, ou cet appareil n\'est plus sur le bon réseau.',
  },
  en: {
    label: 'Address of your server', go: 'Open', hint: 'The same as in your browser. Example: 192.168.0.10:8100', known: 'My servers', near: 'On your network',
    scanning: 'Searching…', none: 'No server found on this network.', rescan: 'Search again', forget: 'Forget this server', retry: 'Try again', other: 'Change server',
    problem: 'The server does not answer', opening: 'Opening {s}…', version: 'App {v}, built by Synthmania and Nyx',
    coffee: 'Buy this owl a coffee', thanks: 'Made at night, after work. Thank you!',
    empty: 'Type the address of your server.', invalid: 'This address is not valid.', unreachable: 'Nothing answers at this address. Check that Athenaeum Server is running and that this device is on the right network.',
    timeout: 'The server takes too long to answer.', tls: 'The https certificate of this address is not valid.', notathenaeum: 'There is a site at this address, but it is not Athenaeum Server.', gone: 'Athenaeum Server may be stopped, or this device is no longer on the right network.',
  },
}
let T = (navigator.language || '').toLowerCase().startsWith('fr') ? TEXT.fr : TEXT.en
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
  if (state.lang) T = state.lang.startsWith('fr') ? TEXT.fr : TEXT.en
  document.documentElement.lang = T === TEXT.fr ? 'fr' : 'en'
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
