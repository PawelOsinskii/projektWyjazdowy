import { useCallback, useEffect, useState, useSyncExternalStore } from 'react'
import { engine } from './api'
import type { Category, TripDetails, TripListItem } from './types'

/** Stan kolejki i sieci (pasek stanu). */
export const useSyncStatus = () => useSyncExternalStore(engine.subscribe, engine.getStatus)

/**
 * Dane: najpierw od razu to, co zapisane w telefonie, potem świeże z serwera.
 * Po każdej zmianie w kolejce (wysłanie, odrzucenie) widok odświeża się sam.
 */
function useOfflineData<T>(read: () => Promise<T | null>, refresh: () => Promise<true | false | { message: string }>, missing: string) {
  const [data, setData] = useState<T | null>(null)
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(true)

  const load = useCallback(async (alive: () => boolean) => {
    setError('')
    setLoading(true)
    const cached = await read()
    if (!alive()) return
    if (cached) setData(cached)
    const r = await refresh()
    if (!alive()) return
    const fresh = await read()
    setData(fresh)
    if (r === false && !fresh) setError(missing)
    else if (r !== true && r !== false && !fresh) setError(r.message)
    setLoading(false)
  }, [read, refresh, missing])

  useEffect(() => {
    let alive = true
    void load(() => alive)
    const unsubscribe = engine.subscribe(() => { void read().then(v => { if (alive && v) setData(v) }) })
    return () => { alive = false; unsubscribe() }
  }, [load, read])

  return { data, setData, error, loading, reload: () => load(() => true) }
}

export function useTrip(id: string) {
  const read = useCallback(() => engine.tripView(id), [id])
  const refresh = useCallback(() => engine.refreshTrip(id), [id])
  return useOfflineData<TripDetails>(read, refresh, 'Brak internetu, a tego wyjazdu nie ma jeszcze w telefonie.')
}

const readTrips = () => engine.listView()
export const useTrips = () =>
  useOfflineData<TripListItem[]>(readTrips, engine.refreshTrips, 'Brak internetu, a listy wyjazdów nie ma jeszcze w telefonie.')

const readCategories = () => engine.categoriesView()
export const useCategories = () => useOfflineData<Category[]>(readCategories, engine.refreshCategories, '')
