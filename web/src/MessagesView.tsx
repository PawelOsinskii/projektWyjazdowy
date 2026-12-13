import { useEffect, useState } from 'react'
import { api } from './api'
import type { MessageItem } from './types'
import { MainNav } from './PeopleView'
import { Field, FormError, useSubmit } from './ui'

/** Wiadomości od uczestników (z panelu) i Twój kontakt pokazywany w panelu. */
export function MessagesView() {
  const [list, setList] = useState<MessageItem[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const s = useSubmit()
  useEffect(() => { api.messages().then(setList, e => setError(e instanceof Error ? e.message : 'Błąd')) }, [])

  return (
    <main>
      <header className="bar"><h1>Wiadomości</h1></header>
      <MainNav current="messages" />
      {error && <p className="error small">{error}</p>}
      <FormError error={s.error} />
      {list?.length === 0 && <p className="empty">Brak wiadomości. Uczestnicy piszą z panelu (osobisty link).</p>}
      <ul className="list">
        {list?.map(m => (
          <li key={m.id} className={'card' + (m.read ? ' past' : '')}>
            <div className="row">
              <strong>{m.personName}</strong>
              <span className="muted small">{new Date(m.createdAt).toLocaleString('pl-PL', { dateStyle: 'short', timeStyle: 'short' })}</span>
            </div>
            {m.tripName && <span className="muted small block">✈ {m.tripName}</span>}
            <p className="message-text">{m.text}</p>
            <div className="actions">
              {!m.read && <button type="button" className="small-button" disabled={s.busy}
                onClick={() => s.run(async () => setList(await api.readMessage(m.id)))}>✓ Przeczytane</button>}
              <span className="grow" />
              <button type="button" className="link-button small danger" disabled={s.busy}
                onClick={() => confirm('Usunąć wiadomość?') && s.run(async () => setList(await api.deleteMessage(m.id)))}>Usuń</button>
            </div>
          </li>
        ))}
      </ul>
      <OrganizerCard />
    </main>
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
