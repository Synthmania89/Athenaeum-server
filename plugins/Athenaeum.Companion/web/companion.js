const A = window.Athenaeum.plugin('companion'), API = 'api/plugins/companion', ID = '7e40b9d2-5c1f-4b83-9a6e-d3f8126b0c95'
/** French is the text itself; the other languages come from words/, one at a time. */
const LANGS = A.words('Athenaeum.Companion')

/** The French text is its name. */
const tr = (s, vars) => { let r = (A.lang() === 'fr' ? null : LANGS[A.lang()]?.[s]) ?? s; if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k])); return r }
const num = n => Number(n).toLocaleString(A.locale())
const many = (n, one, more) => { const kind = new Intl.PluralRules(A.locale()).select(n), few = kind === 'few' || kind === 'two' ? LANGS[A.lang()]?.[`${more}|${kind}`] ?? LANGS[A.lang()]?.[`${more}|few`] : null; return few ? few.split('{n}').join(num(n)) : tr(kind === 'one' ? one : more, { n: num(n) }) }
const weight = b => (b < 1048576 ? tr('{n} Ko', { n: num(Math.round(b / 1024)) }) : tr('{n} Mo', { n: (b / 1048576).toLocaleString(A.locale(), { maximumFractionDigits: 1 }) }))

/** What comes from a file is always text, never HTML. */
function h(what, props, ...inside) {
  const [tag, ...classes] = what.split('.'), el = document.createElement(tag || 'div')
  if (classes.length) el.className = classes.join(' ')
  if (props && (props instanceof Node || typeof props !== 'object' || Array.isArray(props))) { inside.unshift(props); props = null }
  for (const [k, v] of Object.entries(props ?? {})) {
    if (v == null || v === false) continue
    if (k === 'class') el.className += ` ${v}`
    else if (k.startsWith('on') || k === 'value' || k === 'checked' || k === 'disabled') el[k] = v
    else el.setAttribute(k, v === true ? '' : v)
  }
  el.append(...inside.flat(9).filter(x => x != null && x !== false && x !== ''))
  return el
}
const ic = name => { const s = h('span.cp-i', { 'aria-hidden': 'true' }); s.innerHTML = ICONS[name] ?? ''; return s }
const btn = (name, i, run, look = 'btn-ghost', more = {}) => h(`button.btn.${look}`, { type: 'button', onclick: run, ...more }, i && ic(i), name)
/** What the server says, in the language of the page. A number in it is a value. */
const said = text => { const n = /\d+/.exec(text ?? '')?.[0], known = tr(text); return !text ? tr('Le serveur ne répond pas.') : known !== text || !n ? known : tr(text.replace(n, '{n}'), { n }) }
const oops = e => A.toast(said(e?.message), 'error')
const doing = async f => { try { return await f() } catch (e) { oops(e); return undefined } }

const nap = ms => new Promise(r => setTimeout(r, ms))
let me = { may: false }, lastAsked = {}

/** An answer as it is written. `word` gets each piece of it. */
async function listen(path, body, word, signal) {
  const r = await fetch(`${API}/${path}${path.includes('?') ? '&' : '?'}lang=${A.lang()}`, { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body ?? {}), signal })
  if (!r.ok || !r.body) throw new Error(tr('Le serveur ne répond pas.'))
  const from = r.body.pipeThrough(new TextDecoderStream()).getReader(); let rest = ''
  for (;;) {
    const { value, done } = await from.read(); if (done) return; rest += value
    for (let i; (i = rest.indexOf('\n')) >= 0; rest = rest.slice(i + 1)) { const x = JSON.parse(rest.slice(0, i)); if (x.error) throw new Error(said(x.error)); if (x.end) return; word(x.t) }
  }
}
const waiting = () => h('span.cp-dots', { 'aria-label': tr('Je réfléchis…') }, h('i'), h('i'), h('i'))

// ------------------------------------------------------------------ the companion of a book

const TABS = [['story', 'L\'histoire', 'story'], ['people', 'Qui est qui', 'people'], ['chapters', 'Chapitres', 'chapters'], ['ask', 'Demander', 'ask']]

