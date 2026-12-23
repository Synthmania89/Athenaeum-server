// The browser's half of the plugin. Plain JavaScript, no build step: window.Athenaeum is the API of the interface.
(async () => {
  if (window.__bookOfTheDay) return            // the script may be asked for twice
  window.__bookOfTheDay = true

  const A = window.Athenaeum.plugin('book-of-the-day')   // a space of your own: pages are at /p/book-of-the-day/<id>
  // The languages of the interface. English for one you do not have: people can choose others than yours.
  const TEXTS = {
    en: { title: 'Book of the Day', open: 'Open', none: 'No book for today.', badge: 'TODAY' },
    fr: { title: 'Livre du jour', open: 'Ouvrir', none: 'Aucun livre pour aujourd\'hui.', badge: 'DU JOUR' },
    es: { title: 'Libro del día', open: 'Abrir', none: 'Hoy no hay libro.', badge: 'HOY' },
    it: { title: 'Libro del giorno', open: 'Apri', none: 'Nessun libro per oggi.', badge: 'OGGI' },
    pt: { title: 'Livro do dia', open: 'Abrir', none: 'Nenhum livro para hoje.', badge: 'HOJE' },
    de: { title: 'Buch des Tages', open: 'Öffnen', none: 'Heute kein Buch.', badge: 'HEUTE' },
    ru: { title: 'Книга дня', open: 'Открыть', none: 'На сегодня книги нет.', badge: 'СЕГОДНЯ' },
    ja: { title: '今日の一冊', open: '開く', none: '今日の本はありません。', badge: '今日' },
    ar: { title: 'كتاب اليوم', open: 'فتح', none: 'لا كتاب لليوم.', badge: 'اليوم' },
  }
  const T = TEXTS[A.lang()] ?? TEXTS.en
  const SUN = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M2 12h2M20 12h2M4.900 4.900l1.400 1.400M17.700 17.700l1.400 1.400M4.900 19.100l1.400-1.400M17.700 6.300l1.400-1.400"/></svg>'

  // Your endpoint. A.api adds the sign-in and turns JSON into objects.
  const { book, badge } = await A.api.get('api/plugins/book-of-the-day/today')

  // A button in the header, on every page.
  A.header.register('open', { label: T.title, icon: SUN, run: () => A.navigate('/p/book-of-the-day/today') })

  // A page. `el` is an empty element; the colours of the theme are CSS variables, .surface and .btn are ready-made.
  A.pages.register('today', {
    title: T.title,
    icon: SUN,
    render: async el => {
      if (!book) { el.textContent = T.none; return }
      const d = await A.api.get(`api/items/${book.id}`)
      const cover = d.card.cover ?? d.seriesCover
      el.innerHTML = `
        <h1 style="font-size:2rem;font-weight:800;margin-bottom:1.5rem">${T.title}</h1>
        <div class="surface" style="display:flex;flex-wrap:wrap;gap:2rem;padding:1.5rem;border-radius:1rem">
          <img alt="" hidden style="width:min(260px,100%);border-radius:.6rem;box-shadow:0 12px 32px #0008">
          <div style="flex:1 1 18rem">
            <h2 style="font-size:1.6rem;font-weight:800;line-height:1.2"></h2>
            <p class="by" style="color:var(--accent);font-weight:600;margin:.3rem 0 1rem"></p>
            <p class="about" style="line-height:1.65;color:var(--dim);margin-bottom:1.5rem"></p>
            <button class="btn btn-primary">${T.open}</button>
          </div>
        </div>`
      // What comes from a file goes in with textContent, never with innerHTML: a title could hold HTML.
      el.querySelector('h2').textContent = d.card.title || d.seriesName
      el.querySelector('.by').textContent = [d.authors, d.card.year].filter(Boolean).join(', ')
      el.querySelector('.about').textContent = d.summary ?? ''
      if (cover) { const img = el.querySelector('img'); img.src = `img/${cover}/600`; img.hidden = false }
      el.querySelector('button').onclick = () => A.navigate(`/item/${book.id}`)
    },
  })

  // A badge on its cover, wherever the cover is shown.
  if (book && badge) A.badges.register('today', card =>
    (card.type === 'series' ? card.id === book.seriesId : card.id === book.id)
      ? [{ pos: 'br', text: T.badge, bg: '#c2410c', color: '#fff', title: T.title }] : null)
})()
