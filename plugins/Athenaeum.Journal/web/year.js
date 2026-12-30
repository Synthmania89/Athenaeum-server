// ------------------------------------------------------------------ a year, told like a story

/** The pages of a year that has something to tell: each says one thing, large. */
function yearPages(y, end) {
  const P = [], big = (n, what, more, back) => P.push({ back, el: () => h('div.jo-say', h('b', n), h('p', what), more && h('small', more)) }), b = y.most
  const covers = y.all.filter(x => x.cover).slice(-24)
  P.push({ covers, el: () => h('div.jo-say.jo-open', h('small', A.me()?.name), h('b', String(y.year)), h('p', y.whole ? tr('Votre année de lecture') : tr('Votre année de lecture, jusqu\'ici'))) })
  if (y.finished) big(num(y.finished), many(y.finished, 'livre fini', 'livres finis').replace(/^[\d\s\u202f\u00a0.,]+/, ''), y.finishedBefore ? y.finished > y.finishedBefore ? tr('{n} de plus que l\'année d\'avant', { n: num(y.finished - y.finishedBefore) }) : y.finished < y.finishedBefore ? tr('{n} l\'année d\'avant', { n: num(y.finishedBefore) }) : tr('Autant que l\'année d\'avant') : null)
  if (y.seconds > 3600) big(hours(y.seconds), y.heard > y.seconds * .1 && y.heard < y.seconds * .9 ? tr('dont {n} à écouter', { n: hours(y.heard) }) : y.heard >= y.seconds * .9 ? tr('à écouter') : tr('à lire'), y.seconds > 86400 * 2 ? tr('Soit {n} jours et nuits sans dormir.', { n: num(y.seconds / 86400) }) : null)
  if (y.seconds > 3600) P.push({ el: () => h('div.jo-say', h('p', tr('Mois après mois')), into('div.jo-story-chart', el => C.bars(el, { labels: y.month.map((_, i) => new Date(2024, i, 15).toLocaleDateString(A.locale(), { month: 'narrow' })), full: y.month.map((_, i) => new Date(2024, i, 15).toLocaleDateString(A.locale(), { month: 'long' })), series: [{ name: tr('Heures'), values: y.month.map(s => Math.round(s / 360) / 10) }], format: v => tr('{n} h', { n: num(v, 1) }), height: 260 })), h('small', tr('Le mois le plus fort : {m}', { m: new Date(2024, y.month.indexOf(Math.max(...y.month)), 15).toLocaleDateString(A.locale(), { month: 'long' }) }))) })
  if (b) P.push({ back: b.cover, el: () => h('div.jo-say', h('p', tr('Le livre où vous êtes resté le plus longtemps')), picture(b, 300), h('b.jo-title', b.title), h('small', time(b.seconds))) })
  if (y.authors.length) P.push({ el: () => h('div.jo-say', h('p', tr('Vos auteurs')), h('ol.jo-top', y.authors.map(a => h('li', h('b', a.name), h('small', time(a.seconds)))))) })
  if (y.genres.length > 1) P.push({ el: () => h('div.jo-say', h('p', tr('Vos genres')), h('ol.jo-top', y.genres.map(a => h('li', h('b', a.name), h('small', time(a.seconds)))))) })
  if (y.loved.length) P.push({ back: y.loved[0].cover, el: () => h('div.jo-say', h('p', tr('Ceux que vous avez aimés')), h('div.jo-loved', y.loved.map(x => h('figure', picture(x, 200), h('figcaption', x.title, stars(x.rating)))))) })
  if (y.streak && y.streak.days > 3) big(num(y.streak.days), tr('jours de suite'), tr('Du {a} au {b}', { a: day(y.streak.from, { day: 'numeric', month: 'long' }), b: day(y.streak.to, { day: 'numeric', month: 'long' }) }))
  if (y.day) big(day(y.day.day, { day: 'numeric', month: 'long' }), tr('votre plus grand jour'), tr('{t} dans les livres. Votre heure préférée : {h}.', { t: time(y.day.seconds), h: new Date(2024, 0, 1, y.hour).toLocaleTimeString(A.locale(), { hour: 'numeric' }) }))
  if (y.words) P.push({ el: () => h('div.jo-say', h('blockquote', y.words.text), h('small', y.words.book)) })
  P.push({ covers, el: () => h('div.jo-say', h('p', tr('Voilà {y}.', { y: y.year })), h('button.btn.btn-primary', { type: 'button', onclick: e => { e.stopPropagation(); end(); shareYear(y) } }, ic('image'), tr('Une image à partager'))) })
  return P
}
const stars = n => (n ? h('span.jo-stars', { 'aria-label': tr('{n} étoiles', { n: num(n, 1) }), style: { '--n': n } }) : null)
const shareYear = y => shareCard({ title: String(y.year), text: tr('Mon année de lecture'), by: A.me()?.name, cover: y.most?.cover ?? y.last?.cover, numbers: [[num(y.finished), tr('livres finis')], [hours(y.seconds), tr('de lecture et d\'écoute')], [num(y.days), tr('jours avec un livre')], y.pages > 50 ? [num(y.pages), tr('pages')] : null, y.streak ? [num(y.streak.days), tr('jours de suite')] : null, y.authors[0] ? [y.authors[0].name.split(' ').slice(-1)[0].slice(0, 12), tr('mon auteur de l\'année')] : null].filter(Boolean).slice(0, 6) })

