import { useState } from 'react'
import { api } from './api'
import type { TripDetails } from './types'
import { Field, FormError, useSubmit } from './ui'

/** Bilety i vouchery: plik dla jednej osoby albo dla wszystkich; uczestnik widzi w panelu tylko swoje i wspólne. */
export function TicketsCard({ trip, onTrip }: { trip: TripDetails; onTrip: (t: TripDetails) => void }) {
  const [title, setTitle] = useState('')
  const [who, setWho] = useState('')
  const [file, setFile] = useState<File | null>(null)
  const [inputKey, setInputKey] = useState(0)
  const s = useSubmit()
  const list = trip.tickets ?? []
  return (
    <section className="card form tickets">
      <h2>🎟️ Bilety i vouchery</h2>
      <p className="muted small">PDF albo zdjęcie do 5 MB. Uczestnik widzi tylko swoje i wspólne; pliki znikają 36 h po powrocie.</p>
      <form onSubmit={e => {
        e.preventDefault()
        if (!file) return
        s.run(async () => {
          onTrip(await api.addTicket(trip.id, title.trim(), who || null, file))
          setTitle(''); setFile(null); setInputKey(k => k + 1)
        })
      }}>
        <Field label="Nazwa" error={s.field('title')} hint="np. Bilet: Polska – Serbia">
          <input value={title} onChange={e => setTitle(e.target.value)} />
        </Field>
        <Field label="Dla kogo" error={s.field('participantId')}>
          <select value={who} onChange={e => setWho(e.target.value)}>
            <option value="">Wszyscy uczestnicy</option>
            {trip.participants.map(p => <option key={p.id} value={p.id}>{p.fullName}</option>)}
          </select>
        </Field>
        <Field label="Plik">
          <input key={inputKey} type="file" accept="application/pdf,image/jpeg,image/png,image/webp" onChange={e => setFile(e.target.files?.[0] ?? null)} />
        </Field>
        <FormError error={s.error} />
        <button className="primary wide" disabled={s.busy || !file || title.trim().length === 0}>{s.busy ? 'Wgrywanie…' : 'Wgraj'}</button>
      </form>
      {list.length > 0 && <ul className="list ticket-list">
        {list.map(k => (
          <li key={k.id} className="row">
            <span className="grow"><a href={api.ticketUrl(trip.id, k.id)} target="_blank" rel="noreferrer">{k.title}</a>
              <span className="small block muted">{k.participantName ?? 'Wszyscy uczestnicy'} · {Math.max(1, Math.round(k.size / 1024))} KB</span></span>
            <button type="button" className="link-button small danger" onClick={() =>
              confirm(`Usunąć „${k.title}”?`) && s.run(async () => onTrip(await api.deleteTicket(trip.id, k.id)))}>Usuń</button>
          </li>
        ))}
      </ul>}
    </section>
  )
}
