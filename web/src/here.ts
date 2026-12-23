import { useEffect, useSyncExternalStore } from 'react'

// Which library the page on screen belongs to: the page of a series or of a book says so, and its tab gets the bookmark.
let here: number | null = null
const listeners = new Set<() => void>()
const set = (id: number | null) => { if (id !== here) { here = id; listeners.forEach(l => l()) } }

export const useHere = () => useSyncExternalStore(l => { listeners.add(l); return () => { listeners.delete(l) } }, () => here)
export function useInLibrary(id: number | undefined) {
  useEffect(() => { set(id ?? null); return () => set(null) }, [id])
}
