import { openDB, type IDBPDatabase } from 'idb'
import type { Op } from './ops'

export type Snapshot<T> = { data: T; savedAt: string }

/** Magazyn: ostatnie dane z serwera (cache) i kolejka zmian do wysłania (outbox). */
export interface Store {
  get<T>(key: string): Promise<Snapshot<T> | undefined>
  put<T>(key: string, data: T, savedAt: string): Promise<void>
  del(key: string): Promise<void>
  /** Kolejka w kolejności dodania. */
  ops(): Promise<Op[]>
  addOp(op: Op): Promise<number>
  updateOp(op: Op): Promise<void>
  removeOp(key: number): Promise<void>
}

/** W pamięci – do testów i gdy przeglądarka nie daje IndexedDB (np. tryb prywatny). */
export class MemoryStore implements Store {
  cache = new Map<string, Snapshot<unknown>>()
  outbox: Op[] = []
  private next = 1
  async get<T>(key: string) { return this.cache.get(key) as Snapshot<T> | undefined }
  async put<T>(key: string, data: T, savedAt: string) { this.cache.set(key, { data, savedAt }) }
  async del(key: string) { this.cache.delete(key) }
  async ops() { return this.outbox.map(o => ({ ...o })) }
  async addOp(op: Op) { const key = this.next++; this.outbox.push({ ...op, key }); return key }
  async updateOp(op: Op) { this.outbox = this.outbox.map(o => (o.key === op.key ? { ...op } : o)) }
  async removeOp(key: number) { this.outbox = this.outbox.filter(o => o.key !== key) }
}

export class IdbStore implements Store {
  private constructor(private db: IDBPDatabase) {}

  static async open(): Promise<Store> {
    try {
      const db = await openDB('wyjazdy', 1, {
        upgrade(db) {
          db.createObjectStore('cache')
          db.createObjectStore('outbox', { keyPath: 'key', autoIncrement: true })
        },
      })
      return new IdbStore(db)
    } catch {
      return new MemoryStore()
    }
  }

  get<T>(key: string) { return this.db.get('cache', key) as Promise<Snapshot<T> | undefined> }
  async put<T>(key: string, data: T, savedAt: string) { await this.db.put('cache', { data, savedAt }, key) }
  async del(key: string) { await this.db.delete('cache', key) }
  ops() { return this.db.getAll('outbox') as Promise<Op[]> }
  async addOp(op: Op) {
    const { key: _, ...rest } = op
    return (await this.db.add('outbox', rest)) as number
  }
  async updateOp(op: Op) { await this.db.put('outbox', op) }
  async removeOp(key: number) { await this.db.delete('outbox', key) }
}
