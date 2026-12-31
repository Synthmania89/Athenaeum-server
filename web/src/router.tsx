import { createRootRoute, createRoute, createRouter, lazyRouteComponent, Outlet } from '@tanstack/react-router'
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
import { LibraryPage } from './pages/Library'
import { SearchPage } from './pages/Search'
import { SeriesPage } from './pages/Series'
import type { ReadingsTab } from './pages/Readings'
import { PodcastPage } from './podcasts/Podcasts'
import { t } from './i18n'

const root = createRootRoute({ component: () => <Outlet />, notFoundComponent: () => <div className="pt-28 text-center text-dim"><Owl pose="oops" size={260} className="mb-4" />{t('Page introuvable.')}</div> })
const shell = createRoute({ getParentRoute: () => root, id: 'shell', component: Layout })

function AdminOnly({ children }: { children: React.ReactNode }) {
  const me = useMe()
  return me.isAdmin ? <>{children}</> : <div className="pt-32 text-center text-dim">{t('Réservé aux administrateurs.')}</div>
}
/** Pages that somebody may open without being an administrator, when they were given the right. */
function Needs({ right, children }: { right: Right; children: React.ReactNode }) { return useMay()(right) ? <>{children}</> : <div className="pt-32 text-center text-dim">{t('Votre compte ne permet pas cela.')}</div> }

/**
 * What everybody opens first is in the main script: the home page, a library, a book, a search. The rest comes when somebody points at its link, or goes there:
 * the administration alone is as heavy as all of that. A server that was updated has other files: the page is loaded again, once.
 */
type Page = () => React.ReactNode
const page = <N extends string>(load: () => Promise<Record<N, Page>>, name: N) => lazyRouteComponent(load as () => Promise<Record<string, Page>>, name)
function inside(C: ReturnType<typeof page>, wrap: (page: React.ReactNode) => React.ReactNode) {
  const Wrapped = () => wrap(<C />)
  return Object.assign(Wrapped, { preload: async () => { await C.preload?.() } })
}
const admin = <N extends string>(path: string, load: () => Promise<Record<N, Page>>, name: N) => createRoute({ getParentRoute: () => shell, path, component: inside(page(load, name), p => <AdminOnly>{p}</AdminOnly>) })
const reader = page(() => import('./reader/Reader'), 'ReaderPage')
/** The reader is fetched when there is nothing else to do: a book opens at once. */
export const readyToRead = () => void reader.preload?.()

const routeTree = root.addChildren([
  shell.addChildren([
    createRoute({ getParentRoute: () => shell, path: '/', component: HomePage }),
    createRoute({ getParentRoute: () => shell, path: '/library/$id', component: LibraryPage }),
    createRoute({ getParentRoute: () => shell, path: '/series/$id', component: SeriesPage }),
    createRoute({ getParentRoute: () => shell, path: '/group/$id', component: GroupPage }),
    createRoute({ getParentRoute: () => shell, path: '/item/$id', component: ItemPage }),
    createRoute({ getParentRoute: () => shell, path: '/search', component: SearchPage, validateSearch: (s: Record<string, unknown>) => ({ q: typeof s.q === 'string' ? s.q : '' }) }),
    createRoute({ getParentRoute: () => shell, path: '/profile', component: page(() => import('./pages/Profile'), 'ProfilePage') }),
    createRoute({ getParentRoute: () => shell, path: '/history', component: page(() => import('./pages/Readings'), 'ReadingsPage'), validateSearch: (s: Record<string, unknown>): { tab?: ReadingsTab; item?: number } => ({ ...(typeof s.tab === 'string' ? { tab: s.tab as ReadingsTab } : {}), ...(Number(s.item) > 0 ? { item: Number(s.item) } : {}) }) }),
    createRoute({ getParentRoute: () => shell, path: '/kept', component: page(() => import('./pages/Kept'), 'KeptPage') }),
    createRoute({ getParentRoute: () => shell, path: '/books', component: BooksPage, validateSearch: (s: Record<string, unknown>): Filter => clean(Object.fromEntries(Object.entries(s).map(([k, v]) => [k, v == null ? undefined : String(v)]))) }),
    createRoute({ getParentRoute: () => shell, path: '/people', component: page(() => import('./pages/People'), 'PeoplePage') }),
    createRoute({ getParentRoute: () => shell, path: '/person/$id', component: page(() => import('./pages/People'), 'PersonPage') }),
    createRoute({ getParentRoute: () => shell, path: '/sources', component: page(() => import('./pages/Sources'), 'SourcesPage') }),
    createRoute({ getParentRoute: () => shell, path: '/podcast/$id', component: PodcastPage }),
    createRoute({ getParentRoute: () => shell, path: '/p/$plugin/$page', component: PluginPageView }),
    createRoute({ getParentRoute: () => shell, path: '/p/$plugin/$page/$', component: PluginPageView }),
    admin('/admin', () => import('./admin/Admin'), 'AdminDashboard'),
    admin('/admin/observatory', () => import('./admin/Observatory'), 'AdminObservatory'),
    admin('/admin/apikeys', () => import('./admin/Users'), 'AdminApiKeys'),
    admin('/admin/care', () => import('./admin/Care'), 'AdminCare'),
    admin('/admin/tasks', () => import('./admin/Tasks'), 'AdminTasks'),
    admin('/admin/changes', () => import('./admin/Tasks'), 'AdminChanges'),
    createRoute({ getParentRoute: () => shell, path: '/admin/quay', component: inside(page(() => import('./admin/Quay'), 'AdminQuay'), p => <Needs right="shelve">{p}</Needs>) }),
    createRoute({ getParentRoute: () => shell, path: '/chapters/$id', component: inside(page(() => import('./pages/Chapters'), 'ChaptersPage'), p => <Needs right="edit">{p}</Needs>) }),
    admin('/admin/libraries', () => import('./admin/Libraries'), 'AdminLibraries'),
    admin('/admin/folders/$id', () => import('./admin/Folders'), 'AdminFolders'),
    admin('/admin/review/$id', () => import('./admin/Review'), 'AdminReview'),
    admin('/admin/metadata', () => import('./admin/Admin'), 'AdminMetadata'),
    admin('/admin/users', () => import('./admin/Users'), 'AdminUsers'),
    admin('/admin/look', () => import('./admin/Admin'), 'AdminLook'),
    admin('/admin/settings', () => import('./admin/Admin'), 'AdminSettings'),
    admin('/admin/plugins', () => import('./admin/Plugins'), 'AdminPlugins'),
  ]),
  createRoute({ getParentRoute: () => root, path: '/read/$id', component: reader }),
])

/** The server tells us where we live with <base href> ("/" or "/srv/"). */
const basepath = new URL(document.baseURI).pathname.replace(/\/$/, '') || '/'

export const router = createRouter({ routeTree, basepath, defaultPreload: 'intent', scrollRestoration: true })
