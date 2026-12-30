// ================================================================== subscriptions, catalogues, and the applications for comics and manga (administrators)

/** Fills an element the way h() does: nothing for what is false, and lists laid flat. */
const fill = (el, ...children) => { el.replaceChildren(); for (const c of children.flat(9)) if (c != null && c !== false) el.append(c) }
const field = (label, input, hint) => h('label', { class: 'rq-field' }, h('span', { class: 'label' }, label), input, hint && h('span', { class: 'rq-detail' }, hint))
const text = (value, more) => h('input', { class: 'input', type: 'text', value: value ?? '', autocomplete: 'off', spellcheck: false, ...more })
const pick = (options, value, change) => {
  const el = h('select', { class: 'input', onchange: ev => change?.(ev.currentTarget.value) }, options.map(([v, label]) => h('option', { value: String(v) }, label)))
  el.value = String(value)
  return el
}
/** A window with a form: `save` does the work, and it closes when that went well. */
function formDialog(title, yes, fields, save) {
  A.ui.dialog({
    title, render: el => { el.append(h('div', { class: 'rq-fields' }, fields)); setTimeout(() => el.querySelector('input,select')?.focus(), 60) },
    foot: (el, close) => { el.append(h('button', { class: 'btn btn-primary', onclick: busy(async () => { await save(); close() }) }, yes)) },
  })
}

// ------------------------------------------------------------------ connections

function whoLooks(kind, label, c, names, reload) {
  const able = c.known.filter(a => a.type === kind && a.link).map(a => a.id)
  if (kind === 'comicbook' && c.hasShelfarr) able.push('shelfarr')
  if (able.length < 2 && !c.use[kind]) return h('p', {}, `${label} : ${names[c.types[kind]] || tr('personne')}`)
  return h('label', { class: 'rq-who' }, `${label} : `, pick([...able.map(a => [a, names[a]]), ['none', tr('personne')]], c.types[kind] || 'none', v => A.api.put(`${API}/use`, { type: kind, service: v }).then(reload, fail)))
}

function freeBox(c, reload) {
  const box = h('input', { type: 'checkbox', checked: c.free, onchange: ev => { const on = ev.currentTarget.checked; A.api.put(`${API}/use`, { free: on }).then(reload, fail) } })
  return h('section', { class: 'surface rq-box' }, h('div', { class: 'rq-box-head' }, h('h3', {}, tr('Livres libres de droits')), h('label', { class: 'rq-switch' }, box, tr('Chercher aussi là'))),
    h('p', {}, tr('Project Gutenberg pour les livres, LibriVox pour les livres audio. Ils sont gratuits, et arrivent tout de suite dans la bibliothèque.')),
    h('p', { class: 'rq-detail' }, tr('Libres de droits aux États-Unis : ailleurs, la durée peut être plus longue. À vous de vérifier.')))
}

const HELP = {
  kapowarr: 'Dans Kapowarr : Settings › General › API Key.', mylar: 'Dans Mylar3 : Settings › Web Interface › Enable API, puis Generate.', suwayomi: 'Laissez le nom vide si Suwayomi n\'en demande pas.',
  uchiyomi: 'Dans Uchiyomi : Profile › Connections › API tokens, avec le droit « write ».', kamiyomu: 'Laissez le nom vide si KamiYomu n\'en demande pas.',
}
function appsBox(c, reload) {
  const edit = a => {
    const url = text(a.link?.url, { placeholder: a.example, inputMode: 'url' }), key = text('', { type: 'password', placeholder: a.link?.secret ? tr('inchangée') : '' })
    const user = text(a.link?.user), password = text('', { type: 'password', autocomplete: 'new-password', placeholder: a.link?.secret ? tr('inchangé') : '' }), option = text(a.link?.option, { placeholder: a.id === 'suwayomi' ? 'fr, en' : '' })
    formDialog(tr('Relier {name}', { name: a.name }), tr('Relier'), [field(tr('Adresse'), url),
      a.auth === 'key' ? field(tr('Clé'), key, tr(HELP[a.id])) : [field(tr('Nom'), user, tr(HELP[a.id])), field(tr('Mot de passe'), password)],
      a.id === 'kapowarr' && field(tr('Dossier racine'), option, tr('Vide : le premier.')), a.id === 'suwayomi' && field(tr('Langues'), option, tr('Exemple : fr, en. Vide : toutes.'))],
    async () => { await A.api.put(`${API}/apps/${a.id}`, { url: url.value, key: key.value, user: user.value, password: password.value, option: option.value }); A.toast(tr('{name} est relié.', { name: a.name }), 'ok'); await reload() })
  }
  const remove = async a => {
    if (!await A.ui.confirm({ title: tr('Retirer {name} ?', { name: a.name }), text: tr('Les demandes en cours ne seront plus suivies.'), yes: tr('Retirer'), danger: true })) return
    await A.api.del(`${API}/apps/${a.id}`); await reload()
  }
  return h('section', { class: 'surface rq-box' }, h('h3', {}, tr('Applications pour les BD et les mangas')),
    h('p', {}, tr('Si vous avez déjà l\'une d\'elles, on demande une série ici, et elle s\'en occupe avec les sources que vous y avez mises. Ce plugin n\'en contient aucune. Son dossier doit être celui d\'une bibliothèque.')),
    h('ul', { class: 'rq-apps' }, c.known.map(a => h('li', {}, h('span', { class: 'rq-app' }, h('strong', {}, a.name), h('span', { class: 'rq-detail' }, a.link ? a.link.url : tr(a.type === 'manga' ? 'Manga' : 'BD'))),
      h('span', { class: 'rq-buttons' }, h('a', { class: 'btn btn-ghost rq-small', href: a.site, target: '_blank', rel: 'noopener noreferrer' }, tr('Site')),
        h('button', { class: `btn ${a.link ? 'btn-ghost' : 'btn-primary'} rq-small`, svg: a.link ? 'pencil' : 'plug', onclick: () => edit(a) }, tr(a.link ? 'Modifier' : 'Relier')),
        a.link && h('button', { class: 'btn btn-ghost btn-icon rq-small', svg: 'trash-2', title: tr('Retirer'), 'aria-label': tr('Retirer {name} ?', { name: a.name }), onclick: busy(() => remove(a)) }))))))
}

