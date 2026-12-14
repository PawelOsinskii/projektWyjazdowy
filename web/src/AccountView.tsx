import { useEffect, useState } from 'react'
import { api } from './api'
import { auth, AuthError, useAuth } from './auth'
import { GuestLinkCard } from './GuestView'
import { MainNav } from './PeopleView'
import { Field, FormError, useSubmit } from './ui'

/** Konto organizatora: kontakt pokazywany w panelu uczestnika, zmiana hasła, wylogowanie. */
export function AccountView() {
  const { email } = useAuth()
  return (
    <main>
      <header className="bar"><h1>Konto</h1></header>
      <MainNav current="account" />
      <OrganizerCard />
      <GuestLinkCard />
      <PasswordCard />
      <section className="card">
        <p className="small muted">Zalogowano jako <strong>{email ?? '…'}</strong></p>
        <button className="wide" onClick={() => void auth.logout().then(() => { location.hash = '#/' })}>Wyloguj</button>
      </section>
    </main>
  )
}

function PasswordCard() {
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [busy, setBusy] = useState(false)
  const [done, setDone] = useState(false)
  const [error, setError] = useState<AuthError | null>(null)
  return (
    <form className="card form" onSubmit={async e => {
      e.preventDefault(); setBusy(true); setError(null); setDone(false)
      try { await auth.changePassword(current, next); setCurrent(''); setNext(''); setDone(true) }
      catch (x) { setError(x instanceof AuthError ? x : new AuthError('Nie udało się.')) }
      finally { setBusy(false) }
    }}>
      <h2>Zmiana hasła</h2>
      <p className="hint">Po zmianie inne urządzenia trzeba zalogować ponownie.</p>
      <Field label="Obecne hasło" error={error?.fields.current}>
        <input type="password" autoComplete="current-password" value={current} onChange={e => setCurrent(e.target.value)} required />
      </Field>
      <Field label="Nowe hasło (min. 10 znaków)" error={error?.fields.new}>
        <input type="password" autoComplete="new-password" value={next} onChange={e => setNext(e.target.value)} required minLength={10} />
      </Field>
      {error && Object.keys(error.fields).length === 0 && <p className="error" role="alert">{error.message}</p>}
      <div className="actions">
        {done && <span className="positive small">Hasło zmienione ✓</span>}
        <span className="grow" />
        <button className="primary" disabled={busy}>Zmień hasło</button>
      </div>
    </form>
  )
}

function OrganizerCard() {
  const [name, setName] = useState('')
  const [phone, setPhone] = useState('')
  const [saved, setSaved] = useState(false)
  const s = useSubmit()
  useEffect(() => { api.organizer().then(o => { setName(o.name); setPhone(o.phone) }, () => {}) }, [])
  return (
    <form className="card form" onSubmit={e => { e.preventDefault(); s.run(async () => { await api.saveOrganizer({ name, phone }); setSaved(true) }) }}>
      <h2>Twój kontakt w panelu uczestnika</h2>
      <p className="hint">Uczestnicy zobaczą imię, przycisk WhatsApp i numer do zadzwonienia.</p>
      <div className="grid2">
        <Field label="Imię" error={s.field('name')}>
          <input value={name} onChange={e => { setName(e.target.value); setSaved(false) }} maxLength={100} />
        </Field>
        <Field label="Telefon" error={s.field('phone')}>
          <input type="tel" value={phone} onChange={e => { setPhone(e.target.value); setSaved(false) }} placeholder="+48 600 100 200" maxLength={30} />
        </Field>
      </div>
      <FormError error={s.error} />
      <div className="actions">
        {saved && <span className="positive small">Zapisano ✓</span>}
        <span className="grow" />
        <button className="primary" disabled={s.busy}>Zapisz</button>
      </div>
    </form>
  )
}
