/*
 * Athenaeum Enhanced 1.4
 * For books, comics, audiobooks and podcasts:
 * who is here (here.js), the bell (bell.js), poster badges, keyboard shortcuts, random, hidden content, bookmarks, reviews, sleep timer, links.
 * Runs on window.Athenaeum (the plugin API of the web interface); ICONS comes from icons.js.
 */
(() => {
  'use strict'
  if (!window.Athenaeum || window.__athEnhanced) return
  window.__athEnhanced = true
  const A = window.Athenaeum.plugin('enhanced')
  const VERSION = '1.4.0'

  // ================================================================== text (French source, English below, the other languages in lang.js)

  const EN = {
    'Personnes connectées dans le menu du haut': 'People who are connected, in the top menu', '1 personne connectée': '1 person connected', '{n} personnes connectées': '{n} people connected',
    'En ce moment': 'Right now', 'vous': 'you', 'lit': 'reading', 'écoute': 'listening', 'en pause': 'paused', 'Lecture personnelle': 'Personal reading', 'Écoute personnelle': 'Personal listening', 'Podcast personnel': 'Personal podcast',
    'Le titre reste privé.': 'The title is kept private.', 'Parcourt la bibliothèque': 'Browsing the library', 'depuis {t}': 'for {t}', 'reste {t}': '{t} left', 'page {n} sur {t}': 'page {n} of {t}', '{n} en lecture': '{n} reading', '{n} à l\'écoute': '{n} listening',
    'Il n\'y a que vous pour l\'instant.': 'Only you are here for now.', 'Ce que les autres voient de vous': 'What the others see of you', 'Ce que je lis': 'What I read', 'Que je suis là': 'That I am here', 'Rien': 'Nothing',
    'Votre nom, et ce que vous lisez ou écoutez.': 'Your name, and what you read or listen to.', 'Votre nom, pas ce que vous lisez.': 'Your name, not what you read.', 'Vous n\'apparaissez pas dans leur liste.': 'You are not in their list.',
    'Cloche des nouveautés dans le menu du haut': 'Bell for what is new, in the top menu', 'Suivre': 'Follow', 'Suivie': 'Following', 'Ne plus suivre': 'Unfollow', 'Prévenez-moi des nouveautés': 'Tell me when something new comes in',
    'Vous serez prévenu ici des nouveautés.': 'The bell will tell you what is new.', 'Vous ne suivez plus cette série.': 'You no longer follow this series.', 'Alertes': 'Alerts', '1 alerte': '1 alert', '{n} alertes': '{n} alerts', 'Aucune alerte': 'No alerts',
    'Vous lisez en ce moment': 'You are in the middle of', 'Suivre la série': 'Follow the series', 'Ne plus suivre la série': 'Unfollow the series', 'Nouveau chapitre': 'New chapter', '{n} nouveaux chapitres': '{n} new chapters', 'Nouvel épisode': 'New episode', '{n} nouveaux épisodes': '{n} new episodes', 'Nouveau livre': 'New book', '{n} nouveaux livres': '{n} new books', 'Nouveau tome': 'New volume', '{n} nouveaux tomes': '{n} new volumes', 'Nouveau livre audio': 'New audiobook', '{n} nouveaux livres audio': '{n} new audiobooks',
    'Pour l\'administrateur': 'For the administrator', 'Nouveautés': 'What is new', 'Marquer comme vu': 'Mark as seen', '{name} : compte bloqué après 5 erreurs': '{name}: account locked after 5 mistakes', '{name} : {n} mauvais mots de passe': '{name}: {n} wrong passwords', '{n} essais avec un nom inconnu': '{n} tries with an unknown name',
    'Athenaeum Server {v} est sorti': 'Athenaeum Server {v} is out', '{name} {v} est prêt à installer': '{name} {v} is ready to install', 'à l\'instant': 'just now', 'Rien de nouveau pour l\'instant.': 'Nothing new for now.',
    'Suivez une série ou un podcast avec la cloche de sa page : ses nouveautés arriveront ici.': 'Follow a series or a podcast with the bell on its page: what is new will come here.', 'Séries suivies ({n})': 'Followed series ({n})',
    'Rechercher': 'Search', 'Accueil': 'Home', 'Tableau de bord (admin)': 'Dashboard (admin)', 'Au hasard': 'Random',
    'Panneau Enhanced': 'Enhanced panel', 'Lecture / pause': 'Play / pause', 'Reculer de 10 s': 'Back 10 s', 'Avancer de 10 s': 'Forward 10 s',
    'Reculer de 30 s': 'Back 30 s', 'Avancer de 30 s': 'Forward 30 s', 'Plus vite': 'Faster', 'Moins vite': 'Slower', 'Vitesse normale': 'Normal speed',
    'Chapitre suivant': 'Next chapter', 'Chapitre précédent': 'Previous chapter', 'Couper / remettre le son': 'Mute / unmute',
    'Signet à ce moment': 'Bookmark this moment', 'Revenir où vous étiez': 'Jump back to where you were', 'Minuterie de sommeil': 'Sleep timer',
    'Aller à 0–90 %': 'Jump to 0–90%', 'Signet sur cette page': 'Bookmark this page', 'Navigation': 'Browsing', 'Lecteur audio': 'Audio player',
    'Lecture': 'Reading', 'Raccourcis': 'Shortcuts', 'Affiches': 'Posters', 'Pages': 'Pages', 'Écoute': 'Listening', 'Masqués': 'Hidden',
    'Signets': 'Bookmarks', 'À propos': 'About', 'Fermer': 'Close', 'Désactiver les raccourcis clavier': 'Disable keyboard shortcuts',
    'Cliquez sur une touche pour la changer, puis appuyez sur la nouvelle. Retour arrière : touche par défaut. Suppr : désactiver. Échap : annuler.':
      'Click a key to change it, then press the new one. Backspace: default key. Delete: disable. Escape: cancel.',
    'Appuyez sur une touche…': 'Press a key…', 'désactivé': 'disabled', 'Pastilles sur les affiches': 'Poster badges',
    'Format (EPUB, CBZ, M4B…)': 'Format (EPUB, CBZ, M4B…)', 'Nouveau': 'New', 'Lu': 'Read', 'Tomes non lus': 'Unread volumes', 'Genres': 'Genres',
    'Langue': 'Language', 'Statut': 'Status', 'Note': 'Rating', 'Âge': 'Age rating', 'Remplacer les pastilles d\'origine (nombre, lu)': 'Replace the built-in badges (count, read)',
    'Genres affichés': 'Genres shown', '« Nouveau » pendant (jours)': '“New” for (days)', 'Haut gauche': 'Top left', 'Haut droite': 'Top right',
    'Bas gauche': 'Bottom left', 'Bas droite': 'Bottom right', 'Pages des séries et des livres': 'Series and book pages',
    'Infos de fichier et temps de lecture': 'File info and reading time', 'Heure de fin d\'écoute': 'Listening end time',
    'Liens de recherche': 'Search links', 'Où le trouver': 'Where to find it', 'Région': 'Region', 'Avis des utilisateurs': 'User reviews',
    'Pause quand l\'onglet est caché': 'Pause when the tab is hidden', 'Reprendre au retour sur l\'onglet': 'Resume when back on the tab',
    'Passer le début des épisodes de podcast (secondes)': 'Skip the start of podcast episodes (seconds)', 'Bouton Au hasard dans le menu du haut': 'Random button in the top menu',
    'Au hasard : bibliothèque ouverte seulement': 'Random: open library only', 'Au hasard : seulement les séries non lues': 'Random: unread series only',
    'Masquer aussi dans': 'Also hide in', 'les bibliothèques': 'libraries', 'l\'accueil (rangées, Continuer)': 'home (rows, Continue)', 'la recherche': 'search',
    'Aucune série masquée.': 'No hidden series.', 'Réafficher': 'Show again', 'Retirés de « Continuer »': 'Removed from “Continue”',
    'Ils reviennent dès que vous reprenez la lecture.': 'They come back as soon as you resume reading.', 'Aucun signet. Touche B pendant l\'écoute ou la lecture.': 'No bookmarks. Press B while listening or reading.',
    'Ouvrir': 'Open', 'Renommer': 'Rename', 'Supprimer': 'Delete', 'Nouveau nom du signet': 'New bookmark name',
    'Pour les livres, BD, livres audio et podcasts.': 'For books, comics, audiobooks and podcasts.',
    'Réglages par défaut : Administration › Plugins › Athenaeum Enhanced. Vos choix ici ne valent que pour vous et vous suivent sur tous vos appareils.':
      'Defaults: Administration › Plugins › Athenaeum Enhanced. Your choices here are yours only and follow you on every device.',
    'Revenir aux réglages par défaut': 'Back to the default settings', 'Réglages remis par défaut.': 'Settings reset.',
    'Aucune série à tirer.': 'No series to pick from.', 'Tout est déjà lu ici !': 'Everything here is already read!',
    'Retirer de Continuer': 'Remove from Continue', 'Retiré de Continuer.': 'Removed from Continue.', 'Le serveur ne répond pas.': 'The server does not answer.', 'Masquer': 'Hide', 'Ne plus masquer': 'Unhide',
    'Série masquée.': 'Series hidden.', 'Série réaffichée.': 'Series shown again.', 'Signet ajouté : {label}': 'Bookmark added: {label}',
    'Page {n}': 'Page {n}', 'Retour à {t}': 'Back to {t}', 'Vitesse {r}×': 'Speed {r}×', 'Son coupé': 'Muted', 'Son remis': 'Sound on',
    'Minuterie : {n} min': 'Sleep timer: {n} min', 'Minuterie : fin du chapitre': 'Sleep timer: end of chapter', 'Minuterie désactivée': 'Sleep timer off',
    'Bonne nuit : lecture en pause.': 'Good night: playback paused.', 'Formats': 'Formats', 'Taille': 'Size', 'Temps de lecture estimé': 'Estimated reading time',
    'Reste à écouter': 'Left to listen', 'Fini vers': 'Done around', 'Fin à {time}': 'Ends at {time}', 'à {r}×': 'at {r}×', 'Dernière lecture': 'Last read',
    'Fichiers audio': 'Audio files', 'Rechercher sur': 'Search on', 'Liens': 'Links', 'Avis': 'Reviews', 'Votre avis': 'Your review',
    'Moyenne {avg} sur {n} avis': 'Average {avg} from {n} reviews', 'Pas encore d\'avis.': 'No review yet.', 'Votre commentaire (facultatif)': 'Your comment (optional)',
    'Publier': 'Post', 'Retirer mon avis': 'Remove my review', 'Avis enregistré.': 'Review saved.', 'Choisissez une note.': 'Pick a rating.',
    'Signets de cette série': 'Bookmarks in this series', 'Signets': 'Bookmarks', 'Rien à mettre en signet ici.': 'Nothing to bookmark here.',
    'Terminée': 'Ended', 'En cours': 'Ongoing', 'En pause': 'On hiatus', 'Annulée': 'Cancelled', 'NOUVEAU': 'NEW',
    '{n} non lus sur {t}': '{n} unread of {t}', '{n} tomes': '{n} volumes', 'Raccourcis clavier': 'Keyboard shortcuts',
    'Liens personnalisés': 'Custom links', 'Signet': 'Bookmark', 'Supprimer cet avis': 'Delete this review', 'Moi': 'Me',
    'Version {v}': 'Version {v}', 'environ {t}': 'about {t}', 'h': 'h', 'min': 'min', 'Positions': 'Positions',
    'Verre des pastilles': 'Glass of the badges', 'Vitrail': 'Stained glass', 'Cristal fumé': 'Smoked crystal', 'Émail': 'Enamel', 'Taille des pastilles': 'Size of the badges', 'Reflet quand on pointe une affiche': 'A glint when a poster is pointed at',

  }
  const tr = (s, vars) => {
    const l = A.lang()
    let r = l === 'fr' ? s : LANGS[l]?.[s] ?? EN[s] ?? s
    if (vars) for (const k of Object.keys(vars)) r = r.split(`{${k}}`).join(String(vars[k]))
    return r
  }
  const locale = () => A.locale?.() ?? (A.lang() === 'fr' ? 'fr-CA' : 'en-CA')
  const icon = n => ICONS[n] || ''
  const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c])
  const fold = s => String(s ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
  const q = s => encodeURIComponent(s ?? '')
  // Servers before 2.0 send their dates in universal time without saying so.
  const time = s => Date.parse(/(Z|[+-]\d\d:?\d\d)$/.test(s) ? s : `${s}Z`)

  // ================================================================== settings: admin defaults, then the user's own

  let admin = {}
  const DEFAULTS = {
    'tags.format': true, 'tags.genre': true, 'tags.language': true, 'tags.rating': true, 'tags.age': true, 'tags.status': false, 'tags.count': true,
    'tags.new': true, 'tags.newDays': 14, 'tags.read': true, 'tags.genreMax': 3, 'tags.replaceBuiltIn': true, 'tags.look': 'glass', 'tags.size': 100, 'tags.glint': true,
    'pos.format': 'tl', 'pos.new': 'tl', 'pos.read': 'tl', 'pos.genre': 'tr', 'pos.count': 'tr', 'pos.language': 'bl', 'pos.status': 'bl', 'pos.rating': 'br', 'pos.age': 'br',
    'here.button': true, 'bell.button': true, 'random.button': true, 'random.scope': 'current', 'random.unread': false,
    'details.fileInfo': true, 'details.endTime': true, 'details.links': true, 'details.elsewhere': true, 'details.region': 'CA', 'reviews.enabled': true,
    'links.custom': '', 'links.customAdminOnly': true, 'shortcuts.enabled': true,
    'hidden.library': true, 'hidden.home': true, 'hidden.search': false,
    'playback.autoPause': false, 'playback.autoResume': false, 'playback.podcastSkip': 0,
  }
  const json = (k, d) => { try { return JSON.parse(A.prefs.get(k) || '') ?? d } catch { return d } }
  let mine = json('settings', {})
  const parse = (v, d) => (typeof d === 'boolean' ? v === true || v === 'true' : typeof d === 'number' ? (Number(v) || 0) : v)
  function get(key) {
    if (mine[key] !== undefined) return mine[key]
    if (admin[key] !== undefined && admin[key] !== '') return parse(admin[key], DEFAULTS[key])
    return DEFAULTS[key]
  }
  function set(key, value) {
    if (value === undefined) delete mine[key]; else mine[key] = value
    A.prefs.set('settings', JSON.stringify(mine))
    apply()
  }

  // ================================================================== formats, genres, languages

  const FORMATS = {
    epub: ['EPUB', '#10b981'], pdf: ['PDF', '#ef4444'], cbz: ['CBZ', '#8b5cf6'], cbr: ['CBR', '#a855f7'], cb7: ['CB7', '#a855f7'],
    zip: ['ZIP', '#8b5cf6'], rar: ['RAR', '#a855f7'], folder: ['IMG', '#64748b'], m4b: ['M4B', '#f97316'], mp3: ['MP3', '#3b82f6'],
    m4a: ['M4A', '#14b8a6'], aac: ['AAC', '#14b8a6'], flac: ['FLAC', '#eab308'], ogg: ['OGG', '#64748b'], opus: ['OPUS', '#64748b'], audio: ['AUDIO', '#3b82f6'], mobi: ['MOBI', '#22c55e'], azw3: ['AZW3', '#22c55e'],
  }
  const ext = name => { const m = /\.([a-z0-9]+)$/i.exec(name || ''); return m ? m[1].toLowerCase() : 'folder' }

  const GENRES = [
    [/science.?fiction|sci.?fi|cyberpunk|dystop|space ?opera|anticipation/, 'rocket'],
    [/fantas|merveilleux|heroic|sword and sorcery/, 'wand-sparkles'],
    [/super.?hero/, 'zap'],
    [/horreur|horror|epouvante|gore/, 'ghost'],
    [/thriller|suspense/, 'skull'],
    [/myst|polic|detective|enquete|crime|noir|whodunit/, 'search'],
    [/romance|romanti|amour|love|shojo|shoujo|josei|boys.?love|yuri/, 'heart'],
    [/comed|humou?r|parod|gag/, 'smile'],
    [/surnaturel|supernatural|paranormal|vampire|occult|magie|magic|sorcel/, 'moon-star'],
    [/mecha|robot/, 'bot'],
    [/guerre|war|milita/, 'shield'],
    [/aventure|adventure|voyage|travel|western/, 'compass'],
    [/action|combat|martial|shonen|shounen|seinen/, 'swords'],
    [/drame|drama|tragedi/, 'drama'],
    [/histo|period/, 'landmark'],
    [/biograph|memoir|memoire|autobiograph|true story/, 'user-round'],
    [/psycholog|developpement personnel|self.?help|mental/, 'brain'],
    [/business|economi|financ|management|entrepren/, 'briefcase'],
    [/science|physi|chimi|math|technolog|informatique|computing/, 'atom'],
    [/jeunesse|enfant|children|kids|juvenile|young adult/, 'baby'],
    [/sport/, 'trophy'],
    [/musique|music|idol/, 'music'],
    [/slice of life|tranche de vie|quotidien|iyashikei/, 'coffee'],
    [/cuisine|cooking|gastronom|food|gourmet/, 'utensils'],
    [/ecole|school|scolaire|education|etudiant/, 'graduation-cap'],
    [/nature|animal|ecolog/, 'cat'],
    [/poesie|poetry|poem|litterature|literary|classique|classic/, 'feather'],
    [/jeu|game|isekai|virtual/, 'gamepad-2'],
    [/politi|droit|law|justice|societ/, 'scale'],
    [/medic|sante|health|medical/, 'heart-pulse'],
    [/philosoph|essai|essay|religion|spiritu/, 'lightbulb'],
    [/art|design|photo|dessin/, 'palette'],
  ]
  function genreIcon(g) {
    const f = fold(g)
    for (const [re, name] of GENRES) if (name && re.test(f)) return name
    return 'tag'
  }

  // The colour of each drawing.
  const TINTS = {
    rocket: '#38bdf8', 'wand-sparkles': '#a78bfa', zap: '#facc15', ghost: '#a78bfa', skull: '#fb7185', search: '#fbbf24', heart: '#f472b6', smile: '#fbbf24', 'moon-star': '#818cf8', bot: '#22d3ee',
    shield: '#94a3b8', compass: '#34d399', swords: '#fb7185', drama: '#c084fc', landmark: '#dba97a', 'user-round': '#7dd3fc', brain: '#f0abfc', briefcase: '#7dd3fc', atom: '#2dd4bf', baby: '#fda4af',
    trophy: '#fcd34d', music: '#e879f9', coffee: '#d9a679', utensils: '#fb923c', 'graduation-cap': '#60a5fa', cat: '#86efac', feather: '#fde047', 'gamepad-2': '#4ade80', scale: '#cbd5e1', 'heart-pulse': '#f87171',
    lightbulb: '#fde047', palette: '#f9a8d4', tag: '#cbd5e1',
  }

  const CODES = {
    fr: /^(fr|fre|fra|french|francais)/, en: /^(en|eng|english|anglais)/, ja: /^(ja|jp|jpn|japanese|japonais)/, es: /^(es|spa|spanish|espagnol)/,
    de: /^(de|ger|deu|german|allemand)/, it: /^(it|ita|italian|italien)/, ko: /^(ko|kor|korean|coreen)/, zh: /^(zh|chi|zho|chinese|chinois)/,
    pt: /^(pt|por|portuguese|portugais)/, nl: /^(nl|dut|nld|dutch|neerlandais)/, ru: /^(ru|rus|russian|russe)/, pl: /^(pl|pol|polish|polonais)/,
  }
  function langCode(l) {
    if (!l) return null
    const f = fold(String(l).split(/[,;/]/)[0].trim())
    for (const [code, re] of Object.entries(CODES)) if (re.test(f)) return code.toUpperCase()
    return f.length >= 2 ? f.slice(0, 2).toUpperCase() : null
  }
  const STATUS = { ended: ['Terminée', '#10b981'], completed: ['Terminée', '#10b981'], ongoing: ['En cours', '#3b82f6'], hiatus: ['En pause', '#f59e0b'], cancelled: ['Annulée', '#ef4444'] }
  const adult = a => /adult|mature|erotic|porn|hentai|\bx\s*18|\br-?\s*18|18\s*\+|^x$|^18$/i.test(a || '')
  // A podcast marked "explicit" swears: it is not for adults only.
  const ageText = a => (adult(a) ? '18+' : /explicit/i.test(a) ? 'E' : String(a).slice(0, 6))

  // ================================================================== poster badges

  function badges(card) {
    if (card.context === 'continue' || card.context === 'upNext') return null
    const out = []
    const pos = k => get(`pos.${k}`)
    const series = card.type === 'series'
    if (get('tags.new') && Date.now() - time(card.addedAt) < get('tags.newDays') * 86400000)
      out.push({ pos: pos('new'), text: tr('NOUVEAU'), bg: 'var(--accent)', color: '#000', order: 0 })
    if (get('tags.read') && get('tags.replaceBuiltIn')) {
      const done = series ? card.readPercent >= 0.999 : !!card.progress?.finished
      if (done) out.push({ pos: pos('read'), icon: icon('check'), title: tr('Lu'), bg: 'var(--accent)', color: '#000', order: 1 })
    }
    if (get('tags.format')) {
      // A book in a folder: pictures, or the tracks of an audiobook.
      const own = card.format === 'imageFolder' ? 'folder' : ext(card.fileName)
      const list = series ? (card.formats ?? []) : [card.format === 'audio' && !FORMATS[own] || card.format === 'audio' && own === 'folder' ? 'audio' : own]
      const known = [...new Set(list)].map(f => FORMATS[f] ?? [f.toUpperCase(), '#4a5568'])
      if (known.length) out.push({ pos: pos('format'), text: known.map(k => k[0]).join('/'), bg: known[0][1], order: 2 })
    }
    if (series && get('tags.count') && get('tags.replaceBuiltIn') && card.itemCount > 1) {
      const unread = Math.max(0, card.itemCount - (card.finished ?? 0))
      if (unread > 0) out.push({ pos: pos('count'), text: String(card.finished ? unread : card.itemCount), title: card.finished ? tr('{n} non lus sur {t}', { n: unread, t: card.itemCount }) : tr('{n} tomes', { n: card.itemCount }), order: 3 })
    }
    // Series and books alike; the name slides out of the icon while the card is pointed at (server 1.6.1).
    if (get('tags.genre') && card.genres) {
      card.genres.split(',').map(g => g.trim()).filter(Boolean).slice(0, get('tags.genreMax'))
        .forEach((g, i) => { const name = genreIcon(g); out.push({ pos: pos('genre'), icon: icon(name), tint: TINTS[name] ?? TINTS.tag, label: g, title: g, order: 10 + i }) })
    }
    if (series && get('tags.language')) {
      const code = langCode(card.language)
      if (code) out.push({ pos: pos('language'), text: code, title: card.language, order: 20 })
    }
    if (series && get('tags.status') && card.status && STATUS[card.status]) {
      const [label, bg] = STATUS[card.status]
      out.push({ pos: pos('status'), text: tr(label), bg, order: 21 })
    }
    if (series && get('tags.rating') && card.rating != null && card.rating > 0)
      out.push({ pos: pos('rating'), icon: icon('star'), text: Number(card.rating).toFixed(1), tint: '#f59e0b', className: 'ae-rating', title: tr('Note'), order: 30 })
    if (series && get('tags.age') && card.ageRating) {
      const a = adult(card.ageRating)
      out.push({ pos: pos('age'), text: ageText(card.ageRating), bg: a ? '#e11d48' : undefined, title: card.ageRating, order: 31 })
    }
    if (!series && card.format === 'audio' && card.duration > 0)
      out.push({ pos: 'br', text: hours(card.duration), order: 32 })
    return out
  }

  // ================================================================== hidden content

  const hiddenList = () => json('hidden', [])
  // What was taken out of "Continue". Since 3.0.3 the server knows it; before, it was a choice of the person like the others.
  const contHidden = () => json('continueHidden', [])
  let aside = null
  const gone = new Map()
  const asideName = c => (c.item.title ?? c.item.numberLabel ? [c.alone ? null : c.seriesName, c.item.title ?? c.item.numberLabel].filter(Boolean).join(' · ') : c.seriesName ?? c.item.fileName)
  async function loadAside() {
    try { aside = await A.api.get('api/me/aside') } catch { return }
    const old = contHidden()
    if (!old.length) return
    // Those that were out before go on the server, unless they were read since.
    try {
      const at = await A.api.get(`api/me/progress?ids=${old.map(h => Number(h.id)).join()}`)
      for (const h of old) if (at[h.id] && !at[h.id].finished && time(at[h.id].updatedAt) <= (h.seen ?? time(h.at))) await A.api.put(`api/items/${Number(h.id)}/aside`, {})
      A.prefs.set('continueHidden', '[]'); aside = await A.api.get('api/me/aside'); A.reload?.()
    } catch (e) { console.warn('[Enhanced] continue', e) }
  }
  async function setAside(id, out, seen) {
    if (out) gone.set(id, seen); else gone.delete(id)
    A.refresh()
    try { await (out ? A.api.put(`api/items/${id}/aside`, {}) : A.api.del(`api/items/${id}/aside`)); aside = await A.api.get('api/me/aside'); A.reload?.(); return true }
    catch { gone.delete(id); A.refresh(); A.toast(tr('Le serveur ne répond pas.')); return false }
  }
  const isHidden = sid => hiddenList().some(h => h.id === sid)
  function setHidden(series, hide) {
    const list = hiddenList().filter(h => h.id !== series.id)
    if (hide) list.push({ id: series.id, name: series.name, cover: series.cover ?? null, at: new Date().toISOString() })
    A.prefs.set('hidden', JSON.stringify(list)); A.refresh()
  }
  function filter(card) {
    const sid = card.type === 'series' ? card.id : card.seriesId
    if (card.context === 'continue') {
      if (gone.has(card.id) && (!card.progress || time(card.progress.updatedAt) <= gone.get(card.id))) return false
      const h = contHidden().find(x => x.id === card.id)
      // Hidden until it is read or listened to again. The last reading is compared with itself, not with the clock of this device.
      if (h && (!card.progress || time(card.progress.updatedAt) <= (h.seen ?? time(h.at)))) return false
    }
    if (!isHidden(sid)) return true
    switch (card.context) {
      case 'library': return !get('hidden.library')
      case 'search': return !get('hidden.search')
      case 'home': case 'continue': case 'upNext': return !get('hidden.home')
      default: return true
    }
  }
  function cardActions(card) {
    if (card.context !== 'continue') return null
    return [{
      label: tr('Retirer de Continuer'), icon: icon('x'), run: async () => {
        if (aside) { if (await setAside(card.id, true, card.progress ? time(card.progress.updatedAt) : Date.now())) A.toast(tr('Retiré de Continuer.')); return }
        const list = contHidden().filter(x => x.id !== card.id)
        list.push({ id: card.id, name: card.seriesName ? `${card.seriesName} · ${card.title ?? card.numberLabel ?? ''}` : card.title ?? card.fileName, at: new Date().toISOString(), seen: card.progress ? time(card.progress.updatedAt) : Date.now() })
        A.prefs.set('continueHidden', JSON.stringify(list)); A.refresh(); A.toast(tr('Retiré de Continuer.'))
      },
    }]
  }

  // ================================================================== random

  async function random() {
    try {
      const libs = (await A.api.get('api/libraries')).filter(x => !x.hidden).map(x => x.library).filter(l => l.seriesCount > 0)
      let pool = libs
      const m = /^\/library\/(\d+)/.exec(A.path())
      if (get('random.scope') === 'current' && m) pool = libs.filter(l => l.id === Number(m[1]))
      if (!pool.length) { A.toast(tr('Aucune série à tirer.')); return }
      let r = Math.random() * pool.reduce((a, l) => a + l.seriesCount, 0), lib = pool[0]
      for (const l of pool) { r -= l.seriesCount; if (r < 0) { lib = l; break } }
      const unread = get('random.unread')
      const page = await A.api.get(`api/libraries/${lib.id}/series?sort=random&limit=${unread ? 40 : 6}`)
      const s = page.items.find(x => !isHidden(x.id) && (!unread || (x.readPercent ?? 0) < 0.999))
      if (!s) { A.toast(tr('Tout est déjà lu ici !')); return }
      A.navigate(`/series/${s.id}`)
    } catch (e) { console.warn('[Enhanced] random', e) }
  }

  // ================================================================== bookmarks

  let bookmarks = []
  async function loadBookmarks() {
    try { bookmarks = await A.api.get('api/plugins/enhanced/bookmarks') } catch { bookmarks = [] }
    A.refresh()
  }
  async function addBookmark() {
    const p = A.player.state()
    const r = A.reader.state()
    let body = null
    if (A.path().startsWith('/read/') && r) {
      body = r.format === 'epub'
        ? { itemId: r.itemId, seriesId: r.seriesId, type: 'epub', cfi: r.locator, percent: r.percent, label: `${Math.round(r.percent * 100)} %` }
        : { itemId: r.itemId, seriesId: r.seriesId, type: 'page', page: r.page, percent: r.percent, label: tr('Page {n}', { n: r.page + 1 }) }
    } else if (p && p.itemId) {
      const ch = [...p.chapters].reverse().find(c => c.start <= p.position + 0.5)
      body = { itemId: p.itemId, seriesId: p.seriesId, type: 'audio', time: Math.floor(p.position), title: p.title, kind: p.kind,
        label: ch ? `${ch.title} · ${clock(p.position)}` : clock(p.position) }
    }
    if (!body) { A.toast(tr('Rien à mettre en signet ici.')); return }
    try {
      const info = await A.api.get(`api/items/${body.itemId}`)
      body.title = body.title ?? (info.card.title || info.card.numberLabel || info.card.fileName)
      body.seriesName = info.seriesName; body.kind = info.kind
    } catch { /* names are a nicety */ }
    const saved = await A.api.post('api/plugins/enhanced/bookmarks', body)
    bookmarks.push(saved); A.refresh()
    A.toast(tr('Signet ajouté : {label}', { label: saved.label ?? '' }))
  }
  function openBookmark(b) {
    if (b.type === 'audio') void A.player.playItem(b.itemId, b.time ?? 0)
    else if (b.type === 'epub') A.navigate(`/read/${b.itemId}?cfi=${q(b.cfi)}`)
    else A.navigate(`/read/${b.itemId}?page=${(b.page ?? 0) + 1}`)
  }
  async function renameBookmark(b) {
    const label = prompt(tr('Nouveau nom du signet'), b.label ?? '')
    if (label == null) return
    await A.api.put(`api/plugins/enhanced/bookmarks/${b.id}`, { label })
    b.label = label; A.refresh()
  }
  async function deleteBookmark(b) {
    await A.api.del(`api/plugins/enhanced/bookmarks/${b.id}`)
    bookmarks = bookmarks.filter(x => x.id !== b.id); A.refresh()
  }

  // ================================================================== player helpers: seek memory, speed, sleep timer

  let lastPos = null, lastJumpFrom = null
  function seekTo(s) {
    const p = A.player.state()
    if (!p?.itemId) return
    lastJumpFrom = p.position
    A.player.seek(Math.max(0, Math.min(s, p.duration - 1)))
  }
  const seekBy = d => { const p = A.player.state(); if (p?.itemId) seekTo(p.position + d) }
  function speed(delta) {
    const p = A.player.state(); if (!p?.itemId) return
    const r = delta === 0 ? 1 : Math.round(Math.min(3, Math.max(0.5, p.rate + delta)) * 100) / 100
    A.player.setRate(r); A.toast(tr('Vitesse {r}×', { r }))
  }
  let volumeBeforeMute = 1
  function mute() {
    const p = A.player.state(); if (!p?.itemId) return
    if (p.volume > 0) { volumeBeforeMute = p.volume; A.player.setVolume(0); A.toast(tr('Son coupé')) }
    else { A.player.setVolume(volumeBeforeMute || 1); A.toast(tr('Son remis')) }
  }
  function chapter(dir) {
    const p = A.player.state(); if (!p?.itemId || !p.chapters.length) return
    const i = p.chapters.findLastIndex(c => c.start <= p.position + 0.5)
    // Back once to the start of the chapter, twice to the previous one.
    const target = dir > 0 ? p.chapters[i + 1] : (p.position - (p.chapters[i]?.start ?? 0) > 3 ? p.chapters[i] : p.chapters[i - 1])
    if (target) seekTo(target.start)
  }

  const SLEEP_STEPS = [0, 15, 30, 45, 60, -1]
  let sleep = { step: 0, until: 0, timer: 0, fading: false }
  function cycleSleep() {
    sleep.step = (sleep.step + 1) % SLEEP_STEPS.length
    clearTimeout(sleep.timer)
    const v = SLEEP_STEPS[sleep.step]
    if (v === 0) { sleep.until = 0; A.toast(tr('Minuterie désactivée')) }
    else if (v === -1) { sleep.until = -1; A.toast(tr('Minuterie : fin du chapitre')) }
    else {
      sleep.until = Date.now() + v * 60000
      sleep.timer = setTimeout(goodNight, v * 60000)
      A.toast(tr('Minuterie : {n} min', { n: v }))
    }
  }
  function goodNight() {
    const p = A.player.state()
    sleep = { step: 0, until: 0, timer: 0, fading: false }
    if (!p?.playing) return
    // Fade out over 8 s, pause, then put the volume back for next time.
    const start = p.volume, steps = 16
    let n = 0
    const tick = setInterval(() => {
      n++
      A.player.setVolume(start * (1 - n / steps))
      if (n >= steps) { clearInterval(tick); A.player.pause(); A.player.setVolume(start); A.toast(tr('Bonne nuit : lecture en pause.'), 'info', 5000) }
    }, 500)
  }

  // ================================================================== shortcuts

  const SHORTCUTS = [
    { id: 'search', keys: '/', scope: 'browse', group: 'Navigation', label: 'Rechercher', run: () => window.dispatchEvent(new Event('ath:open-search')) },
    { id: 'home', keys: 'Shift+H', scope: 'browse', group: 'Navigation', label: 'Accueil', run: () => A.navigate('/') },
    { id: 'dashboard', keys: 'D', scope: 'browse', group: 'Navigation', label: 'Tableau de bord (admin)', run: () => { if (!A.me()?.isAdmin) return false; A.navigate('/admin') } },
    { id: 'random', keys: 'R', scope: 'browse', group: 'Navigation', label: 'Au hasard', run: () => void random() },
    { id: 'panel', keys: '?', scope: 'any', group: 'Navigation', label: 'Panneau Enhanced', run: () => openPanel() },
    { id: 'play', keys: 'K', scope: 'player', group: 'Lecteur audio', label: 'Lecture / pause', run: () => A.player.toggle() },
    { id: 'back10', keys: 'ArrowLeft', scope: 'player', group: 'Lecteur audio', label: 'Reculer de 10 s', run: () => seekBy(-10) },
    { id: 'fwd10', keys: 'ArrowRight', scope: 'player', group: 'Lecteur audio', label: 'Avancer de 10 s', run: () => seekBy(10) },
    { id: 'back30', keys: 'J', scope: 'player', group: 'Lecteur audio', label: 'Reculer de 30 s', run: () => seekBy(-30) },
    { id: 'fwd30', keys: 'L', scope: 'player', group: 'Lecteur audio', label: 'Avancer de 30 s', run: () => seekBy(30) },
    { id: 'faster', keys: '+', scope: 'player', group: 'Lecteur audio', label: 'Plus vite', run: () => speed(0.1) },
    { id: 'slower', keys: '-', scope: 'player', group: 'Lecteur audio', label: 'Moins vite', run: () => speed(-0.1) },
    { id: 'normal', keys: '=', scope: 'player', group: 'Lecteur audio', label: 'Vitesse normale', run: () => speed(0) },
    { id: 'nextChapter', keys: 'N', scope: 'player', group: 'Lecteur audio', label: 'Chapitre suivant', run: () => chapter(1) },
    { id: 'prevChapter', keys: 'Shift+N', scope: 'player', group: 'Lecteur audio', label: 'Chapitre précédent', run: () => chapter(-1) },
    { id: 'mute', keys: 'M', scope: 'player', group: 'Lecteur audio', label: 'Couper / remettre le son', run: () => mute() },
    { id: 'bookmark', keys: 'B', scope: 'player', group: 'Lecteur audio', label: 'Signet à ce moment', run: () => void addBookmark() },
    { id: 'jumpBack', keys: 'Z', scope: 'player', group: 'Lecteur audio', label: 'Revenir où vous étiez', run: () => {
      if (lastJumpFrom == null) return
      const back = lastJumpFrom; seekTo(back); A.toast(tr('Retour à {t}', { t: clock(back) }))
    } },
    { id: 'sleep', keys: 'T', scope: 'player', group: 'Lecteur audio', label: 'Minuterie de sommeil', run: () => cycleSleep() },
    { id: 'readerBookmark', keys: 'B', scope: 'reader', group: 'Lecture', label: 'Signet sur cette page', run: () => void addBookmark() },
  ]
  const keyFor = s => { const k = get('keys')?.[s.id]; return k === undefined ? s.keys : k }
  function registerShortcuts() {
    if (!get('shortcuts.enabled')) { A.shortcuts.register('main', []); return }
    const list = SHORTCUTS.map(s => ({ ...s, keys: keyFor(s), label: tr(s.label) })).filter(s => s.keys)
    // 0–9: jump to 0–90 % of the book (not rebindable).
    for (let n = 0; n <= 9; n++) list.push({ id: `pct${n}`, keys: String(n), scope: 'player', label: '', run: () => { const p = A.player.state(); if (p?.duration) seekTo(p.duration * n / 10) } })
    A.shortcuts.register('main', list)
  }

  // ================================================================== detail pages: info rows, links, actions, sections

  /** "3 h 05", "12 min": written as the interface writes them. */
  const HOURS = { de: '{h} Std. {m}', ru: '{h} ч {m}', ja: '{h}時間{m}分', ar: '{h} س {m} د' }, MINUTES = { ja: '{m}分' }
  const hours = s => {
    const all = Math.max(1, Math.round((s || 0) / 60)), h = Math.floor(all / 60), m = all % 60, words = HOURS[A.lang()] ?? '{h} h {m}'
    if (h) return (m ? words : words.split('{m}')[0].trim()).replace('{h}', h).replace('{m}', String(m).padStart(2, '0'))
    return (MINUTES[A.lang()] ?? `{m} ${tr('min')}`).replace('{m}', m)
  }
  const clock = s => { s = Math.max(0, Math.floor(s)); const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), x = s % 60; return `${h ? `${h}:${String(m).padStart(2, '0')}` : m}:${String(x).padStart(2, '0')}` }
  const timeAt = secs => new Date(Date.now() + secs * 1000).toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' })
  const rate = () => { const p = A.player.state(); if (p?.itemId) return p.rate; const r = parseFloat(localStorage.getItem('ath.rate') || '1'); return isNaN(r) ? 1 : r }
  const UNITS = { fr: ['Mo', 'Go'], ru: ['МБ', 'ГБ'], ar: ['م.ب', 'غ.ب'] }
  const size = b => { const [mb, gb] = UNITS[A.lang()] ?? ['MB', 'GB'], big = b > 1073741824, n = big ? b / 1073741824 : b / 1048576, d = !big && n > 100 ? 0 : 1; return `${n.toLocaleString(locale(), { minimumFractionDigits: d, maximumFractionDigits: d })} ${big ? gb : mb}` }
  /** Seconds per page: comics and manga go fast, prose pages slowly. */
  const pageSeconds = kind => (kind === 'comic' ? 25 : kind === 'manga' ? 15 : 90)

  function info(d) {
    const rows = []
    const fileInfo = get('details.fileInfo'), endTime = get('details.endTime')
    if (d.type === 'series') {
      const audio = d.kind === 'audiobook' || d.kind === 'podcast'
      if (fileInfo) {
        const fm = [...new Set(d.formats ?? (d.items ?? []).map(i => (i.format === 'imageFolder' ? 'folder' : ext(i.fileName))))].map(f => (FORMATS[f]?.[0] ?? f.toUpperCase()))
        if (fm.length) rows.push({ label: tr('Formats'), value: fm.join(', '), icon: icon('file') })
        if (!audio && d.totalPages > 0) {
          const left = (d.items ?? []).filter(i => !i.progress?.finished).reduce((a, i) => a + i.pageCount * (1 - (i.progress?.percent ?? 0)), 0)
          rows.push({ label: tr('Temps de lecture estimé'), value: tr('environ {t}', { t: hours(left * pageSeconds(d.kind)) }), icon: icon('hourglass') })
        }
      }
      if (audio && (fileInfo || endTime)) {
        const left = (d.items ?? []).filter(i => !i.progress?.finished).reduce((a, i) => a + Math.max(0, i.duration - (i.progress?.position ?? 0)), 0)
        if (left > 0) {
          rows.push({ label: tr('Reste à écouter'), value: `${hours(left)}${rate() !== 1 ? ` (${hours(left / rate())} ${tr('à {r}×', { r: rate() })})` : ''}`, icon: icon('clock') })
        }
      }
    } else {
      const c = d.card
      if (fileInfo) {
        // Audio books are often a folder of files: the format comes from the tracks then.
        const MIME = { 'audio/mpeg': 'MP3', 'audio/mp4': 'M4B', 'audio/x-m4b': 'M4B', 'audio/x-m4a': 'M4A', 'audio/aac': 'AAC', 'audio/flac': 'FLAC', 'audio/ogg': 'OGG', 'audio/opus': 'OPUS' }
        const fmt = c.format === 'imageFolder' ? 'IMG'
          : c.format === 'audio' && d.tracks?.length ? [...new Set(d.tracks.map(tk => MIME[tk.mime] ?? tk.mime.replace('audio/', '').toUpperCase()))].join('/')
          : (FORMATS[ext(d.path)]?.[0] ?? ext(d.path).toUpperCase())
        rows.push({ label: tr('Taille'), value: `${size(d.size)} · ${fmt}`, icon: icon('hard-drive') })
        if (c.format === 'audio' && d.tracks?.length > 1) rows.push({ label: tr('Fichiers audio'), value: String(d.tracks.length), icon: icon('list-music') })
        if (c.format !== 'audio' && c.pageCount > 0) {
          const left = c.pageCount * (1 - (c.progress?.finished ? 1 : c.progress?.percent ?? 0))
          if (left > 0) rows.push({ label: tr('Temps de lecture estimé'), value: tr('environ {t}', { t: hours(left * pageSeconds(d.kind)) }), icon: icon('hourglass') })
        }
        if (c.progress?.updatedAt) rows.push({ label: tr('Dernière lecture'), value: new Date(time(c.progress.updatedAt)).toLocaleDateString(locale(), { day: 'numeric', month: 'long', year: 'numeric' }), icon: icon('book-open') })
      }
      if (c.format === 'audio' && endTime && c.duration > 0) {
        const left = Math.max(0, c.duration - (c.progress?.finished ? c.duration : c.progress?.position ?? 0))
        if (left > 0) {
          const r = rate()
          rows.push({ label: tr('Reste à écouter'), value: `${hours(left / r)} · ${tr('Fin à {time}', { time: timeAt(left / r) })}${r !== 1 ? ` (${tr('à {r}×', { r })})` : ''}`, icon: icon('clock') })
        }
      }
    }
    return rows
  }

  function ids(d) { try { return JSON.parse(d.providerIds || '{}') } catch { return {} } }
  function terms(d) {
    const series = d.type === 'series'
    const title = series ? d.name : (d.card.title || d.seriesName)
    const author = (d.authors || '').split(',')[0].trim()
    const pid = ids(d)
    return { title, author, isbn: d.isbn || pid.isbn || '', asin: pid.audible || pid.asin || '', year: (series ? d.year : d.card.year) || '', series: series ? d.name : d.seriesName, kind: d.kind }
  }
  const SEARCH = {
    book: [['Goodreads', 'https://www.goodreads.com/search?q={isbn|title author}'], ['Babelio', 'https://www.babelio.com/resrecherche.php?Recherche={title}'],
      ['Hardcover', 'https://hardcover.app/search?q={title}'], ['The StoryGraph', 'https://app.thestorygraph.com/browse?search_term={title}'], ['Wikipédia', 'wiki']],
    audiobook: [['Goodreads', 'https://www.goodreads.com/search?q={title author}'], ['Babelio', 'https://www.babelio.com/resrecherche.php?Recherche={title}'],
      ['Hardcover', 'https://hardcover.app/search?q={title}'], ['Wikipédia', 'wiki']],
    comic: [['Bédéthèque', 'https://www.bedetheque.com/search/tout?RechTexte={title}'], ['Babelio', 'https://www.babelio.com/resrecherche.php?Recherche={title}'],
      ['League of Comic Geeks', 'https://leagueofcomicgeeks.com/search?keyword={title}'], ['ComicVine', 'https://comicvine.gamespot.com/search/?q={title}'], ['Wikipédia', 'wiki']],
    manga: [['Manga-News', 'https://www.manga-news.com/index.php/recherche/?q={title}'], ['Nautiljon', 'https://www.nautiljon.com/recherche/?q={title}'],
      ['AniList', 'https://anilist.co/search/manga?search={title}'], ['MyAnimeList', 'https://myanimelist.net/manga.php?q={title}'], ['Wikipédia', 'wiki']],
    podcast: [['Apple Podcasts', 'https://podcasts.apple.com/search?term={title}'], ['Podcast Index', 'https://podcastindex.org/search?q={title}'], ['Wikipédia', 'wiki']],
  }
  const STORES = {
    CA: [['Les libraires', 'https://www.leslibraires.ca/recherche/?q={isbn|title}'], ['Renaud-Bray', 'https://www.renaud-bray.com/Recherche.aspx?words={isbn|title}'],
      ['Kobo', 'https://www.kobo.com/ca/fr/search?query={title}'], ['OverDrive', 'https://www.overdrive.com/search?q={title}'], ['Amazon', 'https://www.amazon.ca/s?k={isbn|title}'],
      ['Audible', 'https://www.audible.ca/search?keywords={title}', 'audio']],
    FR: [['Fnac', 'https://www.fnac.com/SearchResult/ResultList.aspx?Search={isbn|title}'], ['Decitre', 'https://www.decitre.fr/rechercher/result?q={isbn|title}'],
      ['Leslibraires.fr', 'https://www.leslibraires.fr/recherche/?q={isbn|title}'], ['Kobo', 'https://www.kobo.com/fr/fr/search?query={title}'],
      ['Amazon', 'https://www.amazon.fr/s?k={isbn|title}'], ['Audible', 'https://www.audible.fr/search?keywords={title}', 'audio']],
    BE: [['Fnac', 'https://www.fr.fnac.be/SearchResult/ResultList.aspx?Search={isbn|title}'], ['Kobo', 'https://www.kobo.com/be/fr/search?query={title}'],
      ['Amazon', 'https://www.amazon.fr/s?k={isbn|title}'], ['Audible', 'https://www.audible.fr/search?keywords={title}', 'audio']],
    CH: [['Kobo', 'https://www.kobo.com/ch/fr/search?query={title}'], ['Amazon', 'https://www.amazon.fr/s?k={isbn|title}'], ['Audible', 'https://www.audible.fr/search?keywords={title}', 'audio']],
    US: [['Bookshop.org', 'https://bookshop.org/search?keywords={isbn|title}'], ['Barnes & Noble', 'https://www.barnesandnoble.com/s/{isbn|title}'],
      ['Kobo', 'https://www.kobo.com/us/en/search?query={title}'], ['Libby / OverDrive', 'https://www.overdrive.com/search?q={title}'],
      ['Amazon', 'https://www.amazon.com/s?k={isbn|title}'], ['Audible', 'https://www.audible.com/search?keywords={title}', 'audio']],
    UK: [['Waterstones', 'https://www.waterstones.com/books/search/term/{isbn|title}'], ['Kobo', 'https://www.kobo.com/gb/en/search?query={title}'],
      ['Libby / OverDrive', 'https://www.overdrive.com/search?q={title}'], ['Amazon', 'https://www.amazon.co.uk/s?k={isbn|title}'],
      ['Audible', 'https://www.audible.co.uk/search?keywords={title}', 'audio']],
  }
  /** "{isbn|title author}": the ISBN when known, otherwise title and author. */
  function fill(tpl, v) {
    return tpl.replace(/\{([^}]+)\}/g, (_, expr) => {
      for (const alt of expr.split('|')) {
        const val = alt.split(' ').map(k => v[k] ?? '').filter(Boolean).join(' ')
        if (val) return q(val)
      }
      return ''
    })
  }
  function links(d) {
    const out = []
    const v = terms(d)
    if (!v.title) return out
    if (get('details.links')) {
      for (const [name, tpl] of SEARCH[d.kind] ?? []) {
        const url = tpl === 'wiki' ? `https://${A.lang()}.wikipedia.org/w/index.php?search=${q(v.title)}` : fill(tpl, v)
        out.push({ label: name, url, group: tr('Rechercher sur'), icon: icon('search') })
      }
    }
    if (get('details.elsewhere') && d.kind !== 'podcast') {
      const audio = d.kind === 'audiobook'
      for (const [name, tpl, only] of STORES[get('details.region')] ?? STORES.CA) {
        if (only === 'audio' && !audio) continue
        out.push({ label: name, url: fill(tpl, v), group: tr('Où le trouver'), icon: icon(name === 'OverDrive' || name.startsWith('Libby') ? 'library' : 'shopping-bag') })
      }
    }
    const custom = String(get('links.custom') || '')
    if (custom.trim() && (!get('links.customAdminOnly') || A.me()?.isAdmin)) {
      for (const line of custom.split(/\r?\n/)) {
        const [name, url] = line.split('|').map(s => s && s.trim())
        if (name && url && /^https?:/i.test(url)) {
          out.push({ label: name, group: tr('Liens personnalisés'), icon: icon('external-link'),
            url: url.replace(/\{(title|author|isbn|asin|year|series)\}/g, (_, k) => q(v[k] ?? '')) })
        }
      }
    }
    return out
  }

  function actions(d) {
    const out = []
    if (d.type === 'series') {
      out.push(bell.action(d))
      const hidden = isHidden(d.id)
      out.push({ label: '', title: hidden ? tr('Ne plus masquer') : tr('Masquer'), icon: icon(hidden ? 'eye' : 'eye-off'), active: hidden, run: () => {
        setHidden(d, !hidden); A.toast(hidden ? tr('Série réaffichée.') : tr('Série masquée.'))
      } })
    } else {
      const p = A.player.state()
      if (p?.itemId === d.card.id) out.push({ label: '', title: tr('Signet à ce moment'), icon: icon('bookmark-plus'), run: () => void addBookmark() })
    }
    return out
  }

  // ------------------------------------------------------------------ sections: reviews, bookmarks of this page

  function stars(value, size = 16) {
    let html = ''
    for (let i = 1; i <= 5; i++) {
      const fill = value >= i ? 1 : value >= i - 0.5 ? 0.5 : 0
      html += `<span class="ae-star" style="--f:${fill * 100}%;width:${size}px;height:${size}px">${icon('star')}<span>${icon('star')}</span></span>`
    }
    return html
  }

  function reviewsSection(el, d) {
    if (d.type !== 'series' || !get('reviews.enabled')) return
    let alive = true
    const draw = async () => {
      let data
      try { data = await A.api.get(`api/plugins/enhanced/reviews/${d.id}`) } catch { return }
      if (!alive) return
      const mine = data.mine
      let pick = mine?.stars ?? 0
      el.innerHTML = `
        <section class="ae-section">
          <h2 class="ae-h2">${esc(tr('Avis'))} ${data.count ? `<span class="ae-dim">${data.average.toFixed(1)} ★ · ${data.count}</span>` : ''}</h2>
          <div class="surface ae-review-form">
            <div class="ae-label">${esc(tr('Votre avis'))}</div>
            <div class="ae-stars-input" role="slider" aria-valuemin="0.5" aria-valuemax="5">${stars(pick, 26)}</div>
            <textarea class="input ae-review-text" maxlength="2000" placeholder="${esc(tr('Votre commentaire (facultatif)'))}">${esc(mine?.text ?? '')}</textarea>
            <div class="ae-row">
              <button class="btn btn-primary ae-save">${esc(tr('Publier'))}</button>
              ${mine ? `<button class="btn btn-ghost ae-remove">${esc(tr('Retirer mon avis'))}</button>` : ''}
            </div>
          </div>
          <div class="ae-reviews">
            ${data.others.length === 0 ? `<p class="ae-dim">${esc(mine ? '' : tr('Pas encore d\'avis.'))}</p>` : data.others.map(r => `
              <div class="ae-review">
                <div class="ae-review-head"><img class="ae-avatar" src="api/users/${Number(r.userId)}/avatar" alt=""><b>${esc(r.userName)}</b>
                  <span class="ae-stars-small">${stars(r.stars, 13)}</span><span class="ae-dim ae-date">${new Date(time(r.updatedAt)).toLocaleDateString(locale())}</span>
                  ${A.me()?.isAdmin ? `<button class="ae-icon-btn ae-admin-del" data-uid="${r.userId}" title="${esc(tr('Supprimer cet avis'))}">${icon('trash')}</button>` : ''}</div>
                ${r.text ? `<p>${esc(r.text)}</p>` : ''}
              </div>`).join('')}
          </div>
        </section>`
      const input = el.querySelector('.ae-stars-input')
      const show = v => { input.innerHTML = stars(v, 26) }
      const valueAt = e => { const r = input.getBoundingClientRect(); return Math.min(5, Math.max(0.5, Math.ceil(((e.clientX - r.left) / r.width) * 10) / 2)) }
      input.addEventListener('mousemove', e => show(valueAt(e)))
      input.addEventListener('mouseleave', () => show(pick))
      input.addEventListener('click', e => { pick = valueAt(e); show(pick) })
      el.querySelector('.ae-save').addEventListener('click', async () => {
        if (!pick) { A.toast(tr('Choisissez une note.'), 'error'); return }
        await A.api.put(`api/plugins/enhanced/reviews/${d.id}`, { stars: pick, text: el.querySelector('.ae-review-text').value })
        A.toast(tr('Avis enregistré.')); void draw()
      })
      el.querySelector('.ae-remove')?.addEventListener('click', async () => { await A.api.del(`api/plugins/enhanced/reviews/${d.id}`); void draw() })
      el.querySelectorAll('.ae-admin-del').forEach(b => b.addEventListener('click', async () => { await A.api.del(`api/plugins/enhanced/reviews/${d.id}/${b.dataset.uid}`); void draw() }))
    }
    void draw()
    return () => { alive = false }
  }

  function bookmarksSection(el, d) {
    const list = bookmarks.filter(b => (d.type === 'series' ? b.seriesId === d.id : b.itemId === d.card.id))
    if (!list.length) return
    el.innerHTML = `<section class="ae-section"><h2 class="ae-h2">${esc(tr(d.type === 'series' ? 'Signets de cette série' : 'Signets'))} <span class="ae-dim">${list.length}</span></h2>
      <div class="surface ae-list">${list.map(b => bookmarkRow(b, d.type === 'series')).join('')}</div></section>`
    wireBookmarkRows(el, list)
  }
  function bookmarkRow(b, showTitle) {
    const where = b.type === 'audio' ? clock(b.time ?? 0) : b.type === 'page' ? tr('Page {n}', { n: (b.page ?? 0) + 1 }) : `${Math.round((b.percent ?? 0) * 100)} %`
    return `<div class="ae-bm" data-id="${b.id}">
      <button class="ae-bm-open" title="${esc(tr('Ouvrir'))}">${icon(b.type === 'audio' ? 'play' : 'book-open')}</button>
      <div class="ae-bm-text"><div class="ae-bm-label">${esc(b.label || where)}</div>
        <div class="ae-dim">${esc([showTitle ? b.title : null, where, new Date(time(b.createdAt)).toLocaleDateString(locale())].filter(Boolean).join(' · '))}</div></div>
      <button class="ae-icon-btn ae-bm-rename" title="${esc(tr('Renommer'))}">${icon('pencil')}</button>
      <button class="ae-icon-btn ae-bm-del" title="${esc(tr('Supprimer'))}">${icon('trash')}</button></div>`
  }
  function wireBookmarkRows(root, list, after) {
    root.querySelectorAll('.ae-bm').forEach(row => {
      const b = list.find(x => x.id === row.dataset.id)
      row.querySelector('.ae-bm-open').addEventListener('click', () => { closePanel(); openBookmark(b) })
      row.querySelector('.ae-bm-rename').addEventListener('click', async () => { await renameBookmark(b); after?.() })
      row.querySelector('.ae-bm-del').addEventListener('click', async () => { await deleteBookmark(b); after?.() })
    })
  }

  // ================================================================== the Enhanced panel (? or the user menu)

  let panel = null
  const TABS = [['shortcuts', 'Raccourcis', 'keyboard'], ['posters', 'Affiches', 'tag'], ['pages', 'Pages', 'file'], ['listening', 'Écoute', 'headphones'],
    ['hidden', 'Masqués', 'eye-off'], ['bookmarks', 'Signets', 'bookmark'], ['about', 'À propos', 'info']]
  let tab = 'shortcuts'
  function closePanel() { panel?.remove(); panel = null; document.removeEventListener('keydown', panelKeys, true) }
  function panelKeys(e) { if (e.key === 'Escape' && !capturing) { e.preventDefault(); e.stopPropagation(); closePanel() } }
  function openPanel(which) {
    if (which) tab = which
    if (panel) { drawPanel(); return }
    panel = document.createElement('div')
    panel.className = 'ae-overlay'
    panel.addEventListener('mousedown', e => { if (e.target === panel) closePanel() })
    document.body.appendChild(panel)
    document.addEventListener('keydown', panelKeys, true)
    drawPanel()
  }
  function drawPanel() {
    panel.innerHTML = `
      <div class="ae-panel glass" role="dialog" aria-label="Athenaeum Enhanced">
        <header class="ae-head"><span class="ae-logo">${icon('sparkles')}</span><b>Athenaeum Enhanced</b><span class="ae-dim">${VERSION}</span>
          <span style="flex:1"></span><button class="ae-icon-btn ae-close" title="${esc(tr('Fermer'))}">${icon('x')}</button></header>
        <nav class="ae-tabs">${TABS.map(([id, label, ic]) => `<button class="ae-tab ${tab === id ? 'on' : ''}" data-tab="${id}">${icon(ic)}<span>${esc(tr(label))}</span></button>`).join('')}</nav>
        <div class="ae-body"></div>
      </div>`
    panel.querySelector('.ae-close').addEventListener('click', closePanel)
    panel.querySelectorAll('.ae-tab').forEach(b => b.addEventListener('click', () => { tab = b.dataset.tab; drawPanel() }))
    const body = panel.querySelector('.ae-body')
    ;({ shortcuts: tabShortcuts, posters: tabPosters, pages: tabPages, listening: tabListening, hidden: tabHidden, bookmarks: tabBookmarks, about: tabAbout })[tab](body)
  }

  const toggle = (key, label, help) => `<label class="ae-toggle"><input type="checkbox" data-key="${key}" ${get(key) ? 'checked' : ''}><span>${esc(tr(label))}${help ? `<small>${esc(help)}</small>` : ''}</span></label>`
  const select = (key, options) => `<select class="input ae-select" data-key="${key}">${options.map(([v, l]) => `<option value="${v}" ${String(get(key)) === String(v) ? 'selected' : ''}>${esc(tr(l))}</option>`).join('')}</select>`
  const number = (key, min, max) => `<input class="input ae-number" type="number" min="${min}" max="${max}" data-key="${key}" value="${Number(get(key)) || 0}">`
  function wire(body) {
    body.querySelectorAll('input[type=checkbox][data-key]').forEach(i => i.addEventListener('change', () => set(i.dataset.key, i.checked)))
    body.querySelectorAll('select[data-key]').forEach(s => s.addEventListener('change', () => set(s.dataset.key, s.value)))
    body.querySelectorAll('input[type=number][data-key]').forEach(i => i.addEventListener('change', () => set(i.dataset.key, Number(i.value))))
  }

  let capturing = null
  function tabShortcuts(body) {
    const groups = ['Navigation', 'Lecteur audio', 'Lecture']
    body.innerHTML = `
      ${toggle('shortcuts.enabled', 'Raccourcis clavier')}
      <p class="ae-dim ae-p">${esc(tr('Cliquez sur une touche pour la changer, puis appuyez sur la nouvelle. Retour arrière : touche par défaut. Suppr : désactiver. Échap : annuler.'))}</p>
      ${groups.map(g => `<h3 class="ae-h3">${esc(tr(g))}</h3><div class="ae-keys">${SHORTCUTS.filter(s => s.group === g).map(s => `
        <div class="ae-key-row"><span>${esc(tr(s.label))}</span><button class="ae-kbd ${keyFor(s) ? '' : 'off'}" data-id="${s.id}">${esc(capturing === s.id ? tr('Appuyez sur une touche…') : keyFor(s) || tr('désactivé'))}</button></div>`).join('')}
        ${g === 'Lecteur audio' ? `<div class="ae-key-row"><span>${esc(tr('Aller à 0–90 %'))}</span><span class="ae-kbd fixed">0 – 9</span></div>` : ''}</div>`).join('')}`
    wire(body)
    body.querySelectorAll('.ae-kbd[data-id]').forEach(b => b.addEventListener('click', () => {
      capturing = b.dataset.id; b.textContent = tr('Appuyez sur une touche…'); b.classList.add('rec')
      const onKey = e => {
        if (['Shift', 'Control', 'Alt', 'Meta'].includes(e.key)) return
        e.preventDefault(); e.stopPropagation()
        document.removeEventListener('keydown', onKey, true)
        const keys = { ...(get('keys') || {}) }
        if (e.key === 'Backspace') delete keys[capturing]
        else if (e.key === 'Delete') keys[capturing] = ''
        else if (e.key !== 'Escape') keys[capturing] = A.shortcuts.keyName(e)
        capturing = null
        set('keys', keys)
        drawPanel()
      }
      document.addEventListener('keydown', onKey, true)
    }))
  }

  const LOOKS = [['glass', 'Vitrail'], ['crystal', 'Cristal fumé'], ['enamel', 'Émail']]
  const POS = [['tl', 'Haut gauche'], ['tr', 'Haut droite'], ['bl', 'Bas gauche'], ['br', 'Bas droite']]
  function tabPosters(body) {
    const rows = [['new', 'tags.new', 'Nouveau'], ['read', 'tags.read', 'Lu'], ['format', 'tags.format', 'Format (EPUB, CBZ, M4B…)'], ['count', 'tags.count', 'Tomes non lus'],
      ['genre', 'tags.genre', 'Genres'], ['language', 'tags.language', 'Langue'], ['status', 'tags.status', 'Statut'], ['rating', 'tags.rating', 'Note'], ['age', 'tags.age', 'Âge']]
    // Each glass is shown on a cover of its own library when there is one.
    const sample = `<span class="ath-badge ath-badge-lit ath-badge-accent" style="--tint:var(--accent)">${esc(tr('NOUVEAU'))}</span><span class="ath-badge" style="--tint:#10b981">EPUB</span><span class="ath-badge" style="--tint:#f97316">M4B</span>
      <span class="ath-badge ath-badge-icon" style="--tint:#38bdf8"><span class="ath-badge-svg">${icon('rocket')}</span></span><span class="ath-badge ath-badge-icon" style="--tint:#f472b6"><span class="ath-badge-svg">${icon('heart')}</span></span>`
    body.innerHTML = `
      <h3 class="ae-h3">${esc(tr('Verre des pastilles'))}</h3>
      <div class="ae-looks" role="radiogroup" aria-label="${esc(tr('Verre des pastilles'))}">${LOOKS.map(([id, label]) => `<button class="ae-look ${get('tags.look') === id ? 'on' : ''}" role="radio" aria-checked="${get('tags.look') === id}" data-look="${id}"><span class="ae-look-pic" data-badges="${id}">${sample}</span>${esc(tr(label))}</button>`).join('')}</div>
      <div class="ae-inline"><span>${esc(tr('Taille des pastilles'))}</span><input type="range" class="slider ae-size" dir="ltr" min="80" max="160" step="5" value="${Number(get('tags.size')) || 100}" aria-label="${esc(tr('Taille des pastilles'))}"><b class="ae-size-n">${Number(get('tags.size')) || 100} %</b></div>
      ${toggle('tags.glint', 'Reflet quand on pointe une affiche')}
      <h3 class="ae-h3">${esc(tr('Pastilles sur les affiches'))}</h3>
      <div class="ae-grid">${rows.map(([p, key, label]) => `<div class="ae-tag-row">${toggle(key, label)}${select(`pos.${p}`, POS)}</div>`).join('')}</div>
      <div class="ae-inline"><span>${esc(tr('Genres affichés'))}</span>${number('tags.genreMax', 1, 5)}<span>${esc(tr('« Nouveau » pendant (jours)'))}</span>${number('tags.newDays', 1, 365)}</div>
      ${toggle('tags.replaceBuiltIn', 'Remplacer les pastilles d\'origine (nombre, lu)')}
      <h3 class="ae-h3">${esc(tr('Au hasard'))}</h3>
      ${toggle('here.button', 'Personnes connectées dans le menu du haut')}
      ${toggle('bell.button', 'Cloche des nouveautés dans le menu du haut')}
      ${toggle('random.button', 'Bouton Au hasard dans le menu du haut')}
      <label class="ae-toggle"><input type="checkbox" class="ae-scope" ${get('random.scope') === 'current' ? 'checked' : ''}><span>${esc(tr('Au hasard : bibliothèque ouverte seulement'))}</span></label>
      ${toggle('random.unread', 'Au hasard : seulement les séries non lues')}`
    wire(body)
    body.querySelectorAll('.ae-look').forEach(b => b.addEventListener('click', () => { set('tags.look', b.dataset.look); drawPanel() }))
    const size = body.querySelector('.ae-size')
    const fill = () => { size.style.setProperty('--fill', `${(size.value - 80) / 80 * 100}%`); body.querySelector('.ae-size-n').textContent = `${size.value} %` }
    size.addEventListener('input', () => { fill(); document.documentElement.style.setProperty('--badge-scale', size.value / 100) })
    size.addEventListener('change', () => set('tags.size', Number(size.value)))
    fill()
    // Stored as 'current' / 'all'.
    const scope = body.querySelector('.ae-scope')
    scope.addEventListener('change', () => set('random.scope', scope.checked ? 'current' : 'all'))
  }

  function tabPages(body) {
    body.innerHTML = `
      <h3 class="ae-h3">${esc(tr('Pages des séries et des livres'))}</h3>
      ${toggle('details.fileInfo', 'Infos de fichier et temps de lecture')}
      ${toggle('details.endTime', 'Heure de fin d\'écoute')}
      ${toggle('details.links', 'Liens de recherche')}
      ${toggle('details.elsewhere', 'Où le trouver')}
      <div class="ae-inline"><span>${esc(tr('Région'))}</span>${select('details.region', [['CA', 'Canada'], ['FR', 'France'], ['BE', 'Belgique'], ['CH', 'Suisse'], ['US', 'États-Unis'], ['UK', 'Royaume-Uni']])}</div>
      ${toggle('reviews.enabled', 'Avis des utilisateurs')}`
    wire(body)
  }

  function tabListening(body) {
    body.innerHTML = `
      <h3 class="ae-h3">${esc(tr('Écoute'))}</h3>
      ${toggle('playback.autoPause', 'Pause quand l\'onglet est caché')}
      ${toggle('playback.autoResume', 'Reprendre au retour sur l\'onglet')}
      <div class="ae-inline"><span>${esc(tr('Passer le début des épisodes de podcast (secondes)'))}</span>${number('playback.podcastSkip', 0, 600)}</div>
      <p class="ae-dim ae-p">${esc(tr('Minuterie de sommeil'))} : T (15, 30, 45, 60 min, ${esc(tr('Minuterie : fin du chapitre').split(': ').pop())}).</p>`
    wire(body)
  }

  function tabHidden(body) {
    const list = hiddenList(), cont = aside ? aside.map(c => ({ id: c.item.id, name: asideName(c) })) : contHidden()
    body.innerHTML = `
      <h3 class="ae-h3">${esc(tr('Masquer aussi dans'))}</h3>
      ${toggle('hidden.library', 'les bibliothèques')}${toggle('hidden.home', 'l\'accueil (rangées, Continuer)')}${toggle('hidden.search', 'la recherche')}
      <h3 class="ae-h3">${esc(tr('Masqués'))} <span class="ae-dim">${list.length}</span></h3>
      ${list.length === 0 ? `<p class="ae-dim">${esc(tr('Aucune série masquée.'))}</p>` : `<div class="ae-list">${list.map(h => `
        <div class="ae-bm"><span class="ae-thumb">${h.cover ? `<img src="img/${esc(h.cover)}/200" alt="">` : ''}</span>
          <a class="ae-bm-text ae-link" href="series/${Number(h.id)}" data-nav="/series/${Number(h.id)}">${esc(h.name)}</a>
          <button class="btn btn-ghost ae-small" data-unhide="${Number(h.id)}">${icon('eye')}${esc(tr('Réafficher'))}</button></div>`).join('')}</div>`}
      <h3 class="ae-h3">${esc(tr('Retirés de « Continuer »'))} <span class="ae-dim">${cont.length}</span></h3>
      <p class="ae-dim ae-p">${esc(tr('Ils reviennent dès que vous reprenez la lecture.'))}</p>
      ${cont.length ? `<div class="ae-list">${cont.map(c => `<div class="ae-bm"><span class="ae-bm-text">${esc(c.name ?? `#${c.id}`)}</span>
        <button class="btn btn-ghost ae-small" data-uncont="${Number(c.id)}">${icon('rotate-ccw')}${esc(tr('Réafficher'))}</button></div>`).join('')}</div>` : ''}`
    wire(body)
    body.querySelectorAll('[data-unhide]').forEach(b => b.addEventListener('click', () => { setHidden({ id: Number(b.dataset.unhide) }, false); drawPanel() }))
    body.querySelectorAll('[data-uncont]').forEach(b => b.addEventListener('click', async () => {
      if (aside) { await setAside(Number(b.dataset.uncont), false); drawPanel(); return }
      A.prefs.set('continueHidden', JSON.stringify(contHidden().filter(x => x.id !== Number(b.dataset.uncont)))); A.refresh(); drawPanel()
    }))
    body.querySelectorAll('[data-nav]').forEach(a => a.addEventListener('click', e => { e.preventDefault(); closePanel(); A.navigate(a.dataset.nav) }))
  }

  function tabBookmarks(body) {
    if (!bookmarks.length) { body.innerHTML = `<p class="ae-dim ae-p">${esc(tr('Aucun signet. Touche B pendant l\'écoute ou la lecture.'))}</p>`; return }
    const groups = new Map()
    for (const b of [...bookmarks].sort((a, c) => (a.seriesName ?? '').localeCompare(c.seriesName ?? '') || (a.time ?? a.page ?? 0) - (c.time ?? c.page ?? 0))) {
      const k = b.seriesName ?? '—'
      if (!groups.has(k)) groups.set(k, [])
      groups.get(k).push(b)
    }
    body.innerHTML = [...groups.entries()].map(([name, list]) => `<h3 class="ae-h3">${esc(name)} <span class="ae-dim">${list.length}</span></h3>
      <div class="ae-list">${list.map(b => bookmarkRow(b, true)).join('')}</div>`).join('')
    wireBookmarkRows(body, bookmarks, () => drawPanel())
  }

  function tabAbout(body) {
    body.innerHTML = `
      <p class="ae-p"><b>Athenaeum Enhanced</b> · ${esc(tr('Version {v}', { v: VERSION }))}</p>
      <p class="ae-p ae-dim">${esc(tr('Pour les livres, BD, livres audio et podcasts.'))}</p>
      <p class="ae-p ae-dim">${esc(tr('Réglages par défaut : Administration › Plugins › Athenaeum Enhanced. Vos choix ici ne valent que pour vous et vous suivent sur tous vos appareils.'))}</p>
      <p class="ae-p ae-dim">Icons: Lucide (ISC).</p>
      <button class="btn btn-ghost ae-reset">${icon('rotate-ccw')}${esc(tr('Revenir aux réglages par défaut'))}</button>`
    body.querySelector('.ae-reset').addEventListener('click', () => { mine = {}; A.prefs.set('settings', '{}'); apply(); drawPanel(); A.toast(tr('Réglages remis par défaut.')) })
  }

  // ================================================================== playback watchers

  let pausedByTab = false
  document.addEventListener('visibilitychange', () => {
    const p = A.player.state()
    if (document.hidden) {
      if (get('playback.autoPause') && p?.playing) { A.player.pause(); pausedByTab = true }
    } else if (pausedByTab) {
      pausedByTab = false
      if (get('playback.autoResume')) A.player.play()
    }
  })
  let lastItem = null
  A.on('player', () => {
    const p = A.player.state()
    if (!p) return
    if (p.itemId !== lastItem) {
      lastItem = p.itemId; lastJumpFrom = null
      const skip = get('playback.podcastSkip')
      if (p.itemId && p.kind === 'podcast' && skip > 0) setTimeout(() => { const s = A.player.state(); if (s?.itemId === p.itemId && s.position < skip) A.player.seek(skip) }, 800)
    }
  })
  A.on('player:time', () => {
    const p = A.player.state()
    if (!p?.itemId) return
    // A jump made with the slider or a chapter counts as "where you were" for Z.
    if (lastPos != null && Math.abs(p.position - lastPos) > 20 && lastJumpFrom !== lastPos) lastJumpFrom = lastPos
    lastPos = p.position
    if (sleep.until === -1 && p.playing && p.chapters.length) {
      const ch = p.chapters.find(c => c.start <= p.position + 0.5 && p.position < c.end)
      if (ch && ch.end - p.position < 1.2) { sleep.until = 0; sleep.step = 0; A.player.pause(); A.toast(tr('Bonne nuit : lecture en pause.'), 'info', 5000) }
    }
  })

  // ================================================================== apply everything

  let unHeader = null
  function apply() {
    const root = document.documentElement
    root.dataset.badges = LOOKS.some(l => l[0] === get('tags.look')) ? get('tags.look') : 'glass'
    root.dataset.badgeGlint = get('tags.glint') ? 'on' : 'off'
    root.style.setProperty('--badge-scale', Math.min(1.6, Math.max(.8, (get('tags.size') || 100) / 100)))
    A.badges.hideBuiltIn(!!get('tags.replaceBuiltIn'))
    registerShortcuts()
    if (get('random.button') && !unHeader) unHeader = A.header.register('random', { label: `${tr('Au hasard')} (R)`, icon: icon('shuffle'), run: () => void random() })
    if (!get('random.button') && unHeader) { unHeader(); unHeader = null }
    here.show(!!get('here.button'))
    bell.show(!!get('bell.button'))
    A.refresh()
  }

  const here = whoIsHere({ A, tr, esc, icon, locale })
  const bell = theBell({ A, tr, esc, icon, locale })
  A.badges.register('tags', badges)
  A.cards.registerFilter('hidden', filter)
  A.cards.registerActions('continue', cardActions)
  A.details.registerInfo('info', info)
  A.details.registerLinks('links', links)
  A.details.registerActions('actions', actions)
  A.details.registerSection('bookmarks', bookmarksSection)
  A.details.registerSection('reviews', reviewsSection)
  A.player.registerMarkers('bookmarks', itemId => bookmarks.filter(b => b.itemId === itemId && b.type === 'audio').map(b => ({ time: b.time ?? 0, label: b.label ?? '' })))
  A.menu.register('panel', { label: 'Athenaeum Enhanced', icon: icon('sparkles'), run: () => openPanel() })
  window.addEventListener('ath:prefs', () => { mine = json('settings', {}); apply() })

  apply()
  void A.api.get('api/plugins/enhanced/config').then(c => { admin = c || {}; apply() }).catch(() => {})
  void loadBookmarks()
  void loadAside()
})()