/** Beside the reader, beside the player, or in a window: the same everywhere. `start`: a tab to open; `quote`: words of the book that a question is about. */
function companion(el, at, { start, quote } = {}) {
  const root = h(at.where ? 'div.cp.cp-beside' : 'div.cp'), id = at.itemId, stop = new AbortController(); el.append(root); let x = null, tab = start ?? 'story', off = false, timer = 0, auto = start === 'story'
  const talk = lastAsked[id] ??= []; let story = null

  const load = async () => { if (off) return; clearTimeout(timer); const got = await doing(() => A.api.get(`${API}/books/${id}?lang=${A.lang()}`)); if (off || !got) return; const was = x; x = got; if (x.job?.running) timer = setTimeout(load, 2500); if (!was || was.todo !== x.todo || was.job?.running !== x.job?.running || x.job?.running) draw() }

  function draw() {
    if (!me.agreed) return root.replaceChildren(consent())
    if (!x.words) return root.replaceChildren(h('div.cp-empty', ic('book'), h('p', tr(at.kind === 'audio' || at.where === 'player' ? 'Ce livre audio n\'est relié à aucun texte : je n\'ai pas d\'oreilles, seulement des yeux.' : 'Je ne trouve pas de texte dans ce livre.'))))
    if (!x.begun) return root.replaceChildren(h('div.cp-empty', ic('book'), h('p', tr('Lisez les premières pages : je lis derrière vous, jamais devant.'))))
    const body = h('div.cp-body'); root.replaceChildren(h('div.cp-tabs', { role: 'tablist' }, TABS.map(([k, name, i]) => h('button', { type: 'button', role: 'tab', 'aria-selected': String(tab === k), onclick: () => { tab = k; draw() } }, ic(i), h('span', tr(name))))), body)
    // The chapters that are finished are read once; the rest waits for that, except a question.
    if (x.job?.running || x.todo > 0) body.append(reading()); else if (x.job?.error) body.append(h('p.cp-bad', said(x.job.error)))
    if (tab === 'story') { if (!x.todo) body.append(tell()) } else if (tab === 'people') people(body); else if (tab === 'chapters') chapters(body); else body.append(asking())
  }

  const consent = () => h('div.cp-ask', ic('cloud'), h('h3', tr('Avant de commencer')), h('p', tr('Pour vous répondre, les pages que vous avez lues sont envoyées à {host}. Ni votre nom, ni vos notes, ni vos autres livres.', { host: me.host })), h('p.cp-dim', tr('Rien de ce que vous demandez n\'est gardé ici.')), btn(tr('D\'accord'), 'check', () => void doing(async () => { await A.api.post(`${API}/agree`); me.agreed = true; draw() }), 'btn-primary'))

  const reading = () => {
    const j = x.job
    if (j?.running) return h('div.cp-read', h('div.cp-bar', h('i', { style: `width:${j.all ? (j.done / j.all) * 100 : 4}%` })), h('p', j.all ? tr('Je lis : {n} chapitres sur {all}', { n: num(j.done), all: num(j.all) }) : tr('J\'ouvre le livre…')), btn(tr('Arrêter'), 'stop', () => void doing(async () => { await A.api.del(`${API}/books/${id}/read`); await nap(600); await load() })))
    return h('div.cp-read', j?.error && h('p.cp-bad', said(j.error)), h('p', many(x.todo, 'Il me reste {n} chapitre à lire, que vous avez déjà fini. Rien après votre page.', 'Il me reste {n} chapitres à lire, que vous avez déjà finis. Rien après votre page.')), h('div.cp-foot', x.cost > 0 && h('small', tr('Environ {p}', { p: price(x.cost, x.money) })), btn(tr('Lire jusqu\'ici'), 'play', () => void doing(async () => { await A.api.post(`${API}/books/${id}/read?lang=${A.lang()}`); story = null; auto = tab === 'story'; await nap(300); await load() }), 'btn-primary')))
  }

  const tell = () => {
    const box = h('div.cp-story'); if (story) { box.append(h('p', story), h('div.cp-foot', btn(tr('Raconter encore'), 'refresh', () => { story = null; auto = true; draw() }))); return box }
    const go = async () => { auto = false; const p = h('p', waiting()); box.replaceChildren(p); let all = ''; try { await listen(`books/${id}/story`, null, w => { if (!all) p.textContent = ''; all += w; p.textContent = all }, stop.signal); story = all; if (!off && tab === 'story') draw() } catch (e) { if (!off) box.replaceChildren(h('p.cp-bad', e.message), btn(tr('Réessayer'), 'refresh', () => void go())) } }
    if (auto) void go(); else box.append(h('p.cp-dim', x.chapter ? tr('L\'histoire jusqu\'à votre page, dans « {c} ».', { c: x.chapter }) : tr('L\'histoire jusqu\'à votre page.')), btn(tr('Où en étions-nous ?'), 'story', () => void go(), 'btn-primary'))
    return box
  }

  const people = body => {
    if (!x.people.length) { if (!x.todo) body.append(h('p.cp-dim', tr('Personne pour l\'instant. Je les note quand un chapitre est fini.'))); return }
    const list = h('div.cp-people'), find = h('input.input', { type: 'search', placeholder: tr('Un nom…'), 'aria-label': tr('Un nom…'), oninput: () => fill(find.value.trim().toLowerCase()) })
    const fill = q => list.replaceChildren(...x.people.filter(p => !q || p.name.toLowerCase().includes(q)).map(p => h('details', h('summary', h('span.cp-face', { style: `--h:${[...p.name].reduce((a, c) => (a * 31 + c.codePointAt(0)) % 360, 7)}` }, [...p.name][0]), h('span', h('b', p.name), h('small', p.says[0].text))), h('ol', p.says.slice(1).map(s => h('li', h('small', s.title ?? tr('Partie {n}', { n: s.n })), s.text)), p.says.length === 1 && h('li.cp-dim', tr('C\'est tout ce que le livre en a dit.'))))))
    if (x.people.length > 8) body.append(find); fill(''); body.append(list)
  }
  const chapters = body => body.append(x.chapters.length ? h('div.cp-chapters', x.chapters.map(c => h('details', { open: c.n === x.chapters[x.chapters.length - 1].n }, h('summary', c.title ?? tr('Partie {n}', { n: c.n })), h('p', c.summary)))) : x.todo ? '' : h('p.cp-dim', tr('Pas encore de chapitre fini.')))

  const asking = () => {
    const list = h('div.cp-talk'), field = h('textarea.input', { rows: 2, maxlength: 1000, placeholder: tr(quote ? 'Que voulez-vous savoir de ces mots ?' : 'Qui est ce vieil homme ? Que veut dire ce mot ?') }), go = h('button.btn.btn-primary', { type: 'submit', 'aria-label': tr('Demander') }, ic('send'))
    const line = m => h('div.cp-line', { 'data-who': m.role }, m.quote && h('q', m.quote), h('p', m.text)); list.append(...talk.map(line)); if (!talk.length) list.append(h('p.cp-dim', tr('Je réponds avec ce que vous avez lu. La fin reste au livre.')))
    const said = quote && h('div.cp-quote', h('q', quote), h('button', { type: 'button', 'aria-label': tr('Retirer'), onclick: () => { quote = null; draw() } }, ic('x')))
    const send = async e => {
      e?.preventDefault(); const q = field.value.trim(); if (!q || go.disabled) return; go.disabled = true; field.value = ''; if (!talk.length) list.replaceChildren(); const mine = { role: 'user', text: q, quote }, before = talk.map(({ role, text }) => ({ role, text })), with0 = quote; quote = null; said?.remove?.()
      const p = h('p', waiting()), bubble = h('div.cp-line', { 'data-who': 'assistant' }, p); list.append(line(mine), bubble); bubble.scrollIntoView({ block: 'nearest', behavior: 'smooth' }); let all = ''
      try { await listen(`books/${id}/ask`, { q, quote: with0, before }, w => { if (!all) p.textContent = ''; all += w; p.textContent = all }, stop.signal); talk.push(mine, { role: 'assistant', text: all }); if (talk.length > 20) talk.splice(0, 2) } catch (err) { if (!off) { p.replaceChildren(h('span.cp-bad', err.message)); field.value ||= q } }
      go.disabled = false; field.focus()
    }
    field.addEventListener('keydown', e => { if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) void send(e) }); setTimeout(() => { if (matchMedia('(hover: hover)').matches) field.focus() })
    return h('div.cp-chat', list, h('form', { onsubmit: e => void send(e) }, said, h('div', field, go)))
  }

  root.append(h('div.cp-empty', waiting())); if (!me.agreed) draw(); void load()
  return () => { off = true; clearTimeout(timer); stop.abort() }
}
const price = (v, money) => `${v < .01 ? tr('moins de {p}', { p: (.01).toLocaleString(A.locale()) }) : v.toLocaleString(A.locale(), { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${money}`
const open = (at, more) => A.ui.dialog({ title: tr('Compagnon'), wide: true, render: el => companion(el, at, more) })