/** Full screen: a touch, or an arrow, turns the page. It goes on by itself, unless motion is not wanted. */
async function story(year) {
  let y; try { y = await A.api.get(`${API}/year/${year}?${Z}`) } catch { A.toast(tr('Il n\'y a rien pour cette année.')); return }
  const P = yearPages(y, () => end()), calm = matchMedia('(prefers-reduced-motion: reduce)').matches, before = document.activeElement; let i = 0, timer = 0
  const bars = h('div.jo-bars', P.map(() => h('i', h('u')))), stage = h('div.jo-stage'), back = h('div.jo-back')
  const root = h('div.jo-story', { role: 'dialog', 'aria-modal': 'true', 'aria-label': tr('Bilan de {y}', { y: year }), tabindex: '-1' }, back, bars, stage, h('button.jo-close', { type: 'button', 'aria-label': tr('Fermer'), onclick: e => { e.stopPropagation(); end() } }, ic('x')))
  const show = n => {
    i = Math.max(0, Math.min(P.length - 1, n)); clearTimeout(timer)
    bars.querySelectorAll('i').forEach((b, k) => { b.dataset.on = k < i ? 'past' : k === i ? 'now' : '' })
    const p = P[i]; back.replaceChildren(...(p.covers?.length ? [h('div.jo-wall', p.covers.map(x => h('img', { src: cover(x.cover, 200), alt: '' })))] : p.back ? [h('img.jo-far', { src: cover(p.back, 400), alt: '' })] : [])); back.style.setProperty('--turn', `${i * 47}deg`)
    stage.replaceChildren(p.el()); if (!calm && i < P.length - 1) timer = setTimeout(() => show(i + 1), 7000)
  }
  const key = e => { if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); end() } else if (['ArrowRight', ' ', 'Enter'].includes(e.key) && !e.target.closest('button')) { e.preventDefault(); show(i + 1) } else if (e.key === 'ArrowLeft') { e.preventDefault(); show(i - 1) } }
  const end = () => { clearTimeout(timer); document.removeEventListener('keydown', key, true); root.remove(); document.documentElement.style.overflow = ''; before?.focus?.() }
  root.onclick = e => { if (e.target.closest('button, .chart-plot')) return; const left = e.clientX < innerWidth * .3; show(i + (left !== (document.dir === 'rtl') ? -1 : 1)) }
  document.addEventListener('keydown', key, true); document.documentElement.style.overflow = 'hidden'; document.body.append(root); root.focus(); show(0)
}
