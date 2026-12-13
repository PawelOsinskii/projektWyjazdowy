import { useState } from 'react'
import { auth, AuthError } from './auth'
import { engine } from './api'

/** Logowanie organizatora; przy pierwszym uruchomieniu – założenie konta (tylko na komputerze z aplikacją). */
export function Login({ setup }: { setup: boolean }) {
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [repeat, setRepeat] = useState('')
  const [code, setCode] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<AuthError | null>(null)

  const submit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (setup && password !== repeat) { setError(new AuthError('Hasła się różnią.', { repeat: 'Hasła się różnią.' })); return }
    setBusy(true); setError(null)
    try {
      await auth.login(email, password, setup, code)
      void engine.flush()
      location.reload()   // widoki pobierają dane od nowa; kolejka zmian zostaje w telefonie
    } catch (x) { setError(x instanceof AuthError ? x : new AuthError('Nie udało się zalogować.')) }
    finally { setBusy(false) }
  }

  return (
    <main className="login">
      <header className="bar"><h1>Wyjazdy</h1></header>
      <form className="card form" onSubmit={submit}>
        <h2>{setup ? 'Załóż konto organizatora' : 'Zaloguj się'}</h2>
        {setup && <p className="hint">Pierwsze uruchomienie: ustaw e-mail i hasło (co najmniej 10 znaków). Kolejnych kont nie da się założyć.</p>}
        <label className={'field' + (error?.fields.email ? ' invalid' : '')}>
          <span className="label">E-mail</span>
          <input type="email" autoComplete="username" value={email} onChange={e => setEmail(e.target.value)} required />
          {error?.fields.email && <span className="field-error">{error.fields.email}</span>}
        </label>
        <label className={'field' + (error?.fields.password ? ' invalid' : '')}>
          <span className="label">Hasło</span>
          <input type="password" autoComplete={setup ? 'new-password' : 'current-password'} value={password}
            onChange={e => setPassword(e.target.value)} required minLength={setup ? 10 : undefined} />
          {error?.fields.password && <span className="field-error">{error.fields.password}</span>}
        </label>
        {setup && (
          <label className={'field' + (error?.fields.repeat ? ' invalid' : '')}>
            <span className="label">Powtórz hasło</span>
            <input type="password" autoComplete="new-password" value={repeat} onChange={e => setRepeat(e.target.value)} required />
          </label>
        )}
        {setup && (
          <label className="field">
            <span className="label">Kod zakładania konta (tylko na serwerze)</span>
            <input value={code} onChange={e => setCode(e.target.value)} autoComplete="off" />
          </label>
        )}
        {error && Object.keys(error.fields).length === 0 && <p className="error" role="alert">{error.message}</p>}
        {error?.fields.repeat && <p className="error" role="alert">{error.fields.repeat}</p>}
        <button className="primary wide" disabled={busy}>{busy ? 'Chwila…' : setup ? 'Załóż konto' : 'Zaloguj'}</button>
        {!setup && <p className="small muted">Zmiany wprowadzone bez połączenia czekają w telefonie i wyślą się po zalogowaniu.</p>}
      </form>
    </main>
  )
}
