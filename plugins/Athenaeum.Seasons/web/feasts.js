// ================================================================== the feasts, and when they are

/** A day is a whole number, the days since 1970: no hours, no time zones, and a day later is + 1. */
const dayOf = (y, m, d) => Math.round(Date.UTC(y, m - 1, d) / 864e5)
const today = () => { const n = new Date(); return dayOf(n.getFullYear(), n.getMonth() + 1, n.getDate()) }
const dateOf = n => new Date(n * 864e5)
const weekday = n => dateOf(n).getUTCDay()

// Feasts that follow the moon, worked out beforehand: browsers do not all agree on them. Those of India are published until 2035.
const listed = s => s.split(' ').map(x => dayOf(2000 + +x.slice(0, 2), +x.slice(2, 4), +x.slice(4)))
const MOONS = {
  lunar: listed('260217 270206 280126 290213 300203 310123 320211 330131 340219 350208 360128 370215 380204 390124 400212 410201 420122 430210 440130 450217'),
  moon: listed('260925 270915 281003 290922 300912 311001 320919 330908 340927 350916 361004 370924 380913 391002 400920 410910 420928 430917 441005 450925'),
  holi: listed('260304 270322 280311 290301 300320 310309 320327 330316 340305 350324'),
  diwali: listed('261108 271029 281017 291105 301026 311114 321102 331022 341110 351030'),
  fitr: listed('260320 270309 280226 290214 300204 310124 320114 330103 331223 341212 351201 361119 371109 381029 391019 401007 410927 420916 430905 440824 450814'),
  adha: listed('260527 270516 280505 290424 300413 310402 320322 330312 340301 350219 360208 370127 380116 390105 391226 401215 411204 421123 431112 441101 451021'),
  hanukkah: listed('261204 271224 281212 291201 301220 311209 321127 331216 341206 351225 361213 371202 381221 391211 401129 411217 421207 431226 441214 451203'),
  nowruz: listed('260321 270321 280320 290320 300321 310321 320320 330320 340321 350321 360320 370320 380321 390321 400320 410320 420321 430321 440320 450320'),
}
const inYear = (list, y) => list.filter(n => dateOf(n).getUTCFullYear() === y)
/** Easter Sunday of the western churches (Gauss, as Meeus writes it). */
function easter(y) {
  const a = y % 19, b = Math.floor(y / 100), c = y % 100, d = Math.floor(b / 4), e = b % 4, g = Math.floor((8 * b + 13) / 25)
  const h = (19 * a + b - d - g + 15) % 30, i = Math.floor(c / 4), k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = Math.floor((a + 11 * h + 19 * l) / 433)
  const month = Math.floor((h + l - 7 * m + 90) / 25)
  return dayOf(y, month, (h + l - 7 * m + 33 * month + 19) % 32)
}
/** Easter Sunday of the eastern churches: the Julian calendar, 13 days behind until 2099. */
function easternEaster(y) {
  const d = (19 * (y % 19) + 15) % 30, e = (2 * (y % 4) + 4 * (y % 7) - d + 34) % 7
  return dayOf(y, Math.floor((d + e + 114) / 31), (d + e + 114) % 31 + 1) + 13
}
/** The nth Monday (1), Thursday (4)... of a month. */
const nth = (y, m, n, wd) => { const first = dayOf(y, m, 1); return first + (wd - weekday(first) + 7) % 7 + (n - 1) * 7 }
const fixed = (m, d, long = 0) => y => [[dayOf(y, m, d), dayOf(y, m, d) + long]]
const moving = (list, long = 0) => y => inYear(list, y).map(n => [n, n + long])

/**
 * What a feast looks like.
 *   fall    what comes down: [drawing, share, colours]
 *   pile    what gathers on the covers and the boxes, `colours` for the ones that need some
 *   string  what hangs under the bar
 *   hat     what the owl of the logo wears
 */
