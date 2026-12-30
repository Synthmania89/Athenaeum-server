// The browser's half of the plugin: plain JavaScript, nothing to build. Every function is blank: fill in those that you want.
// What A can do, and what a card holds: https://github.com/Synthmania89/Athenaeum-server/blob/main/docs/plugins.md#in-the-interface
(() => {
  if (window['blank-plugin']) return        // the script may be asked for twice
  window['blank-plugin'] = true

  const A = window.Athenaeum.plugin('blank-plugin')
  const NAME = "Blank Plugin"
  // Your words in other languages are in words/fr.json, words/es.json…: { "Say hello": "Dire bonjour" }. Each browser receives its own only.
  const WORDS = A.words('BlankPlugin')
  const tr = text => WORDS[A.lang()]?.[text] ?? text
  // An icon is the text of an SVG, 24 by 24.
  const ICON = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M5 4h14v16H5z"/><path d="M12 8v8M8 12h8"/></svg>'

  // ================================================================ on the covers

  /** Small marks on a cover. For example: [{ pos: 'tr', text: 'NEW', tint: '#c2410c' }]; pos is tl, tr, bl or br. */
  function badges(card) { return [] }

  /** Small buttons on a cover. For example: [{ label: 'Say hello', icon: ICON, run: () => A.toast(card.title ?? card.name) }] */
  function cardButtons(card) { return [] }

  /** False hides this cover from the lists. */
  function showCard(card) { return true }

  // ================================================================ on the page of a series or of a book

  /** Lines in the panel. For example: [{ label: 'Weight', value: '300 g' }] */
  function infoLines(detail) { return [] }

  /** Links in the panel. For example: [{ label: 'Example', url: 'https://example.com' }] */
  function links(detail) { return [] }

  /** Buttons next to Read. For example: [{ label: 'Lend', icon: ICON, run: () => {} }] */
  function buttons(detail) { return [] }

  /** Lines of the menu with three dots. The same shape as the buttons. */
  function menuLines(detail) { return [] }

  /** A section of your own under the summary. Put what you want in el; left empty, it does not show. */
  function section(el, detail) { }

  // ================================================================ pages and buttons of your own

  /** Your page, at /p/blank-plugin/home. `rest` is what follows in the address. Without async, it may return a function that is called when the page closes. */
  async function page(el, { rest }) {
    // const data = await A.api.get('api/plugins/blank-plugin/data')
    const title = document.createElement('h1')
    title.style.cssText = 'font-size:2rem;font-weight:800;margin-bottom:1rem'
    title.textContent = NAME                // what comes from a file goes in with textContent, never with innerHTML
    const box = document.createElement('div')
    box.className = 'surface'
    box.style.padding = '1.5rem'
    box.textContent = 'It works. This page is the function page() of web/blank-plugin.js.'
    el.append(title, box)
  }

  /** The button at the top of every page. */
  function headerButton() { A.navigate('/p/blank-plugin/home') }

  /** The line in the menu of the account. */
  function accountMenu() { A.navigate('/p/blank-plugin/home') }

  /** A row of the home page. For covers: return A.ui.row(el, { title: NAME, cards: [...] }) */
  function homeRow(el) { }

  /** Buttons at the top of a library: { id, kind, name }. */
  function libraryButtons(library) { return [] }

  /** A section under the results of a search. `q` is what was typed, `found` how many books there are. */
  function searchSection(el, { q, found }) { }

  /** Lines of the side menu, under the libraries. For example: [{ label: tr('My page'), path: '/p/blank-plugin/home', icon: ICON }] */
  function sideMenu() { return [] }

  /** Buttons for what was ticked in a list: { series, items, close }. */
  function forChosen(chosen) { return [] }

  /** Buttons next to a filter that is on: { query, text, total }. */
  function forFilter(found) { return [] }

  // ================================================================ keys, listening and reading

  /** Something that opens beside the book: { label, icon, render: (el, at, close) => {} }. `at` says which book, in the reader or in the player. Null: nothing for this one. */
  function beside(at) { return null }

  /** Buttons for the words chosen in a book: { text, sentence, language, close }. */
  function forWords(selection) { return [] }

  /** Buttons for a passage that was kept: { text, note, book }. */
  function forPassage(passage) { return [] }

  /** Keys. For example: [{ id: 'hello', keys: 'Shift+H', label: 'Say hello', run: () => A.toast('Hello') }] */
  const KEYS = []

  /** Marks on the progress bar of an audiobook. For example: [{ time: 90, label: 'Here' }], in seconds. */
  function marks(bookId) { return [] }

  /** The address changed. */
  function onRoute(path) { }

  /** Something plays, or stops: A.player.state() says what. */
  function onPlayer() { }

  /** Every moment of listening. Keep it light. */
  function onPlayerTime(seconds) { }

  /** The reader opened, turned a page, or closed (null). */
  function onReader(state) { }

  // ================================================================ what is turned on: delete the lines that you do not use

  A.badges.register('badges', badges)
  A.cards.registerActions('buttons', cardButtons)
  A.cards.registerFilter('filter', showCard)
  A.details.registerInfo('info', infoLines)
  A.details.registerLinks('links', links)
  A.details.registerActions('buttons', buttons)
  A.details.registerMenu('menu', menuLines)
  A.details.registerSection('section', section)
  A.library.registerActions('buttons', libraryButtons)
  A.search.registerSection('search', searchSection)
  A.shortcuts.register('keys', KEYS)
  A.player.registerMarkers('marks', marks)
  A.on('route', onRoute)
  A.on('player', onPlayer)
  A.on('player:time', onPlayerTime)
  A.on('reader', onReader)

  A.side.register('menu', sideMenu)
  A.chosen.registerActions('buttons', forChosen)
  A.filters.registerActions('buttons', forFilter)
  A.beside.register('beside', beside)
  A.reader.registerSelection('buttons', forWords)
  A.passages.registerActions('buttons', forPassage)
  // An action found by its name in the search field, and with Ctrl K.
  // A.commands.register('open', { label: NAME, icon: ICON, title: 'other words for it', run: headerButton })

  A.pages.register('home', { title: NAME, icon: ICON, render: page })
  // These show as soon as they are there. Take away the // of those that you want.
  // A.header.register('open', { label: NAME, icon: ICON, run: headerButton })
  // A.menu.register('open', { label: NAME, icon: ICON, run: accountMenu })
  // A.home.register('row', { title: NAME, place: 'middle', render: homeRow })
})()