// ------------------------------------------------------------------ subscriptions

let feedTimer
const ago = d => {
  const s = (new Date(/Z$/.test(d) ? d : `${d}Z`) - Date.now()) / 1000, f = new Intl.RelativeTimeFormat(A.lang(), { numeric: 'auto' })
  return Math.abs(s) < 3600 ? f.format(Math.round(s / 60), 'minute') : Math.abs(s) < 86400 ? f.format(Math.round(s / 3600), 'hour') : f.format(Math.round(s / 86400), 'day')
}
const COMICS = ['comic', 'manga']
const EVERY = () => [[1, tr('toutes les heures')], ...[3, 6, 12].map(n => [n, tr('toutes les {n} heures', { n })]), [24, tr('chaque jour')], [168, tr('chaque semaine')]]

function feedsTab(f, alive, reload) {
  clearTimeout(feedTimer)
  if (f.feeds.some(s => s.busy || s.on && !s.checkedAt)) feedTimer = setTimeout(() => { if (alive()) reload() }, 4000)
  const root = h('div', { class: 'rq-connect' })
  const libraryName = id => f.libraries.find(l => l.id === id)?.name ?? '?'
  /** The libraries that can hold it, those of its kind first. */
  const libraries = kind => { const fits = l => kind === 'comic' ? COMICS.includes(l.kind) : kind === 'book' ? l.kind === 'book' : true; return [...f.libraries.filter(fits), ...f.libraries.filter(l => !fits(l))].map(l => [l.id, l.name]) }

  const follow = (x, was) => {
    const title = text(was?.title ?? x.title), into = pick(libraries(x.type), was?.libraryId ?? libraries(x.type)[0]?.[0]), hours = pick(EVERY(), was?.hours ?? (x.type === 'comic' ? 12 : 24))
    const first = pick([[0, tr('seulement les prochains')], [1, tr('le dernier')], ...[3, 10, 30].map(n => [n, tr('les {n} derniers', { n })]), [-1, tr('tout ce qu\'il y a')]], x.kind === 'pepper' ? -1 : 3)
    const words = text(was?.words), langs = Object.fromEntries(['fr', 'en', 'es', 'it', 'pt', 'de', 'ru', 'ja', 'ar'].map(l => [l, new Intl.DisplayNames([A.lang()], { type: 'language' }).of(l)]))
    const lang = pick(Object.entries(langs), was?.lang ?? (langs[A.lang()] ? A.lang() : 'en'))
    formDialog(was ? was.title : tr('Suivre « {t} »', { t: x.title }), tr(was ? 'Enregistrer' : 'Suivre'), [field(tr('Titre'), title), field(tr('Bibliothèque'), into), x.kind === 'pepper' && !was && field(tr('Langue'), lang), field(tr('Vérifier'), hours),
      !was && field(tr('Pour commencer, prendre'), first), x.kind !== 'pepper' && field(tr('Seulement les titres avec ces mots'), words, tr('Séparés par des virgules. Vide : tous.'))],
    async () => {
      const body = { title: title.value, libraryId: Number(into.value), hours: Number(hours.value), words: words.value }
      if (was) await A.api.put(`${API}/feeds/${was.id}`, body)
      else { await A.api.post(`${API}/feeds`, { ...body, url: x.url, kind: x.kind, lang: lang.value, first: Number(first.value), user: x.user, password: x.password }); A.toast(tr('Vous suivez « {t} ».', { t: title.value }), 'ok') }
      reload()
    })
  }

  // ---------------- a catalogue, page by page
  async function browse(at, back = []) {
    clearTimeout(feedTimer)
    root.replaceChildren(spinner(''))
    const home = at.home ?? at.url
    let p
    try { p = await A.api.post(`${API}/feeds/open`, { url: at.url, home, kind: at.kind, user: at.user, password: at.password }) }
    catch (e) { if (alive()) { fail(e); if (back.length) void browse(back.at(-1), back.slice(0, -1)); else main() } return }
    if (!alive()) return
    const to = url => browse({ ...at, home, url }, [...back, at])
    const kind = p.pictures > p.files ? 'comic' : at.type
    const into = pick(libraries(kind), libraries(kind)[0]?.[0]), find = text('', { type: 'search', placeholder: tr('Chercher dans ce catalogue'), 'aria-label': tr('Chercher dans ce catalogue') })
    const take = (e, b) => busy(async () => { await A.api.post(`${API}/feeds/take`, { id: e.id, libraryId: Number(into.value) }); b.replaceWith(chip('downloading', null, tr('En route'))) })
    fill(root,
      h('div', { class: 'rq-bar' }, h('button', { class: 'btn btn-ghost rq-small', svg: 'arrow-left', onclick: () => back.length ? browse(back.at(-1), back.slice(0, -1)) : main() }, tr('Retour')),
        p.entries.length > 0 && !p.next?.includes('query=') && h('button', { class: 'btn btn-primary rq-small', svg: 'rss', onclick: () => follow({ ...at, title: p.title, type: kind }) }, tr('Suivre cette liste'))),
      h('h2', { class: 'rq-h2 rq-flat' }, p.title),
      p.search && h('form', { class: 'rq-form', onsubmit: ev => { ev.preventDefault(); if (find.value.trim()) void to(p.search.replace('{searchTerms}', encodeURIComponent(find.value.trim()))) } }, find, h('button', { class: 'btn btn-primary', svg: 'search', type: 'submit' }, h('span', { class: 'rq-wide' }, tr('Chercher')))),
      p.shelves.length > 0 && h('div', { class: 'rq-shelves' }, p.shelves.map(s => h('button', { class: 'surface rq-shelf', onclick: () => to(s.url) }, h('span', { class: 'rq-text' }, h('strong', {}, s.title), s.summary && s.summary !== s.title && h('span', { class: 'rq-detail' }, s.summary)), h('span', { svg: 'chevron-right' })))),
      p.entries.some(e => e.take) && h('label', { class: 'rq-who' }, `${tr('Dans la bibliothèque :')} `, into),
      p.entries.length > 0 && h('div', { class: 'rq-grid' }, p.entries.map(e => {
        const act = h('div', { class: 'rq-act' })
        if (e.take) { const b = h('button', { class: 'btn btn-ghost rq-ask', svg: 'download', 'aria-label': `${tr('Prendre')} : ${e.title}` }, tr('Prendre')); b.addEventListener('click', take(e, b)); act.append(b) }
        return h('article', { class: 'surface rq-card' }, cover(e.cover, kind === 'comic' ? 'comicbook' : 'ebook'), h('div', { class: 'rq-text' }, h('h3', {}, e.title), e.author && h('p', {}, e.author), e.summary && h('p', { class: 'rq-about' }, e.summary), act))
      })),
      !p.entries.length && !p.shelves.length && h('p', { class: 'rq-empty' }, tr('Rien sur cette page.')),
      p.next && h('div', { class: 'rq-bar' }, h('button', { class: 'btn btn-ghost', onclick: () => to(p.next) }, tr('Plus'), h('span', { svg: 'chevron-right' }))))
    root.scrollIntoView({ block: 'nearest' })
  }

  // ---------------- what is followed
  const card = s => {
    const act = (label, ic, work) => h('button', { class: 'btn btn-ghost btn-icon rq-small', svg: ic, title: label, 'aria-label': `${label} : ${s.title}`, onclick: busy(work) })
    const state = s.busy || s.on && !s.checkedAt ? h('span', { class: 'rq-chip rq-on' }, h('span', { class: 'rq-spin rq-tiny' }), tr('Regarde ce qu\'il y a de nouveau…')) : !s.on ? h('span', { class: 'rq-chip', svg: 'pause' }, tr('En pause'))
      : s.error ? h('span', { class: 'rq-chip rq-bad', svg: 'triangle-alert' }, tr(s.error)) : h('span', { class: 'rq-chip rq-good', svg: 'check' }, tr('Arrivés : {n}', { n: s.added }))
    return h('article', { class: 'surface rq-row rq-feed' }, cover(s.cover, COMICS.includes(f.libraries.find(l => l.id === s.libraryId)?.kind) ? 'comicbook' : 'ebook'),
      h('div', { class: 'rq-text' }, h('h3', {}, s.title), h('p', {}, [libraryName(s.libraryId), s.checkedAt ? tr('vérifié {d}', { d: ago(s.checkedAt) }) : tr('pas encore vérifié')].join(', ')),
        h('div', { class: 'rq-state' }, state, s.error && s.detail && h('span', { class: 'rq-detail' }, s.detail)), s.recent.length > 0 && h('ul', { class: 'rq-recent' }, s.recent.slice(0, 3).map(g => h('li', {}, g.title, h('span', {}, ago(g.at)))))),
      h('div', { class: 'rq-buttons' }, s.on && act(tr('Vérifier maintenant'), 'refresh-cw', async () => { await A.api.post(`${API}/feeds/${s.id}/check`); reload() }), act(tr(s.on ? 'Mettre en pause' : 'Reprendre'), s.on ? 'pause' : 'play', async () => { await A.api.put(`${API}/feeds/${s.id}`, { on: !s.on }); reload() }),
        act(tr('Modifier'), 'pencil', async () => follow({ kind: s.kind, type: COMICS.includes(f.libraries.find(l => l.id === s.libraryId)?.kind) ? 'comic' : 'book' }, s)),
        act(tr('Ne plus suivre'), 'trash-2', async () => { if (await A.ui.confirm({ title: tr('Ne plus suivre « {t} » ?', { t: s.title }), text: tr('Ce qui est arrivé reste dans la bibliothèque.'), yes: tr('Ne plus suivre'), danger: true })) { await A.api.del(`${API}/feeds/${s.id}`); reload() } })))
  }
  function main() {
    const url = text('', { type: 'text', inputMode: 'url', placeholder: tr('Adresse d\'un catalogue OPDS, d\'un flux RSS ou Atom'), 'aria-label': tr('Adresse d\'un catalogue OPDS, d\'un flux RSS ou Atom') }), user = text('', { placeholder: tr('Nom') }), password = text('', { type: 'password', autocomplete: 'new-password', placeholder: tr('Mot de passe') })
    const left = f.suggested.filter(x => !f.feeds.some(s => s.url.replace(/\/$/, '') === x.url.replace(/\/$/, '')))
    fill(root,
      h('p', { class: 'rq-lead' }, tr('Suivez un catalogue ou une BD en ligne comme un podcast : ce qui paraît arrive tout seul dans la bibliothèque.')),
      h('form', { onsubmit: ev => { ev.preventDefault(); if (url.value.trim()) void browse({ url: url.value.trim(), user: user.value.trim() || undefined, password: password.value || undefined }) } },
        h('div', { class: 'rq-form' }, url, h('button', { class: 'btn btn-primary', svg: 'link', type: 'submit' }, h('span', { class: 'rq-wide' }, tr('Ouvrir l\'adresse')))),
        h('details', { class: 'rq-pass' }, h('summary', {}, tr('Nom et mot de passe, si le catalogue en demande')), h('div', { class: 'rq-form' }, user, password))),
      f.feeds.length ? h('div', { class: 'rq-list' }, f.feeds.map(card)) : h('p', { class: 'rq-empty rq-flat' }, tr('Aucun abonnement pour le moment.')),
      left.length > 0 && [h('h2', { class: 'rq-h2 rq-flat' }, tr('Pour commencer')), h('div', { class: 'rq-boxes' }, left.map(x => h('section', { class: 'surface rq-box rq-start' }, h('h3', {}, x.title), h('p', {}, tr(x.about)),
        h('div', { class: 'rq-bar' }, x.id !== 'gutenberg' && h('button', { class: 'btn btn-primary rq-small', svg: 'rss', onclick: () => follow(x) }, tr('Suivre')), x.browse && h('button', { class: `btn ${x.id === 'gutenberg' ? 'btn-primary' : 'btn-ghost'} rq-small`, svg: 'library', onclick: () => browse(x) }, tr('Parcourir'))))))])
  }
  main()
  return root
}