const FESTIVE = ['#ff5c86', '#ffc62b', '#5fb8ff', '#7ad04a', '#b39cff', '#ff8c2b']
const LOOKS = {
  christmas: { scene: 'christmas', fall: [['flake', 5], ['crystal', 2]], pile: 'snow', extra: 'holly', string: 'lights', colours: ['#ff4b4b', '#ffc62b', '#4fb0ff', '#4fd06a', '#ff7fd0'], hat: 'santa' },
  winter: { scene: 'winter', fall: [['flake', 4], ['crystal', 3]], pile: 'snow', string: 'icicles', colours: ['#dff0ff'], hat: 'toque' },
  newyear: { scene: 'newyear', fall: [['confetti', 5, FESTIVE], ['spark', 3, ['#ffd86b', '#fff1c2']]], pile: 'confetti', string: 'lights', colours: ['#ffd86b', '#fff1c2', '#ffb347'], hat: 'party' },
  lunarnewyear: { scene: 'lunarnewyear', fall: [['petal', 5, ['#ffb3cd', '#ff8fb5']], ['spark', 2, ['#ffd86b']]], pile: 'fortune', string: 'lanterns', colours: ['#e8322f'], hat: 'silk' },
  valentine: { scene: 'valentine', fall: [['heart', 5, ['#ff5c86', '#ff8fb0', '#e8264f']], ['petal', 3, ['#ff9ab8', '#ffc3d8']]], pile: 'hearts', string: 'hearts', colours: ['#ff5c86', '#ffb3cd', '#e8264f'], hat: 'flowers' },
  holi: { scene: 'holi', fall: [['powder', 6, ['#ff4fa0', '#ffd02e', '#2fb8e8', '#7ad04a', '#a05ae8', '#ff8c2b']]], pile: 'powder', string: 'marigolds', colours: ['#ff9a1f', '#ffd02e'], hat: 'marigolds' },
  stpatrick: { scene: 'stpatrick', fall: [['clover', 5, ['#4fbf5a', '#7ad04a']], ['spark', 1, ['#ffd86b']]], pile: 'clovers', string: 'pennants', colours: ['#2f9a48', '#fffaf0', '#ff8c2b'], hat: 'leprechaun' },
  nowruz: { scene: 'nowruz', fall: [['petal', 4, ['#c9b3ff', '#ffc3d8', '#fff6fa']], ['blossom', 2, ['#c9b3ff', '#ffd6e6']]], pile: 'meadow', string: 'blossoms', colours: ['#c9b3ff', '#ffc3d8', '#fff6fa'], hat: 'flowers' },
  blossom: { scene: 'blossom', fall: [['petal', 6, ['#ffc3d8', '#ffb3cd', '#fff0f6']], ['blossom', 1, ['#ffc3d8']]], pile: 'petals', string: 'blossoms', colours: ['#ffc3d8', '#ffb3cd'], hat: 'flowers' },
  eid: { scene: 'eid', fall: [['star', 4, ['#ffd86b', '#fff1c2']], ['spark', 4, ['#ffe9a0', '#8fd0f5']]], pile: 'stars', string: 'moons', colours: ['#ffd05c', '#5fd0c0', '#b39cff'], hat: null },
  easter: { scene: 'easter', fall: [['petal', 5, ['#ffc3d8', '#ffe08a', '#bfe9ff', '#d5f5b8']], ['blossom', 1, ['#fff6fa']]], pile: 'eggs', string: 'eggs', colours: ['#8fd0f5', '#ffb3d1', '#ffd05c', '#a8e070'], hat: 'bunny' },
  bookday: { scene: 'bookday', fall: [['page', 5, ['#fff8e4']], ['spark', 2, ['#ffd86b']]], pile: 'pages', string: 'pages', colours: ['#fff8e4', '#ffe3a3'], hat: null },
  national: { fall: [['confetti', 6]], pile: 'confetti', string: 'pennants', hat: 'party' },
  tanabata: { scene: 'tanabata', fall: [['star', 4, ['#ffe08a', '#fff6d0']], ['strip', 2, ['#ff8fb0', '#5fd0e0', '#ffc62b', '#b39cff']]], pile: 'stars', string: 'strips', colours: ['#ff8fb0', '#5fd0e0', '#ffc62b', '#b39cff'], hat: null },
  moonfestival: { scene: 'moonfestival', fall: [['petal', 4, ['#ffd05c', '#ffe9a0']], ['spark', 3, ['#ffe9a0']]], pile: 'cakes', string: 'lanterns', colours: ['#ff8a1f'], hat: 'bunny' },
  halloween: { scene: 'halloween', fall: [['leaf', 5, ['#e8702a', '#8f6ff0', '#c9432a']], ['bat', 1, ['#7a52c0']]], pile: 'pumpkins', string: 'pumpkins', colours: ['#ff8c2b', '#8f6ff0'], hat: 'witch' },
  muertos: { scene: 'muertos', fall: [['petal', 6, ['#ff9a1f', '#ffb92e', '#ff7a12']]], pile: 'marigolds', string: 'papers', colours: ['#ff5c9a', '#5fd0e0', '#ffc62b', '#b39cff', '#ff8c2b'], hat: 'marigolds' },
  diwali: { scene: 'diwali', fall: [['petal', 4, ['#ff9a1f', '#ffb92e', '#ff6f9c']], ['spark', 4, ['#ffd86b', '#ffb347']]], pile: 'lamps', string: 'marigolds', colours: ['#ff9a1f', '#ffd02e'], hat: 'marigolds' },
  autumn: { scene: 'autumn', fall: [['leaf', 6, ['#e8702a', '#ffb52e', '#c9432a', '#b9772a']]], pile: 'leaves', string: 'leaves', colours: ['#e8702a', '#ffb52e', '#c9432a'], hat: 'toque' },
  hanukkah: { fall: [['spark', 4, ['#8fc7ff', '#ffe9a0']], ['star', 2, ['#bfe0ff', '#ffe9a0']]], pile: 'coins', string: 'lights', colours: ['#5fa8ff', '#fffaf0', '#ffd86b'], hat: null },
  kwanzaa: { fall: [['confetti', 4, ['#e02b34', '#2f9a48', '#ffc62b']], ['spark', 2, ['#ffd86b']]], pile: 'confetti', string: 'pennants', colours: ['#e02b34', '#26202e', '#2f9a48'], hat: null },
  birthday: { scene: 'birthday', fall: [['confetti', 5, FESTIVE], ['spark', 1, ['#ffd86b']]], pile: 'confetti', string: 'pennants', colours: FESTIVE, hat: 'party' },
}
const NATIONS = {
  qc: ['Fête nationale du Québec', 6, 24, ['#1d4fa8', '#ffffff', '#5fa8ff']], ca: ['Fête du Canada', 7, 1, ['#d52b1e', '#ffffff']], us: ['Fête nationale des États-Unis', 7, 4, ['#c9283a', '#ffffff', '#4a66b8']],
  mx: ['Fête nationale du Mexique', 9, 16, ['#1f9650', '#ffffff', '#d8323a']], br: ['Fête nationale du Brésil', 9, 7, ['#1f9a44', '#ffd62e', '#4a6ac8']], fr: ['Fête nationale française', 7, 14, ['#3a66c4', '#ffffff', '#e02b3c']],
  be: ['Fête nationale belge', 7, 21, ['#34303f', '#ffd02e', '#e02b3c']], ch: ['Fête nationale suisse', 8, 1, ['#d8232f', '#ffffff']], de: ['Fête nationale allemande', 10, 3, ['#34303f', '#dd2a2a', '#ffc62b']],
  es: ['Fête nationale espagnole', 10, 12, ['#d8232f', '#ffc62b']], it: ['Fête nationale italienne', 6, 2, ['#1f9650', '#ffffff', '#d8323a']], pt: ['Fête nationale portugaise', 6, 10, ['#1f7a3a', '#e0262f', '#ffd02e']],
  in: ["Fête de l'Indépendance de l'Inde", 8, 15, ['#ff9a35', '#ffffff', '#1f8a3a']],
}

