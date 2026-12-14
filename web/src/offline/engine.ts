import type { Category, TripDetails, TripListItem } from '../types'
import { applyToCategories, applyToList, applyToTrip, request, tripFromCreate, type Op, type Request } from './ops'
import { problem, problemText, type Problem } from './problem'
import type { Store } from './store'

export type HttpResult =
  | { kind: 'ok'; status: number; data: unknown }
  | { kind: 'error'; status: number; data: unknown }
  | { kind: 'network' }
export type Http = (req: Request) => Promise<HttpResult>

/** Serwer odrzucił zmianę (np. walidacja) – pokazujemy przy formularzu, zmiana nie trafia do kolejki. */
export class RequestError extends Error {
  constructor(public problem: Problem) { super(problem.message) }
}

export type Status = {
  /** false – brak sieci albo serwer nie odpowiada. */
  online: boolean
  pending: number
  failed: Op[]
  syncing: boolean
  lastSync: string | null
}

export type NewOp = Omit<Op, 'key' | 'createdAt' | 'status' | 'error'>

const isPending = (o: Op) => o.status === 'pending'
const isDelete = (o: Op) => request(o).method === 'DELETE'

/**
 * Kolejka zmian i dane offline.
 * Widok = ostatnie dane z serwera + nałożone zmiany czekające w kolejce (bez przeliczania – to robi serwer).
 */
export class SyncEngine {
  status: Status = { online: true, pending: 0, failed: [], syncing: false, lastSync: null }
  private listeners = new Set<() => void>()
  private flushing: Promise<void> | null = null
  private again = false

  constructor(private store: Store, private http: Http, private now = () => new Date().toISOString()) {}

  subscribe = (fn: () => void) => {
    this.listeners.add(fn)
    return () => { this.listeners.delete(fn) }
  }
  getStatus = () => this.status

  private set(patch: Partial<Status>) {
    this.status = { ...this.status, ...patch }
    this.listeners.forEach(f => f())
  }

  async init() { await this.counts() }

  private async counts() {
    const ops = await this.store.ops()
    this.set({ pending: ops.filter(isPending).length, failed: ops.filter(o => o.status === 'failed') })
  }

  // --- Odczyt ---

  async tripView(id: string): Promise<TripDetails | null> {
    const snap = await this.store.get<TripDetails>(`trip:${id}`)
    const categories = await this.categoriesView()
    const ops = (await this.store.ops()).filter(o => isPending(o) && o.tripId === id)
    let d = snap?.data ?? null
    for (const op of ops) {
      if (op.kind === 'createTrip') d ??= tripFromCreate(op)
      else if (op.kind === 'deleteTrip') return null
      else if (d) d = applyToTrip(d, op, categories)
    }
    return d && { ...d, pendingChanges: ops.length, savedAt: snap?.savedAt ?? null }
  }

  /** null – brak zapisanych danych. */
  async listView(): Promise<TripListItem[] | null> {
    const snap = await this.store.get<TripListItem[]>('trips')
    const ops = (await this.store.ops()).filter(o => isPending(o) && o.tripId !== null)
    if (!snap && !ops.some(o => o.kind === 'createTrip')) return null
    return ops.reduce(applyToList, snap?.data ?? [])
  }

  async categoriesView(): Promise<Category[]> {
    const snap = await this.store.get<Category[]>('categories')
    const ops = (await this.store.ops()).filter(o => isPending(o) && o.tripId === null)
    return ops.reduce(applyToCategories, snap?.data ?? [])
  }

  async savedAt(key: string) { return (await this.store.get(key))?.savedAt ?? null }

  /** true – pobrano; false – brak sieci (zostają zapisane dane); Problem – serwer odpowiedział błędem. */
  private async fetchInto(key: string, url: string): Promise<true | false | Problem> {
    const r = await this.http({ method: 'GET', url })
    if (r.kind === 'network' || (r.kind === 'error' && r.status >= 500)) {
      this.set({ online: false })
      return false
    }
    this.backOnline()
    if (r.kind === 'error') {
      if (r.status === 404) await this.store.del(key)
      return problem(r.status, r.data)
    }
    await this.store.put(key, r.data, this.now())
    return true
  }

  refreshTrips = () => this.fetchInto('trips', '/api/trips')
  refreshTrip = (id: string) => this.fetchInto(`trip:${id}`, `/api/trips/${id}`)
  refreshCategories = () => this.fetchInto('categories', '/api/cost-categories')

