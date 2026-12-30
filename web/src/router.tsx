import { createRootRoute, createRoute, createRouter, Outlet } from '@tanstack/react-router'
import { AdminDashboard, AdminLook, AdminMetadata, AdminSettings } from './admin/Admin'
import { AdminApiKeys, AdminUsers } from './admin/Users'
import { AdminObservatory } from './admin/Observatory'
import { AdminLibraries } from './admin/Libraries'
import { AdminFolders } from './admin/Folders'
import { AdminCare } from './admin/Care'
import { AdminQuay } from './admin/Quay'
import { AdminChanges, AdminTasks } from './admin/Tasks'
import { ChaptersPage } from './pages/Chapters'
import { AdminPlugins } from './admin/Plugins'
import { AdminReview } from './admin/Review'
import { type Right } from './api'
import { useMay, useMe } from './auth'
import { PluginPageView } from './components/ExtSlots'
import { Layout } from './components/Layout'
import { Owl } from './components/Logo'
import { BooksPage } from './pages/Books'
import { clean, type Filter } from './find'
import { GroupPage } from './pages/Group'
import { HomePage } from './pages/Home'
import { ItemPage } from './pages/Item'
import { KeptPage } from './pages/Kept'
import { LibraryPage } from './pages/Library'
import { SearchPage } from './pages/Search'
import { SeriesPage } from './pages/Series'
import { ReadingsPage, type ReadingsTab } from './pages/Readings'
import { ProfilePage } from './pages/Profile'
import { PeoplePage, PersonPage } from './pages/People'
import { SourcesPage } from './pages/Sources'
import { PodcastPage } from './podcasts/Podcasts'
import { ReaderPage } from './reader/Reader'
import { t } from './i18n'

const root = createRootRoute({ component: () => <Outlet />, notFoundComponent: () => <div className="pt-28 text-center text-dim"><Owl pose="oops" size={260} className="mb-4" />{t('Page introuvable.')}</div> })
const shell = createRoute({ getParentRoute: () => root, id: 'shell', component: Layout })

function AdminOnly({ children }: { children: React.ReactNode }) {
  const me = useMe()
  return me.isAdmin ? <>{children}</> : <div className="pt-32 text-center text-dim">{t('Réservé aux administrateurs.')}</div>
}
/** Pages that somebody may open without being an administrator, when they were given the right. */
function Needs({ right, children }: { right: Right; children: React.ReactNode }) { return useMay()(right) ? <>{children}</> : <div className="pt-32 text-center text-dim">{t('Votre compte ne permet pas cela.')}</div> }
const admin = (path: string, C: () => React.ReactNode) => createRoute({ getParentRoute: () => shell, path, component: () => <AdminOnly><C /></AdminOnly> })

const routeTree = root.addChildren([
  shell.addChildren([
    createRoute({ getParentRoute: () => shell, path: '/', component: HomePage }),
    createRoute({ getParentRoute: () => shell, path: '/library/$id', component: LibraryPage }),
    createRoute({ getParentRoute: () => shell, path: '/series/$id', component: SeriesPage }),
    createRoute({ getParentRoute: () => shell, path: '/group/$id', component: GroupPage }),
    createRoute({ getParentRoute: () => shell, path: '/item/$id', component: ItemPage }),
    createRoute({ getParentRoute: () => shell, path: '/search', component: SearchPage, validateSearch: (s: Record<string, unknown>) => ({ q: typeof s.q === 'string' ? s.q : '' }) }),
    createRoute({ getParentRoute: () => shell, path: '/profile', component: ProfilePage }),
    createRoute({ getParentRoute: () => shell, path: '/history', component: ReadingsPage, validateSearch: (s: Record<string, unknown>): { tab?: ReadingsTab; item?: number } => ({ ...(typeof s.tab === 'string' ? { tab: s.tab as ReadingsTab } : {}), ...(Number(s.item) > 0 ? { item: Number(s.item) } : {}) }) }),
    createRoute({ getParentRoute: () => shell, path: '/kept', component: KeptPage }),
    createRoute({ getParentRoute: () => shell, path: '/books', component: BooksPage, validateSearch: (s: Record<string, unknown>): Filter => clean(Object.fromEntries(Object.entries(s).map(([k, v]) => [k, v == null ? undefined : String(v)]))) }),
    createRoute({ getParentRoute: () => shell, path: '/people', component: PeoplePage }),
    createRoute({ getParentRoute: () => shell, path: '/person/$id', component: PersonPage }),
    createRoute({ getParentRoute: () => shell, path: '/sources', component: SourcesPage }),
    createRoute({ getParentRoute: () => shell, path: '/podcast/$id', component: PodcastPage }),
    createRoute({ getParentRoute: () => shell, path: '/p/$plugin/$page', component: PluginPageView }),
    createRoute({ getParentRoute: () => shell, path: '/p/$plugin/$page/$', component: PluginPageView }),
    admin('/admin', AdminDashboard),
    admin('/admin/observatory', AdminObservatory),
    admin('/admin/apikeys', AdminApiKeys),
    admin('/admin/care', AdminCare),
    admin('/admin/tasks', AdminTasks),
    admin('/admin/changes', AdminChanges),
    createRoute({ getParentRoute: () => shell, path: '/admin/quay', component: () => <Needs right="shelve"><AdminQuay /></Needs> }),
    createRoute({ getParentRoute: () => shell, path: '/chapters/$id', component: () => <Needs right="edit"><ChaptersPage /></Needs> }),
    admin('/admin/libraries', AdminLibraries),
    admin('/admin/folders/$id', AdminFolders),
    admin('/admin/review/$id', AdminReview),
    admin('/admin/metadata', AdminMetadata),
    admin('/admin/users', AdminUsers),
    admin('/admin/look', AdminLook),
    admin('/admin/settings', AdminSettings),
    admin('/admin/plugins', AdminPlugins),
  ]),
  createRoute({ getParentRoute: () => root, path: '/read/$id', component: ReaderPage }),
])

/** The server tells us where we live with <base href> ("/" or "/srv/"). */
const basepath = new URL(document.baseURI).pathname.replace(/\/$/, '') || '/'

export const router = createRouter({ routeTree, basepath, defaultPreload: 'intent', scrollRestoration: true })