/**
 * `home`: where it is one of the feasts of the place, shown with the days around it; '*' everywhere. Elsewhere it is greeted on its own day.
 * `only`: not proposed by itself elsewhere. `season`: a long one, off until somebody wants it, and which gives way to all the others.
 */
const FEASTS = [
  { id: 'newyear', name: 'Nouvel An', hello: 'Bonne année', on: fixed(12, 31, 1), before: 0, after: 1, home: '*' },
  { id: 'christmas-east', look: 'christmas', name: 'Noël orthodoxe', hello: 'Joyeux Noël', on: fixed(1, 7), before: 3, after: 1, home: ['ru'] },
  { id: 'lunarnewyear', name: 'Nouvel An lunaire', hello: 'Bonne année lunaire', on: moving(MOONS.lunar), before: 3, after: 4, home: ['asia'] },
  { id: 'valentine', name: 'Saint-Valentin', hello: 'Joyeuse Saint-Valentin', on: fixed(2, 14), before: 2, after: 0, home: '*' },
  { id: 'holi', name: 'Holi', hello: 'Joyeuse Holi', on: moving(MOONS.holi), before: 1, after: 0, home: ['in'] },
  { id: 'stpatrick', name: 'Saint-Patrick', hello: 'Joyeuse Saint-Patrick', on: fixed(3, 17), before: 1, after: 0, home: ['uk', 'us', 'ca', 'qc'] },
  { id: 'nowruz', name: 'Norouz', hello: 'Joyeux Norouz', on: moving(MOONS.nowruz), before: 2, after: 4, home: ['ir'] },
  { id: 'eid-fitr', look: 'eid', name: 'Aïd al-Fitr', hello: 'Aïd moubarak', on: moving(MOONS.fitr), before: 0, after: 2, home: ['ar'] },
  { id: 'eid-adha', look: 'eid', name: 'Aïd al-Adha', hello: 'Aïd moubarak', on: moving(MOONS.adha), before: 0, after: 3, home: ['ar'] },
  { id: 'easter', name: 'Pâques', hello: 'Joyeuses Pâques', on: y => [[easter(y), easter(y)]], before: 3, after: 1, home: '*' },
  { id: 'easter-east', look: 'easter', name: 'Pâques orthodoxes', hello: 'Joyeuses Pâques', on: y => [[easternEaster(y), easternEaster(y)]], before: 2, after: 1, home: ['ru'] },
  { id: 'bookday', name: 'Journée mondiale du livre', hello: 'Bonne journée du livre', on: fixed(4, 23), before: 0, after: 0, home: '*' },
  { id: 'tanabata', name: 'Tanabata', hello: 'Joyeux Tanabata', on: fixed(7, 7), before: 3, after: 0, home: ['jp'] },
  { id: 'moonfestival', name: 'Fête de la mi-automne', hello: 'Joyeuse fête de la mi-automne', on: moving(MOONS.moon), before: 2, after: 0, home: ['asia', 'jp'] },
  { id: 'thanksgiving', look: 'autumn', name: 'Action de grâce', hello: 'Joyeuse Action de grâce', on: (y, place) => { const n = place === 'us' ? nth(y, 11, 4, 4) : nth(y, 10, 2, 1); return [[n, n]] }, before: 3, after: 1, home: ['qc', 'ca', 'us'], only: true },
  { id: 'halloween', name: 'Halloween', hello: 'Joyeuse Halloween', on: fixed(10, 31), before: 10, after: 0, home: '*' },
  { id: 'muertos', name: 'Jour des morts', hello: 'Joyeux Jour des morts', on: fixed(11, 1, 1), before: 0, after: 0, home: ['mx'] },
  { id: 'diwali', name: 'Divali', hello: 'Joyeux Divali', on: moving(MOONS.diwali), before: 2, after: 2, home: ['in'] },
  { id: 'hanukkah', name: 'Hanoucca', hello: 'Joyeuse Hanoucca', on: moving(MOONS.hanukkah, 8), before: 0, after: 0, home: ['il'], nights: 8 },
  { id: 'christmas', name: 'Noël', hello: 'Joyeux Noël', on: fixed(12, 24, 1), before: 23, after: 5, home: '*' },
  { id: 'kwanzaa', name: 'Kwanzaa', hello: 'Joyeux Kwanzaa', on: y => [[dayOf(y, 12, 26), dayOf(y + 1, 1, 1)]], before: 0, after: 0, home: [], nights: 7 },
  ...Object.entries(NATIONS).map(([k, [name, m, d]]) => ({ id: `national-${k}`, look: 'national', scene: `national-${k}`, colours: NATIONS[k][3], name, hello: 'Bonne fête nationale', on: fixed(m, d), before: 1, after: 0, home: [k], only: true })),
  { id: 'winter', name: "Neige d'hiver", hello: 'Bon hiver', on: y => [[dayOf(y, 12, 21), dayOf(y + 1, 3, 10)]], before: 0, after: 0, season: true },
  { id: 'blossom', name: 'Cerisiers en fleurs', hello: 'Bon printemps', on: fixed(3, 25, 26), before: 0, after: 0, season: true },
  { id: 'autumn', name: "Feuilles d'automne", hello: 'Bel automne', on: fixed(9, 22, 50), before: 0, after: 0, season: true },
]
/** Looks that a date of one's own may take. */
const OWN_LOOKS = ['birthday', 'valentine', 'newyear', 'blossom', 'autumn', 'winter', 'bookday', 'tanabata']

