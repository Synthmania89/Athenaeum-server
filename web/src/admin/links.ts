import { BookText, Gauge, KeyRound, Library, Package, Settings, Users, type LucideIcon } from 'lucide-react'

/** The pages of the administration, in the order of the menus. The names are translated where they are shown. */
export const ADMIN_LINKS: { to: string; name: string; Icon: LucideIcon }[] = [
  { to: '/admin', name: 'Tableau de bord', Icon: Gauge },
  { to: '/admin/libraries', name: 'Bibliothèques', Icon: Library },
  { to: '/admin/metadata', name: 'Métadonnées', Icon: BookText },
  { to: '/admin/users', name: 'Utilisateurs', Icon: Users },
  { to: '/admin/plugins', name: 'Plugins', Icon: Package },
  { to: '/admin/apikeys', name: 'Clés API', Icon: KeyRound },
  { to: '/admin/settings', name: 'Réglages', Icon: Settings },
]
