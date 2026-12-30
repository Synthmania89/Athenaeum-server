/*
 * What a word means and what a passage says in another language, over the page of a book; and the words that a person keeps, to know them one day.
 */
function theWords({ A, tr, esc, icon, locale, get }) {
  const base = 'api/plugins/enhanced'
  let words = null, box = null, tr1 = 0
  const TARGETS = ['fr', 'en', 'es', 'it', 'pt', 'de', 'ru', 'ja', 'ar']
  const nameOf = (code, ui = A.lang()) => { try { return new Intl.DisplayNames([ui], { type: 'language' }).of(code) } catch { return code } }
  const two = l => { const s = String(l || '').trim().slice(0, 3).toLowerCase(); return ({ fre: 'fr', fra: 'fr', eng: 'en', spa: 'es', ita: 'it', por: 'pt', ger: 'de', deu: 'de', rus: 'ru', jpn: 'ja', ara: 'ar' })[s] ?? (/^[a-z]{2}/.test(s) ? s.slice(0, 2) : null) }
  const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e }
  const button = (cls, name, ic, run, label) => { const b = el('button', cls); b.type = 'button'; b.title = name; b.setAttribute('aria-label', name); b.innerHTML = icon(ic); if (label) b.append(label); b.addEventListener('click', run); return b }

  async function load() { try { words = await A.api.get(`${base}/words`) } catch { words = [] } A.refresh() }

  function close() { box?.remove(); box = null; tr1++; document.removeEventListener('keydown', esc1, true) }
  const esc1 = e => { if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); close() } }
  function card(title, sub) {
    close()
    box = el('section', 'ae-word glass'); box.setAttribute('role', 'dialog'); box.setAttribute('aria-label', title)
    const head = el('header'), h = el('div'); h.append(el('b', '', title)); if (sub) h.append(el('small', '', sub)); head.append(h, el('span', 'ae-grow'), button('ae-icon-btn', tr('Fermer'), 'x', close))
    const body = el('div', 'ae-word-body'); box.append(head, body); document.body.append(box); document.addEventListener('keydown', esc1, true)
    return { head, body }
  }
  const wait = body => body.replaceChildren(el('p', 'ae-dim', tr('Un instant…')))

  async function define(s) {
    const word = s.text, lang = two(s.language), { head, body } = card(word, s.language ? nameOf(lang ?? s.language) : null), mine = ++tr1
    wait(body); s.close()
    let found = []
    try { found = await A.api.get(`${base}/define?word=${encodeURIComponent(word)}&ui=${A.lang()}&name=${encodeURIComponent(lang ? nameOf(lang) ?? '' : '')}`) } catch { /* nothing */ }
    if (mine !== tr1 || !box) return
    body.replaceChildren()
    if (!found.length) body.append(el('p', 'ae-dim', tr('Aucun dictionnaire ne connaît ce mot.')))
    for (const e of found) {
      const sec = el('section')
      for (const p of e.parts) {
        if (p.name) sec.append(el('h4', '', p.name))
        const ol = el(p.senses.length > 1 ? 'ol' : 'div', 'ae-senses')
        for (const x of p.senses) { const li = el(p.senses.length > 1 ? 'li' : 'p', '', x.text); if (x.example) li.append(el('q', '', x.example)); ol.append(li) }
        sec.append(ol)
      }
      const by = el(e.url ? 'a' : 'span', 'ae-by', e.source); if (e.url) { by.href = e.url; by.target = '_blank'; by.rel = 'noreferrer noopener' }
      sec.append(by); body.append(sec)
    }
    const foot = el('footer'), had = words?.find(w => w.word.toLowerCase() === word.toLowerCase())
    const keep = button(`btn ${had ? 'btn-ghost' : 'btn-primary'}`, had ? tr('Enlever de mes mots') : tr('Garder ce mot'), had ? 'check' : 'bookmark-plus', async () => {
      try {
        const now = words?.find(w => w.word.toLowerCase() === word.toLowerCase())
        if (now) { await A.api.del(`${base}/words/${now.id}`); words = words.filter(w => w.id !== now.id); A.toast(tr('Enlevé de vos mots.')) }
        else { const first = found[0]?.parts[0]?.senses[0]?.text ?? null; const made = await A.api.post(`${base}/words`, { word, language: lang, sentence: s.sentence, meaning: first, itemId: s.itemId, book: (s.book ?? '').slice(0, 200) }); words = [made, ...(words ?? [])]; A.toast(tr('Gardé dans vos mots.')) }
        close(); A.refresh()
      } catch (e) { A.toast(e?.message || tr('Le serveur ne répond pas.'), 'error') }
    }, had ? tr('Gardé') : tr('Garder ce mot'))
    foot.append(keep, button('btn btn-ghost', tr('Traduire'), 'languages', () => void translate(s), tr('Traduire')))
    body.append(foot)
  }

  /** Some browsers translate by themselves, without asking anybody: nothing leaves the device. */
  async function here(text, from, to) {
    try {
      if (!('Translator' in self) || !from) return null
      const late = new Promise(f => setTimeout(() => f(null), 4000))
      return await Promise.race([late, (async () => {
        if (await self.Translator.availability({ sourceLanguage: from, targetLanguage: to }) !== 'available') return null
        const t = await self.Translator.create({ sourceLanguage: from, targetLanguage: to }); return t.translate(text)
      })()])
    } catch { return null }
  }
  async function translate(s) {
    const from = two(s.language), saved = A.prefs.get('translate.to')
    let to = TARGETS.includes(saved) && saved !== from ? saved : A.lang() !== from ? A.lang() : from === 'en' ? 'fr' : 'en'
    const { head, body } = card(tr('Traduction')); s.close()
    const pick = el('select', 'input ae-to'); for (const c of TARGETS) { const o = el('option', '', nameOf(c)); o.value = c; o.selected = c === to; pick.append(o) }
    pick.setAttribute('aria-label', tr('Dans quelle langue')); head.insertBefore(pick, head.children[1])
    const run = async () => {
      const mine = ++tr1; wait(body)
      let text = await here(s.text, from, to), by = tr('Traduit par votre navigateur'), wrong = null
      if (text == null) { try { const r = await A.api.post(`${base}/translate`, { text: s.text, to, from }); text = r.text; by = tr('Traduit par {name}', { name: r.engine }) } catch (e) { wrong = e?.message || tr('Le serveur ne répond pas.') } }
      if (mine !== tr1 || !box) return
      body.replaceChildren(el('blockquote', '', s.text), el('p', text ? 'ae-said' : 'ae-dim', text ?? tr(wrong)))
      if (text) { const f = el('footer'); f.append(button('btn btn-ghost', tr('Copier'), 'copy', () => void navigator.clipboard?.writeText(text).then(() => A.toast(tr('Copié.'))), tr('Copier')), el('span', 'ae-by', by)); body.append(f) }
    }
    pick.addEventListener('change', () => { to = pick.value; A.prefs.set('translate.to', to); void run() })
    void run()
  }

  A.reader.registerSelection?.('words', s => {
    const out = []
    if (get('words.enabled') && s.text.split(/\s+/).length <= 3 && s.text.length <= 60) out.push({ label: tr('Dictionnaire'), icon: icon('book-a'), run: () => void define(s) })
    if (get('translate.enabled')) out.push({ label: tr('Traduire'), icon: icon('languages'), run: () => void translate(s) })
    return out
  })

  // ---------------------------------------------------------------- the words that are kept

  const DAYS = [0, 1, 3, 7, 21, 60]
  const due = () => (words ?? []).filter(w => !w.due || Date.parse(w.due) <= Date.now())
  function page(root) {
    let q = '', learning = null
    const draw = () => {
      root.replaceChildren()
      const head = el('div', 'ae-words-head'), find = el('input', 'input ae-words-find'); head.append(words?.length && !learning ? find : el('span', 'ae-grow'), el('span', 'ae-grow'))
      const wait1 = due().length
      if (learning == null && wait1) { const b = el('button', 'btn btn-primary', `${tr('Réviser')} (${Math.min(20, wait1)})`); b.addEventListener('click', () => { learning = due().slice(0, 20); draw() }); head.append(b) }
      if (words?.length) { const a = el('a', 'btn btn-ghost', tr('Exporter')); a.href = `${base}/words/export`; a.download = ''; head.append(a) }
      root.append(head)
      if (learning) { learn(root); return }
      if (!words?.length) { root.append(el('p', 'ae-dim ae-words-none', tr('Rien pour l\'instant. Dans un livre, touchez un mot longtemps, puis « Dictionnaire » et « Garder ce mot ».'))); return }
      find.placeholder = tr('Chercher un mot…'); find.setAttribute('aria-label', tr('Chercher un mot…')); find.value = q; find.addEventListener('input', () => { q = find.value; list() })
      const grid = el('div', 'ae-words'); root.append(grid)
      const list = () => { const low = q.trim().toLowerCase(); grid.replaceChildren(...words.filter(w => !low || `${w.word} ${w.meaning ?? ''} ${w.sentence ?? ''}`.toLowerCase().includes(low)).map(one)) }
      list()
    }
    const one = w => {
      const c = el('article', 'surface'), top = el('div', 'ae-words-top'); top.append(el('b', '', w.word)); if (w.language) top.append(el('small', '', nameOf(w.language)))
      const dots = el('span', 'ae-box'); dots.title = tr('Connu à {n} sur 5', { n: w.box }); for (let i = 1; i <= 5; i++) dots.append(el('i', i <= w.box ? 'on' : '')); top.append(el('span', 'ae-grow'), dots, button('ae-icon-btn', tr('Supprimer'), 'trash', async () => { await A.api.del(`${base}/words/${w.id}`); words = words.filter(x => x.id !== w.id); draw(); A.refresh() }))
      c.append(top); if (w.meaning) c.append(el('p', '', w.meaning)); if (w.sentence) c.append(el('q', '', w.sentence))
      if (w.book) { const a = el('a', 'ae-by', w.book); a.href = `item/${Number(w.itemId)}`; a.addEventListener('click', e => { if (e.ctrlKey || e.metaKey) return; e.preventDefault(); A.navigate(`/item/${Number(w.itemId)}`) }); c.append(a) }
      return c
    }
    const learn = into => {
      const w = learning[0]
      if (!w) { learning = null; A.toast(tr('C\'est tout pour aujourd\'hui.')); draw(); return }
      const c = el('article', 'surface ae-learn'); c.append(el('small', 'ae-dim', tr('{n} à revoir', { n: learning.length })), el('h2', '', w.word)); if (w.sentence) c.append(el('q', '', w.sentence))
      const show = el('button', 'btn btn-ghost', tr('Voir le sens')), after = el('div', 'ae-learn-after'); show.addEventListener('click', () => { show.remove(); after.append(el('p', '', w.meaning ?? tr('Aucun sens gardé.')), answers) })
      const answers = el('div', 'ae-row'), say = known => async () => { learning.shift(); try { const n = await A.api.put(`${base}/words/${w.id}`, { known }); words = words.map(x => (x.id === w.id ? n : x)) } catch { /* next time */ } draw(); A.refresh() }
      const no = el('button', 'btn btn-ghost', tr('Pas encore')), yes = el('button', 'btn btn-primary', tr('Je le savais')); no.addEventListener('click', say(false)); yes.addEventListener('click', say(true)); answers.append(no, yes)
      c.append(show, after); into.append(c)
    }
    if (words == null) void load().then(draw); else draw()
  }
  const show = () => A.pages.register('words', { mine: (words?.length ?? 0) > 0, title: tr('Mes mots'), icon: icon('book-a'), menu: (words?.length ?? 0) > 0, badge: 0, render: el => page(el) })
  void load().then(show)
  A.on('route', () => { if (box && !A.path().startsWith('/read/')) close(); show() })
  return { load, DAYS }
}