const PLACES = {
  qc: 'Québec', ca: 'Canada', us: 'États-Unis', mx: 'Mexique', br: 'Brésil', fr: 'France', be: 'Belgique', ch: 'Suisse', de: 'Allemagne', es: 'Espagne', it: 'Italie', pt: 'Portugal',
  uk: 'Royaume-Uni et Irlande', ru: 'Russie', il: 'Israël', ar: 'Monde arabe', ir: 'Iran', in: 'Inde', asia: "Asie de l'Est", jp: 'Japon', none: 'Un autre pays',
}
const ZONES = {
  fr: 'Paris', be: 'Brussels', ch: 'Zurich', de: 'Berlin Busingen', es: 'Madrid Canary Ceuta', it: 'Rome', pt: 'Lisbon Madeira Azores', uk: 'London Dublin Belfast', ru: 'Moscow Samara Yekaterinburg Omsk Novosibirsk Krasnoyarsk Irkutsk Vladivostok Kaliningrad',
  il: 'Jerusalem Tel_Aviv', ir: 'Tehran', in: 'Kolkata Calcutta', jp: 'Tokyo', asia: 'Shanghai Hong_Kong Taipei Macau Singapore Seoul Ho_Chi_Minh Saigon',
  ar: 'Dubai Riyadh Cairo Casablanca Algiers Tunis Tripoli Beirut Amman Damascus Baghdad Kuwait Qatar Bahrain Muscat Aden Khartoum', br: 'Sao_Paulo Bahia Fortaleza Recife Manaus Belem Cuiaba Campo_Grande Porto_Velho Maceio',
  mx: 'Mexico_City Cancun Monterrey Tijuana Hermosillo Chihuahua Merida Mazatlan', ca: 'Toronto Montreal Vancouver Edmonton Winnipeg Halifax Regina St_Johns Moncton Thunder_Bay Whitehorse Yellowknife',
  us: 'New_York Chicago Denver Los_Angeles Phoenix Anchorage Detroit Boise Honolulu Indianapolis Louisville Adak Juneau',
}
/** The country of the browser, from its clock: nothing is asked and nothing is sent. */
function placeHere() {
  let zone = ''
  try { zone = Intl.DateTimeFormat().resolvedOptions().timeZone || '' } catch { /* none */ }
  const city = zone.split('/').pop()
  const [k = 'none'] = Object.entries(ZONES).find(([, names]) => names.split(' ').includes(city)) ?? []
  return k === 'ca' && (city === 'Montreal' || (city === 'Toronto' && (A.lang() === 'fr' || /^fr-ca/i.test(navigator.language)))) ? 'qc' : k
}

