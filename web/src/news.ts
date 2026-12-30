import { AudioLines, BookHeart, Boxes, CloudOff, History, Images, Library, MapPinned, MessagesSquare, Palette, ShieldCheck, TabletSmartphone, type LucideIcon } from 'lucide-react'
import { savePref } from './userPrefs'

/**
 * What is worth being shown once after an update: a few things, in the words of whoever reads, each with the place where it is. A new version that
 * brings something changes VERSION and the list; a version that only repairs changes nothing here.
 */
export const VERSION = '4.1'
export interface New { icon: LucideIcon; title: string; text: string; to?: string; hash?: string; admin?: boolean }
export const NEWS: New[] = [
  { icon: BookHeart, title: 'Un lecteur refait', text: 'Surlignez, notez, cherchez dans le livre, faites-vous lire à voix haute. Tout se retrouve dans « Mes passages ».', to: '/history', hash: '' },
  { icon: History, title: 'Votre histoire de lecture', text: 'Ce que vous avez lu, quand, et vos étoiles. Elle n\'est qu\'à vous, et un bouton l\'arrête.', to: '/history' },
  { icon: Library, title: 'Aéré, compact ou en liste', text: 'Le bouton d\'affichage, en haut à droite, change les cartes, les listes et leur densité.' },
  { icon: AudioLines, title: 'Écouter mieux', text: 'Une file d\'attente, la vitesse au centième, les chapitres en détail, l\'envoi vers une enceinte, et le texte qui suit la voix.' },
  { icon: Images, title: 'BD case par case', text: 'Sur un petit écran, une case à la fois, dans l\'ordre.' },
  { icon: CloudOff, title: 'Sans connexion, partout', text: 'Un livre gardé s\'ouvre sans le serveur, dans le navigateur aussi.', to: '/kept' },
  { icon: Palette, title: 'Un profil rangé', text: 'Thèmes, logos et polices par familles, et des sections qui se replient.', to: '/profile' },
  { icon: TabletSmartphone, title: 'KOReader et Kobo', text: 'Vos étagères sur la liseuse ; la page et les passages reviennent ici.', to: '/profile', hash: 'apps' },
  { icon: ShieldCheck, title: 'Des droits précis', text: 'Ce que chacun peut faire, des invitations par lien, une limite d\'âge, un compte unique pour la maison.', to: '/admin/users', admin: true },
  { icon: Boxes, title: 'Le quai et l\'entretien', text: 'Les fichiers qui arrivent attendent votre accord ; doublons, noms et chapitres se corrigent au même endroit.', to: '/admin/quay', admin: true },
  { icon: MapPinned, title: 'L\'Observatoire', text: 'Le serveur, la lecture et le trafic en images. Des totaux, jamais des titres.', to: '/admin/observatory', admin: true },
  { icon: MessagesSquare, title: 'Six nouveaux plugins', text: 'Journal, Atlas, Kobo, Liens, Import et Compagnon, dans le catalogue.', to: '/admin/plugins', admin: true },
]
const SEEN = 'ath.news.seen'
export const seen = () => { try { return localStorage.getItem(SEEN) } catch { return VERSION } }
export const markSeen = () => { if (seen() !== VERSION) savePref(SEEN, VERSION); window.dispatchEvent(new Event('ath:news')) }
