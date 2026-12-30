import { BellRing, BookOpen, Compass, Feather, Gauge, History, House, Info, Palette, Search, Settings, Smartphone, User, type LucideIcon } from 'lucide-react'
import { ADMIN_GROUPS } from './admin/links'
import { plain } from './reader/textOf'

/** A place of the interface that can be reached by its name. `words`: what else somebody could call it. `hash`: the card or the line that opens there. */
export interface Spot { name: string; words?: string; to: string; hash?: string; Icon: LucideIcon; admin?: boolean; /** What it is part of. */ of?: string }

const mine = (hash: string, name: string, words: string, of = 'Mon profil'): Spot => ({ name, words, to: '/profile', hash, Icon: User, of })
const card = (to: string, hash: string, name: string, words = ''): Spot => { const page = ADMIN_GROUPS.flatMap(g => g.links).find(l => l.to === to); return { name, words, to, hash, Icon: page?.Icon ?? Settings, admin: true, of: page?.name } }

/** Everything that has a name of its own: the pages, the lines of the profile, the cards of the administration. The cards carry the same `id`. */
export const SPOTS: Spot[] = [
  { name: 'Accueil', to: '/', Icon: House }, { name: 'Explorer', words: 'genres filtres trouver', to: '/books', Icon: Compass }, { name: 'Auteurs et narrateurs', words: 'personnes artistes studios', to: '/people', Icon: Feather },
  { name: 'Mes lectures', words: 'historique lus à lire en cours', to: '/history', Icon: History }, { name: 'Mes passages', words: 'surligner notes signets citations', to: '/history?tab=passages', Icon: BookOpen }, { name: 'Sur cet appareil', words: 'hors ligne télécharger', to: '/kept', Icon: Smartphone },
  { name: 'Sources et crédits', words: 'licences', to: '/sources', Icon: Info }, { name: 'Recherche', to: '/search', Icon: Search },
  mine('theme', 'Thème', 'couleurs sombre clair apparence'), mine('logo', 'Logo', 'mascotte hibou'), mine('font', 'Police', 'lettres caractères dyslexie'), mine('rows', 'Ce que montre l\'accueil', 'rangées ordre cacher bibliothèque'), mine('carousel', 'Carrousel de l\'accueil', 'bannière'), mine('songs', 'Musique des pages', 'son thème musical'),
  mine('journal', 'Journal de lecture', 'historique vie privée effacer exporter'), mine('apps', 'Autres applications', 'mihon koreader opds kobo liseuse'), mine('devices', 'Mes appareils', 'déconnecter sessions'), mine('email', 'Courriel', 'adresse mail'), mine('lang', 'Langue', 'traduction english français'), mine('accounts', 'Comptes reliés', 'discord'), mine('password', 'Mot de passe', 'sécurité connexion'),
  ...ADMIN_GROUPS.flatMap(g => g.links).map(l => ({ name: l.name, words: l.words, to: l.to, Icon: l.Icon, admin: true, of: 'Administration' })),
  card('/admin', 'server', 'Serveur', 'version redémarrer mise à jour mémoire'), card('/admin', 'scan', 'Scan', 'analyser fichiers nouveaux'), card('/admin', 'security', 'Sécurité', 'tentatives connexion bloquer adresse'),
  card('/admin/metadata', 'sources', 'Sources par type de bibliothèque', 'anilist google books audible ordre fournisseurs'), card('/admin/metadata', 'keys', 'Sources et clés API', 'comic vine hardcover clé'), card('/admin/metadata', 'pictures', 'Droits et images', 'couvertures bannières'), card('/admin/metadata', 'people', 'Auteurs et œuvres', 'photos notes doublons'), card('/admin/metadata', 'rules', 'Titres des livres', 'saga tome comportement automatique score'),
  card('/admin/care', 'state', 'État des fiches', 'manque score statistiques'), card('/admin/care', 'doubles', 'Livres en double', 'doublons fusionner réunir'), card('/admin/care', 'names', 'Noms', 'auteurs genres renommer fusionner'), card('/admin/care', 'chapters', 'Chapitres douteux', 'livres audio'), card('/admin/care', 'fields', 'Mes champs', 'prêté à étagère personnalisé'), card('/admin/care', 'files', 'Fichiers', 'renommer écrire vérifier'),
  card('/admin/look', 'default', 'Apparence par défaut', 'thème police logo'), card('/admin/look', 'home', 'Page d\'accueil', 'carrousel rangées'), card('/admin/look', 'css', 'CSS personnalisé', 'style'),
  card('/admin/settings', 'general', 'Général', 'nom du serveur mises à jour'), card('/admin/settings', 'signin', 'Connexion', 'connexion rapide code profils portail'), card('/admin/settings', 'single', 'Compte unique (OpenID Connect)', 'oidc sso authentik keycloak authelia'), card('/admin/settings', 'mail', 'Courriel', 'smtp mail mot de passe oublié'), card('/admin/settings', 'apps', 'Autres applications et podcasts', 'mihon koreader opds épisodes'),
  card('/admin/settings', 'scans', 'Scan automatique', 'surveiller dossiers heures'), card('/admin/settings', 'images', 'Images et lecture', 'vignettes qualité cache'), card('/admin/settings', 'folders', 'Dossiers du serveur', 'données métadonnées cache emplacement'),
]
export const SPOT_ICONS = { BellRing, Palette, Gauge }

/** The places whose name, or what one may call them, holds all the words; those that begin with them come first. `say`: a name in the language in use. */
export function findSpots(q: string, admin: boolean, say: (s: string) => string): Spot[] {
  const words = plain(q).split(/\s+/).filter(Boolean); if (words.length === 0) return []
  return SPOTS.filter(s => admin || !s.admin).map(s => { const name = plain(say(s.name)), all = `${name} ${plain(s.name)} ${plain(s.words ?? '')} ${plain(s.of ? say(s.of) : '')}`; return { s, on: words.every(w => all.includes(w)) ? (name.startsWith(words[0]) ? 3 : 0) + (words.every(w => name.includes(w)) ? 2 : 0) + 1 : 0 } })
    .filter(x => x.on > 0).sort((a, b) => b.on - a.on).slice(0, 7).map(x => x.s)
}