/** Everything a choice makes of the year: each feast with its look, whether it shows, and the days around it. */
function arrange(choice) {
  const place = PLACES[choice.place] ? choice.place : placeHere()
  const list = FEASTS.map(f => {
    const set = choice.feasts?.[f.id], home = f.home === '*' || !!f.home?.includes(place), mine = home || !!set
    return {
      ...f, look: f.look ?? f.id, home, mine, set: !!set,
      shown: set?.on ?? (home || (!f.only && !f.season && choice.world !== false)),
      before: set?.b ?? (home ? f.before : 0), after: set?.a ?? (home ? f.after : 0),
      days: y => f.on(y, place),
    }
  })
  for (const o of choice.own ?? []) list.push({
    id: o.id, name: o.name, own: true, look: OWN_LOOKS.includes(o.look) ? o.look : 'birthday', hello: null, mine: true, shown: o.on !== false, before: o.b ?? 0, after: o.a ?? 0,
    // The 29th of February falls on the 28th the other years.
    days: y => { const n = dayOf(y, o.m, o.d); return [[n, n].map(x => (dateOf(x).getUTCMonth() + 1 === o.m ? x : x - 1))] },
  })
  return { place, list }
}
/** The times a feast is around, from last year to next year. */
function windows(list, year) {
  const out = []
  for (const f of list) if (f.shown) for (const y of [year - 1, year, year + 1]) for (const [s, e] of f.days(y)) out.push({ f, s, e, from: s - f.before, to: e + f.after })
  return out
}
/** Two at a time: the day itself before the days around it, yours before those of elsewhere, the short ones before the long ones, the seasons last. */
function winner(all, day) {
  let best = null, rank = 9e9
  for (const w of all) {
    if (day < w.from || day > w.to) continue
    const r = (w.f.season ? 3 : !w.f.mine ? 2 : day >= w.s && day <= w.e ? 0 : 1) * 1e4 + (w.f.own ? 0 : 500) + (w.to - w.from)
    if (r < rank) { rank = r; best = w }
  }
  return best
}
/** What the next days bring: [{ f, from, to }], one after the other. */
function ahead(list, day, days = 370) {
  const all = windows(list, dateOf(day).getUTCFullYear()), out = []
  for (let n = day; n < day + days; n++) {
    const w = winner(all, n), l = out[out.length - 1]
    if (!w) continue
    if (l && l.w === w && l.to === n - 1) l.to = n
    else out.push({ w, f: w.f, from: n, to: n })
  }
  return out
}
/** The picture of a feast, today: the candles of Hanukkah and Kwanzaa are lit one more each evening. */
function sceneOf(f, day, start, hour = new Date().getHours()) {
  if (f.nights) {
    let n = start == null ? f.nights : day - start + 1
    if (f.id === 'hanukkah' && start != null && hour < 16) n--
    return `${f.id}-${Math.min(f.nights, Math.max(1, n))}`
  }
  return f.scene ?? LOOKS[f.look].scene
}
const lookOf = f => ({ ...LOOKS[f.look], ...(f.colours && { colours: f.colours }) })
