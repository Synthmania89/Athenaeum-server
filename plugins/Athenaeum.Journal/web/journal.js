// ------------------------------------------------------------------ where it stands in the interface

function register() {
  A.pages.register('home', { mine: true, title: tr('Mon journal'), icon: ICONS.journal, render: page })
  A.home.register('cards', { title: tr('Petites cartes du journal'), place: 'next', render: homeCards })
  A.details.registerSection('book', bookSection)
  A.passages?.registerActions('share', p => (p.text ? [{ label: tr('Une image à partager'), icon: ICONS.share, run: async () => { let d = null; try { d = await A.api.get(`api/items/${p.itemId}`) } catch { /* the words alone */ } shareCard({ quote: p.text, title: p.book, maker: d?.authors, cover: d?.card?.cover ?? d?.seriesCover }) } }] : []))
  A.commands?.register('pick', { label: tr('Quoi lire ?'), title: 'choisir suggestion hasard idée what to read random', icon: ICONS.dice, run: () => void pick() })
  A.commands?.register('year', { label: tr('Bilan de l\'année'), title: 'rétrospective year review', icon: ICONS.sparkles, run: () => void story(new Date().getFullYear()) })
}
register()
window.addEventListener('ath:lang', register)
window.addEventListener('ath:pick', e => { e.preventDefault(); void pick() })
// A badge may have been won while reading: looked at when a book is closed, never while it is open.
let wasReading = false
A.on('route', p => { const reads = p.startsWith('/read/'); if (wasReading && !reads) { askedAt = 0; setTimeout(() => mine(true).then(x => { newBadges(x); watchers.forEach(f => f()) }, () => {}), 1500) } wasReading = reads })
setTimeout(() => mine().then(newBadges, () => {}), 4000)
