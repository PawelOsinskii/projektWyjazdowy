import { useSyncExternalStore } from 'react'

/** Stan logowania organizatora: unknown – jeszcze nie sprawdzono (albo brak sieci – działamy na zapisanych danych). */
export type AuthState = 'unknown' | 'in' | 'out' | 'setup'

let state: AuthState = 'unknown'
let email: string | null = null
const listeners = new Set<() => void>()
const set = (s: AuthState, e: string | null = email) => { state = s; email = e; listeners.forEach(l => l()) }

/** Serwer odpowiedział 401 na zapytanie organizatora – pokaż logowanie (zmiany zostają w kolejce). */
export const AUTH_EVENT = 'wyjazdy:unauthorized'
addEventListener(AUTH_EVENT, () => set('out'))

type Me = { loggedIn: boolean; email: string | null; setupNeeded: boolean }

export async function checkAuth() {
  try {
    const r = await fetch('/api/auth/me')
    if (!r.ok) return
    const me = (await r.json()) as Me
    set(me.loggedIn ? 'in' : me.setupNeeded ? 'setup' : 'out', me.email)
  } catch { /* brak sieci – zostajemy przy zapisanych danych */ }
}

export class AuthError extends Error {
  constructor(message: string, public fields: Record<string, string> = {}) { super(message) }
}

async function post(url: string, body?: unknown) {
  let r: Response
  try {
    r = await fetch(url, { method: 'POST', headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body) })
  } catch { throw new AuthError('Brak internetu – logowanie wymaga połączenia.') }
  if (r.ok) return r.status === 204 ? null : r.json()
  const p = await r.json().catch(() => ({})) as { title?: string; errors?: Record<string, string[]> }
  const fields = Object.fromEntries(Object.entries(p.errors ?? {}).map(([k, v]) => [k, v[0]]))
  throw new AuthError(p.title && !p.errors ? p.title : Object.values(fields)[0] ?? p.title ?? 'Nie udało się.', fields)
}

export const auth = {
  login: async (e: string, password: string, setup: boolean, setupCode?: string) => {
    const me = await post(setup ? '/api/auth/setup' : '/api/auth/login', { email: e, password, setupCode: setupCode || null }) as Me
    set('in', me.email)
  },
  logout: async () => { await post('/api/auth/logout'); set('out') },
  changePassword: (current: string, next: string) => post('/api/auth/password', { current, new: next }),
}

export function useAuth() {
  const s = useSyncExternalStore(cb => { listeners.add(cb); return () => listeners.delete(cb) }, () => state)
  return { state: s, email }
}
