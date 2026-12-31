import { MoreVertical } from 'lucide-react'
import { lazy, Suspense, type ComponentType, type ReactNode } from 'react'

// The menus and the windows with which a library is corrected: they are heavy, and few people open them. Their script comes when one of them is there.

function later<P extends object>(load: () => Promise<ComponentType<P>>, meanwhile: ReactNode = null) {
  const C = lazy(async () => ({ default: await load() })) as unknown as ComponentType<P>
  return function Later(p: P) { return <Suspense fallback={meanwhile}><C {...p} /></Suspense> }
}
export const AdminMenu = later(() => import('./MetaDialogs').then(m => m.AdminMenu), <span className="btn btn-ghost btn-icon" aria-hidden><MoreVertical size={20} /></span>)
export const PersonOut = later(() => import('./Corrections').then(m => m.PersonOut))
export const PeopleDialog = later(() => import('./PeopleEditor').then(m => m.PeopleDialog))
export const IdentifyPerson = later(() => import('./PeopleEditor').then(m => m.IdentifyPerson))
export const MakerDialog = later(() => import('./ShelfDialogs').then(m => m.MakerDialog))
export const ViewDialog = later(() => import('./ShelfDialogs').then(m => m.ViewDialog))
