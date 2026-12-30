import { Activity, Anchor, BookText, ClipboardList, ListChecks, Sparkles, Gauge, KeyRound, Library, Package, Palette, Settings, Users, type LucideIcon } from 'lucide-react'

export interface AdminLink { to: string; name: string; Icon: LucideIcon; /** What else it could be called, for whoever looks for it. */ words?: string }
/** The pages of the administration, in groups, in the order of the menus. The names are translated where they are shown. */
export const ADMIN_GROUPS: { name: string; links: AdminLink[] }[] = [
  { name: 'Vue d\'ensemble', links: [{ to: '/admin', name: 'Tableau de bord', Icon: Gauge, words: 'état serveur scan sécurité' }, { to: '/admin/observatory', name: 'Observatoire', Icon: Activity, words: 'statistiques graphiques trafic processeur mémoire disques visiteurs analyse' }, { to: '/admin/tasks', name: 'Tâches', Icon: ListChecks, words: 'arrière-plan pause en cours ratés' }, { to: '/admin/changes', name: 'Journal des changements', Icon: ClipboardList, words: 'audit historique qui a modifié' }] },
  { name: 'Bibliothèque', links: [{ to: '/admin/libraries', name: 'Bibliothèques', Icon: Library, words: 'dossiers ajouter' }, { to: '/admin/metadata', name: 'Métadonnées', Icon: BookText, words: 'sources fiches' }, { to: '/admin/care', name: 'Entretien', Icon: Sparkles, words: 'doublons noms genres champs renommer vérifier chapitres statistiques' }, { to: '/admin/quay', name: 'Le quai', Icon: Anchor, words: 'ajouter envoyer importer livres glisser' }] },
  { name: 'Comptes', links: [{ to: '/admin/users', name: 'Utilisateurs', Icon: Users, words: 'comptes membres droits 18+' }, { to: '/admin/apikeys', name: 'Clés API', Icon: KeyRound, words: 'applications jeton' }] },
  { name: 'Serveur', links: [{ to: '/admin/look', name: 'Apparence', Icon: Palette, words: 'thème accueil css' }, { to: '/admin/plugins', name: 'Plugins', Icon: Package, words: 'extensions modules' }, { to: '/admin/settings', name: 'Réglages', Icon: Settings, words: 'options configuration' }] },
]
export const ADMIN_LINKS: AdminLink[] = ADMIN_GROUPS.flatMap(g => g.links)
