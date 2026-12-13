import type { Http } from './engine'
import { IdbStore, type Snapshot, type Store } from './store'
import type { Op } from './ops'
import { AUTH_EVENT } from '../auth'

/** fetch z limitem czasu: przy słabym internecie po 10 s uznajemy, że sieci nie ma (zmiana trafia do kolejki). */
export const fetchHttp: Http = async req => {
  const ctrl = new AbortController()
  const timer = setTimeout(() => ctrl.abort(), 10_000)
  try {
    const r = await fetch(req.url, {
      method: req.method,
      headers: req.body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: req.body === undefined ? undefined : JSON.stringify(req.body),
      signal: ctrl.signal,
    })
    // Sesja organizatora wygasła: logowanie, a zmiany czekają w kolejce jak bez sieci.
    if (r.status === 401 && !req.url.startsWith('/api/panel/') && !req.url.startsWith('/api/auth/')) {
      dispatchEvent(new Event(AUTH_EVENT))
      return { kind: 'network' }
    }
    const data = r.status === 204 ? null : await r.json().catch(() => null)
    return r.ok ? { kind: 'ok', status: r.status, data } : { kind: 'error', status: r.status, data }
  } catch {
    return { kind: 'network' }
  } finally {
    clearTimeout(timer)
  }
}

/** IndexedDB otwierana przy pierwszym użyciu. */
export class LazyStore implements Store {
  private s = IdbStore.open()
  async get<T>(key: string): Promise<Snapshot<T> | undefined> { return (await this.s).get<T>(key) }
  async put<T>(key: string, data: T, savedAt: string) { return (await this.s).put(key, data, savedAt) }
  async del(key: string) { return (await this.s).del(key) }
  async ops() { return (await this.s).ops() }
  async addOp(op: Op) { return (await this.s).addOp(op) }
  async updateOp(op: Op) { return (await this.s).updateOp(op) }
  async removeOp(key: number) { return (await this.s).removeOp(key) }
}