// ------------------------------------------------------------------ for the administrator

const KINDS = {
  '': ['x', 'Éteint', 'Personne n\'a de compagnon.'],
  ollama: ['home', 'Ollama', 'Sur un ordinateur de la maison. Gratuit, et rien n\'en sort.', 'http://192.168.1.10:11434'],
  openai: ['server', 'Compatible OpenAI', 'OpenAI, Mistral, Groq, OpenRouter, LM Studio, llama.cpp… avec leur adresse et votre clé.', 'https://api.openai.com/v1'],
  anthropic: ['cloud', 'Anthropic', 'Avec votre clé.', 'https://api.anthropic.com'],
}
async function setup(el) {
  const root = h('div.cp-setup'); el.append(root); const s = await doing(() => A.api.get(`${API}/setup/`)); if (!s) return; let kind = s.kind
  const form = h('form.surface', { onsubmit: e => { e.preventDefault(); void save() } }), field = (name, input, help) => h('label', h('span.label', tr(name)), input, help && h('small', tr(help)))
  const url = h('input.input', { type: 'url', value: s.url }), key = h('input.input', { type: 'password', autocomplete: 'off', placeholder: s.key ? '••••••••••' : '' }), names = h('datalist', { id: 'cp-models' }), model = h('input.input', { list: 'cp-models', value: s.model }), numb = (v, step = 'any') => h('input.input', { type: 'number', min: 0, step, value: v })
  const room = numb(s.room, 1), cin = numb(s.in), cout = numb(s.out), money = h('input.input', { value: s.money, maxlength: 4 }), limit = numb(s.limit), day = numb(s.perDay, 1), every = h('input', { type: 'checkbox', checked: s.everyone }), said = h('p.cp-said')
  const all = () => ({ kind, url: url.value.trim(), model: model.value.trim(), key: key.value.trim() || null, room: +room.value || 16000, in: +cin.value || 0, out: +cout.value || 0, money: money.value.trim(), limit: +limit.value || 0, perDay: +day.value || 0, everyone: every.checked })
  const look = async () => { const m = await doing(() => A.api.post(`${API}/setup/models`, all())); if (!m) return; names.replaceChildren(...m.map(n => h('option', { value: n }))); A.toast(many(m.length, '{n} modèle trouvé', '{n} modèles trouvés'), 'ok'); if (!model.value && m.length === 1) model.value = m[0]; model.focus() }
  const save = async () => { if (await doing(async () => { await A.api.put(`${API}/setup/`, all()); return true })) { A.toast(tr('Enregistré.'), 'ok'); key.value = ''; await refresh(); if (kind && model.value) { said.replaceChildren(waiting()); let t = ''; try { await listen('setup/try', null, w => { t += w; said.textContent = t }) } catch (e) { said.replaceChildren(h('span.cp-bad', e.message)) } } } }
  const away = () => kind === 'anthropic' || (kind === 'openai' && !/^https?:\/\/(localhost|127\.|10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.|[^./]+(:|\/|$)|[^/]*\.(local|lan)(:|\/|$))/i.test(url.value))
  function draw() {
    form.replaceChildren(h('div.cp-kinds', { role: 'radiogroup' }, Object.entries(KINDS).map(([k, [i, name, text]]) => h('button', { type: 'button', role: 'radio', 'aria-checked': String(k === kind), onclick: () => { kind = k; url.value = k === s.kind ? s.url : k === 'ollama' ? '' : KINDS[k][3] ?? ''; model.value = k === s.kind ? s.model : ''; url.placeholder = KINDS[k][3] ?? ''; draw() } }, ic(i), h('b', tr(name)), h('small', tr(text))))))
    if (kind) form.append(...[h('div.cp-two', field('Son adresse', url, kind === 'ollama' ? 'L\'ordinateur où Ollama tourne, et son port : 11434.' : null), kind !== 'ollama' && field('Votre clé', key, s.key ? 'Elle est gardée sur le serveur. Vide : la même.' : 'Elle reste sur le serveur.')),
      h('div.cp-two', h('div', field('Le modèle', model), names, btn(tr('Voir ceux qui sont là'), 'search', () => void look())), field('Ce qu\'il lit d\'un coup, en jetons', room, 'Plus il en prend, mieux il répond. 8 000 suffisent.')),
      away() && h('div.cp-four', field('Un million de jetons lus', cin), field('Un million écrits', cout), field('Monnaie', money), field('Au plus par mois', limit)), away() && h('p.cp-dim', tr('Les prix sont sur la page du service. Sans eux, la limite ne peut pas compter, et le Compagnon attend.')),
      h('div.cp-two', field('Questions par personne et par jour', day, '0 : autant qu\'on veut.'), h('label.cp-check', every, tr('Tout le monde, pas seulement les administrateurs')))].filter(Boolean))
    form.append(h('div.cp-foot', said, h('button.btn.btn-primary', { type: 'submit' }, tr(kind ? 'Enregistrer et essayer' : 'Enregistrer'))))
  }
  url.addEventListener('change', draw); draw()
  const month = m => new Date(`${m}-15`).toLocaleDateString(A.locale(), { month: 'short', year: '2-digit' }), chart = h('div')
  root.append(h('header', h('h1.page-title', tr('Compagnon')), h('p.cp-dim', tr('Quelqu\'un qui a lu le livre avec chacun, jusqu\'à sa page. Il apparaît dans le lecteur, dans la barre d\'écoute et sur la page d\'un livre commencé.'))), form,
    s.months.length > 0 ? h('section.surface', h('h2', tr('Ce mois-ci')), h('div.cp-facts', !s.home && h('span', h('b', price(s.spent, s.money)), h('small', s.limit ? tr('sur {n}', { n: `${num(s.limit)} ${s.money}` }) : tr('dépensé'))), h('span', h('b', num(s.months.at(-1).calls)), h('small', tr('demandes'))), h('span', h('b', num(s.months.at(-1).in + s.months.at(-1).out)), h('small', tr('jetons')))), s.months.length > 1 && chart) : '',
    s.books > 0 ? h('section.surface.cp-keep', h('span', h('b', many(s.books, '{n} livre lu', '{n} livres lus')), h('small', tr('{w} de notes, gardées pour ne pas relire deux fois.', { w: weight(s.bytes) }))), btn(tr('Tout oublier'), 'trash', async () => { if (await A.ui.confirm({ title: tr('Tout oublier'), text: tr('Ses notes sur les livres sont effacées. Il les relira quand on le lui demandera.'), yes: tr('Tout oublier'), danger: true })) { await doing(() => A.api.del(`${API}/setup/notes`)); root.remove(); void setup(el) } })) : '')
  if (s.months.length > 1) A.charts?.columns?.(chart, { label: tr('Jetons par mois'), data: s.months.map(m => ({ label: month(m.name), value: m.in + m.out })) })
}

