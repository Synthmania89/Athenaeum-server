/*
 * Runs inside Athenaeum's own pages, in the apps (Windows, Linux, Android), before anything else there.
 * It tells the app what plays and what is being read, and lets it drive the player. Built on window.Athenaeum
 * (server 1.3 and later). APP = { platform, version, post(type, data) } is defined just above by each app.
 */
(APP => {
  'use strict'
  if (window.AthenaeumApp || window.top !== window) return
  // The two entries that the app adds to the menu of the interface, in its nine languages.
  const WORDS = {
    en: ['App settings', 'Change server'],
    fr: ['Réglages de l\'application', 'Changer de serveur'],
    es: ['Ajustes de la aplicación', 'Cambiar de servidor'],
    it: ['Impostazioni dell\'app', 'Cambia server'],
    pt: ['Configurações do aplicativo', 'Trocar de servidor'],
    de: ['App-Einstellungen', 'Server wechseln'],
    ru: ['Настройки приложения', 'Сменить сервер'],
    ja: ['アプリの設定', 'サーバーを変える'],
    ar: ['إعدادات التطبيق', 'تغيير الخادم'],
  }
  const words = () => WORDS[(document.documentElement.lang || navigator.language || '').toLowerCase().slice(0, 2)] || WORDS.en
  const post = (type, data) => { try { APP.post(type, data || {}) } catch { /* the app is closing */ } }
  // The web interface looks at this to offer what only an app can do.
  // On Android, books can be kept on the device: send() asks, listen() hears what changes.
  let hear = null, missed = []
  const offline = APP.platform === 'android' ? { send: (method, args) => post('offline', { method, args }), listen: f => { hear = f; missed.splice(0).forEach(f) } } : undefined
  if (offline) Object.defineProperty(window, '__athOffline', { value: s => { if (hear) hear(s); else missed = [...missed.slice(-20), s] } })
  window.AthenaeumApp = Object.freeze({ platform: APP.platform, version: APP.version, changeServer: () => post('server'), settings: () => post('settings'), offline })

  // A page inside an app has no voice of its own: that of the phone reads aloud. Woken up when a book asks for it.
  if (APP.platform === 'android') {
    let voices = '[]', woken = false
    window.AthenaeumVoice = Object.freeze({
      voices: () => { if (!woken) { woken = true; post('voice', { do: 'wake' }) } return voices },
      speak: (id, text, voice, lang, rate) => post('voice', { do: 'speak', id, text, voice, lang, rate }), stop: () => post('voice', { do: 'stop' }),
    })
    Object.defineProperty(window, '__athVoice', { value: s => { if (s.voices) { voices = JSON.stringify(s.voices); window.dispatchEvent(new Event('ath:voices')) } if (s.spoken) window.dispatchEvent(new CustomEvent('ath:spoken', { detail: { id: s.spoken, ok: s.ok } })) } })
  }

  let A = null, item = null, wanted = 0

  // ---------------------------------------------------------------- what plays
  function chapterAt(s) {
    const list = s.chapters || []
    let i = list.length - 1
    while (i > 0 && list[i].start > s.position + 0.5) i--
    return i
  }
  let last = null
  function tell(force) {
    const s = A.player.state()
    if (!s || !s.itemId) { if (last) { last = null; item = null; post('player', { now: null }) } return }
    if (wanted !== s.itemId) {
      wanted = s.itemId; item = null
      A.api.get(`api/items/${s.itemId}`).then(d => { if (wanted === s.itemId) { item = d; tell(true) } }).catch(() => {})
    }
    const c = chapterAt(s), chapters = (s.chapters || []).length > 1
    const now = {
      id: s.itemId, title: s.title || '', author: item?.authors || '', album: item?.seriesName || '',
      cover: item?.card?.cover ?? item?.seriesCover ? new URL(`img/${item.card.cover ?? item.seriesCover}/800`, document.baseURI).href : null,
      playing: s.playing, position: s.position, duration: s.duration, rate: s.rate, chapter: chapters && c >= 0 ? s.chapters[c].title : null, chapters,
    }
    // Between two events the app counts the time by itself: only a jump, a chapter or a change is worth a message.
    const guess = last ? last.position + (last.playing ? (Date.now() - last.t) / 1000 * last.rate : 0) : 0
    if (!force && last && last.id === now.id && last.playing === now.playing && last.rate === now.rate && last.chapter === now.chapter && last.duration === now.duration && Math.abs(guess - now.position) < 2) return
    last = { ...now, t: Date.now() }
    post('player', { now })
  }

  // ---------------------------------------------------------------- what the app asks
  const key = (k, target) => (target || window).dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true }))
  const commands = {
    play: () => A?.player.play(), pause: () => A?.player.pause(), toggle: () => A?.player.toggle(),
    seek: v => A?.player.seek(v),
    skip: v => { const s = A?.player.state(); if (s) A.player.seek(s.position + v) },
    chapter: v => {
      const s = A?.player.state()
      if (!s?.chapters?.length) return
      const c = chapterAt(s)
      // "Previous" first goes back to the start of the chapter, like any music player.
      const to = v > 0 ? c + 1 : s.position - s.chapters[c].start > 4 ? c : c - 1
      if (to < s.chapters.length) A.player.seek(Math.max(0, s.chapters[Math.max(0, to)].start))
    },
    page: v => key(v > 0 ? 'PageDown' : 'PageUp'),
    /** A widget was pressed: a book by its number. */
    go: v => { const m = /^(item|read|listen)\/(\d+)$/.exec(v); if (m && m[1] === 'listen') A?.player.playItem(Number(m[2])); else if (m) A?.navigate(`/${m[1]}/${m[2]}`) },
    /** The Back button: true when something on the page closed instead. */
    back: () => {
      if (!document.querySelector('[data-modal], .ae-overlay')) return false
      key('Escape')
      return true
    },
  }
  Object.defineProperty(window, '__athApp', { value: (name, value) => commands[name]?.(value) ?? null })

  // ---------------------------------------------------------------- colours of the theme, for the bars around the page
  let colour = ''
  function theme() {
    if (!document.body) return
    const bg = getComputedStyle(document.documentElement).getPropertyValue('--bg').trim() || getComputedStyle(document.body).backgroundColor
    if (bg && bg !== colour) { colour = bg; post('theme', { background: bg }) }
  }

  // ---------------------------------------------------------------- start: when the interface is there
  const ICON = p => `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">${p}</svg>`
  function menu() {
    if (APP.platform === 'android') A.menu.register('settings', { label: words()[0], icon: ICON('<rect width="14" height="20" x="5" y="2" rx="2"/><path d="M12 18h.01"/>'), run: () => post('settings') })
    A.menu.register('server', { label: words()[1], icon: ICON('<rect width="20" height="8" x="2" y="2" rx="2"/><rect width="20" height="8" x="2" y="14" rx="2"/><path d="M6 6h.01M6 18h.01"/>'), run: () => post('server') })
  }
  function start() {
    if (!window.Athenaeum) return
    clearInterval(waiting)
    A = window.Athenaeum.plugin('app')
    menu()
    window.addEventListener('ath:lang', () => setTimeout(menu, 0))
    A.on('player', () => tell(false))
    A.on('player:time', () => tell(false))
    let reading = false
    const read = () => { const on = A.path().startsWith('/read/'); if (on !== reading) { reading = on; post('reader', { open: on }) } }
    A.on('route', read); A.on('reader', read); read()
    post('ready')
  }
  const waiting = setInterval(start, 150)
  const watch = () => { theme(); new MutationObserver(() => requestAnimationFrame(theme)).observe(document.documentElement, { attributes: true, childList: true, subtree: false }); new MutationObserver(() => requestAnimationFrame(theme)).observe(document.head, { childList: true, subtree: true, characterData: true }) }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', watch); else watch()
  if (APP.platform !== 'android') window.addEventListener('keydown', e => {
    if (e.key === 'F11') { e.preventDefault(); post('fullscreen', { toggle: true }) }
    // WebView2 reloads by itself; WebKit does not.
    else if (APP.platform === 'linux' && (e.key === 'F5' || e.ctrlKey && e.key.toLowerCase() === 'r')) { e.preventDefault(); location.reload() }
  }, true)
  document.addEventListener('fullscreenchange', () => post('fullscreen', { on: !!document.fullscreenElement }))
})(APP)