  /** Tekst planu na WhatsAppa (query – zakres, np. „scope=all”); bez sieci – ostatnio pobrany (cached: true). */
  async message(tripId: string, query = ''): Promise<{ text: string; cached: boolean } | null> {
    const key = `message:${tripId}${query ? '?' + query : ''}`
    const r = await this.fetchInto(key, `/api/trips/${tripId}/message${query ? '?' + query : ''}`)
    if (r !== true && r !== false) throw new RequestError(r)
    const snap = await this.store.get<{ text: string }>(key)
    return snap ? { text: snap.data.text, cached: r === false } : null
  }

  private backOnline() {
    if (this.status.online) return
    this.set({ online: true })
    void this.flush()
  }

  // --- Zapis ---

  /**
   * Zmiana: gdy jest sieć i kolejka jest pusta – wysyła od razu (błąd walidacji → RequestError do formularza);
   * w przeciwnym razie odkłada do kolejki, żeby zachować kolejność zmian.
   */
  async mutate(input: NewOp): Promise<void> {
    const op: Op = { ...input, createdAt: this.now(), status: 'pending' }
    if ((await this.store.ops()).some(isPending)) {
      await this.enqueue(op)
      void this.flush()
      return
    }
    const r = await this.http(request(op))
    if (r.kind === 'network' || (r.kind === 'error' && r.status >= 500)) {
      this.set({ online: false })
      await this.enqueue(op)
      return
    }
    if (!this.status.online) this.set({ online: true })
    if (r.kind === 'error' && !(r.status === 404 && isDelete(op))) throw new RequestError(problem(r.status, r.data))
    await this.applied(op, r.kind === 'ok' ? r.data : null)
  }

  private async enqueue(op: Op) {
    await this.store.addOp(op)
    await this.counts()
  }

  /** Zapisuje odpowiedź serwera po udanej zmianie. */
  private async applied(op: Op, data: unknown) {
    const now = this.now()
    const list = await this.store.get<TripListItem[]>('trips')
    if (op.kind === 'deleteTrip') {
      await this.store.del(`trip:${op.tripId}`)
      if (list) await this.store.put('trips', list.data.filter(t => t.id !== op.tripId), list.savedAt)
    } else if (op.tripId === null) {
      if (Array.isArray(data)) await this.store.put('categories', data, now)
    } else if (data) {
      const d = data as TripDetails
      await this.store.put(`trip:${d.id}`, d, now)
      if (list) {
        // Pola liczone tylko w liście (licznik dni, odprawy) zostają do następnego pobrania listy.
        const item = (old?: TripListItem): TripListItem => ({ ...old, id: d.id, name: d.name, organized: d.organized,
          summary: d.summary, period: d.period, theme: d.theme?.theme ?? old?.theme })
        const items = list.data.some(t => t.id === d.id) ? list.data.map(t => (t.id === d.id ? item(t) : t)) : [...list.data, item()]
        await this.store.put('trips', items, list.savedAt)
      }
    }
    this.set({ lastSync: now })
  }

  /**
   * Wysyła kolejkę po kolei. Brak sieci lub błąd serwera – przerwa do następnej próby.
   * Wywołanie w trakcie wysyłki (np. sieć właśnie wróciła) powoduje jeszcze jedno przejście po jej końcu.
   */
  flush(): Promise<void> {
    if (this.flushing) {
      this.again = true
      return this.flushing
    }
    this.flushing = (async () => {
      do {
        this.again = false
        await this.sendQueue()
      } while (this.again)
    })().finally(() => { this.flushing = null })
    return this.flushing
  }

  private async sendQueue() {
    const ops = (await this.store.ops()).filter(isPending)
    if (ops.length === 0) return
    this.set({ syncing: true })
    try {
      for (const op of ops) {
        const r = await this.http(request(op))
        if (r.kind === 'network') { this.set({ online: false }); return }
        if (r.kind === 'error' && r.status >= 500) {
          await this.store.updateOp({ ...op, error: 'Serwer chwilowo nie odpowiada – spróbuję ponownie.' })
          this.set({ online: false })
          return
        }
        if (!this.status.online) this.set({ online: true })
        if (r.kind === 'error' && !(r.status === 404 && isDelete(op))) {
          await this.store.updateOp({ ...op, status: 'failed', error: problemText(problem(r.status, r.data)) })
        } else {
          await this.store.removeOp(op.key!)
          await this.applied(op, r.kind === 'ok' ? r.data : null)
        }
        await this.counts()
      }
    } finally {
      await this.counts()
      this.set({ syncing: false })
    }
  }

  /** Odrzucenie zmiany, której serwer nie przyjął (albo której użytkownik już nie chce). */
  async discard(key: number) {
    await this.store.removeOp(key)
    await this.counts()
  }

  async retry(key: number) {
    const op = (await this.store.ops()).find(o => o.key === key)
    if (op) await this.store.updateOp({ ...op, status: 'pending', error: undefined })
    await this.counts()
    await this.flush()
  }
}
