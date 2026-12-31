import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { RouterProvider } from '@tanstack/react-router'
import { StrictMode, useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { AuthGate } from './auth'
import { followPages } from './components/BackForward'
import { getLang, ready } from './i18n'
import { PlayerProvider } from './player/Player'
import { rememberPlaces } from './whereabouts'
import { readyToRead, router } from './router'
import { applyTheme, savedTheme } from './theme'
import { applyCardSize } from './cardSize'
import { applyFont, hasOwnFont, savedFont } from './fonts'
import '@fontsource/uncial-antiqua/latin-400.css'
import '@fontsource/cinzel-decorative/latin-900.css'
import './styles.css'
import './install'
import { bindNavigate, installGlobal, setRoute } from './ext'

applyTheme(savedTheme(), false)
applyFont(savedFont(), hasOwnFont())
applyCardSize()
window.addEventListener('ath:prefs', () => applyCardSize())

// window.Athenaeum for plugin scripts, before any of them loads.
installGlobal()
// Once the first page is there, and the browser has nothing better to do.
window.addEventListener('load', () => setTimeout(() => ('requestIdleCallback' in window ? requestIdleCallback(readyToRead, { timeout: 4000 }) : readyToRead()), 1500))
// A window that is opened after an update of the server asks for a file that is not there any more: the page is loaded again, once.
window.addEventListener('vite:preloadError', e => {
  try {
    if (!navigator.onLine || Date.now() - Number(sessionStorage.getItem('ath.again') ?? 0) < 60_000) return
    sessionStorage.setItem('ath.again', String(Date.now())); e.preventDefault(); location.reload()
  } catch { /* storage off: once could become for ever */ }
})
bindNavigate(p => void router.navigate({ to: p } as never))
followPages(router.history)
rememberPlaces(router.history)
router.subscribe('onResolved', e => setRoute(e.toLocation.pathname))

const queryClient = new QueryClient({
  defaultOptions: { queries: { staleTime: 20_000, refetchOnWindowFocus: false, retry: (n, e) => n < 1 && (e as { status?: number }).status !== 404 } },
})

window.addEventListener('ath:reload', () => void queryClient.invalidateQueries())

/** Changing language redraws every page; the audio player above keeps playing. */
function Localized() {
  const [lang, setLang] = useState(getLang())
  useEffect(() => {
    const on = () => setLang(getLang())
    window.addEventListener('ath:lang', on)
    return () => window.removeEventListener('ath:lang', on)
  }, [])
  return (
    <AuthGate key={lang}>
      <RouterProvider router={router} />
    </AuthGate>
  )
}

void ready.then(() => createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <PlayerProvider>
        <Localized />
      </PlayerProvider>
    </QueryClientProvider>
  </StrictMode>,
))
