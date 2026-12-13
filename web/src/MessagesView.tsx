import { useEffect, useState } from 'react'
import { api } from './api'
import type { MessageItem } from './types'
import { MainNav } from './PeopleView'
import { FormError, useSubmit } from './ui'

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
    </main>
  )
}