// ------------------------------------------------------------------ where it stands in the interface

const TEXT = ['epub', 'pdf', 'audio'], drawn = k => ['comic', 'manga', 'podcast'].includes(String(k).toLowerCase())
/** The book of a page that somebody has begun and not finished. */
const begun = d => { const c = d.type === 'item' ? d.card : d.items?.length === 1 ? d.items[0] : null; return c && TEXT.includes(String(c.format).toLowerCase()) && !drawn(d.kind) && c.progress && (c.progress.percent > 0 || c.progress.position > 0) ? c : null }
function register() {
  A.pages.register('setup', { title: tr('Compagnon'), icon: ICONS.companion, menu: false, configures: ID, render: el => { void setup(el) } })
  const on = me.may
  A.beside?.register('companion', at => (on && !drawn(at.kind) ? { label: tr('Compagnon'), icon: ICONS.companion, render: (el, at) => companion(el, at) } : null))
  A.details.registerActions('companion', d => { const c = on && begun(d); return c ? [{ label: tr('Où en étions-nous ?'), icon: ICONS.companion, run: () => open({ itemId: c.id, kind: String(c.format).toLowerCase() }, { start: 'story' }) }] : [] })
  A.reader.registerSelection?.('companion', s => (on ? [{ label: tr('Demander'), icon: ICONS.ask, run: () => { const quote = s.text.slice(0, 1500); s.close(); open({ itemId: s.itemId }, { start: 'ask', quote }) } }] : null))
}
const refresh = async () => { try { me = await A.api.get(`${API}/`) } catch { me = { may: false } } register() }
register(); window.addEventListener('ath:lang', register); void refresh()
