import { useState } from 'react'
import { api } from './api'
import { copyText } from './format'
import type { TripDetails } from './types'
import { Field, FormError, useSubmit } from './ui'

const when = (iso: string) => new Date(iso).toLocaleString('pl-PL', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })

/** Dla uczestników (widoczne w ich panelu): zbiórka i ogłoszenia z kopiowaniem na WhatsAppa. */
export function ForParticipants({ trip, onTrip }: { trip: TripDetails; onTrip: (t: TripDetails) => void }) {
  const m = trip.meeting
  const [editing, setEditing] = useState(false)
  const [place, setPlace] = useState(m?.place ?? '')
  const [date, setDate] = useState(m?.date ?? '')
  const [time, setTime] = useState(m?.time?.slice(0, 5) ?? '')
  const [note, setNote] = useState(m?.note ?? '')
  const [text, setText] = useState('')
  const [copied, setCopied] = useState<string | null>(null)
  const [packing, setPacking] = useState(trip.packing ?? '')
  const pack = useSubmit()
  const [packSaved, setPackSaved] = useState(false)
  const meet = useSubmit()
  const post = useSubmit()
  const list = trip.announcements ?? []
  return (
    <section className="card form for-participants">
      <h2>📣 Dla uczestników</h2>
      <p className="muted small">Widoczne w panelu każdego uczestnika tego wyjazdu.</p>
      <h3>Zbiórka</h3>
      {!editing
        ? <div className="row">
            <span className="grow">{m?.text ? <><strong>{m.text}</strong>{m.note && <span className="small block muted">{m.note}</span>}</>
              : <span className="muted">Nie ustalono.</span>}</span>
            <button type="button" className="small-button" onClick={() => setEditing(true)}>{m?.text ? 'Zmień' : 'Ustal zbiórkę'}</button>
          </div>
        : <form onSubmit={e => {
            e.preventDefault()
            meet.run(async () => {
              onTrip(await api.setMeeting(trip.id, { place, date: date || null, time: time || null, note }))
              setEditing(false)
            })
          }}>
            <Field label="Miejsce" error={meet.field('place')} hint="np. Lotnisko Chopina, Terminal A">
              <input value={place} onChange={e => setPlace(e.target.value)} />
            </Field>
            <div className="grid2">
              <Field label="Dzień"><input type="date" value={date} onChange={e => setDate(e.target.value)} /></Field>
              <Field label="Godzina"><input type="time" value={time} onChange={e => setTime(e.target.value)} /></Field>
            </div>
            <Field label="Opis" error={meet.field('note')} hint="np. przy kasach LOT, czerwona czapka">
              <input value={note} onChange={e => setNote(e.target.value)} />
            </Field>
            <FormError error={meet.error} />
            <div className="actions">
              <button className="primary" disabled={meet.busy}>Zapisz zbiórkę</button>
              <button type="button" onClick={() => setEditing(false)}>Anuluj</button>
            </div>
          </form>}

      <h3>🎒 Co zabrać</h3>
      <form onSubmit={e => {
        e.preventDefault()
        setPackSaved(false)
        pack.run(async () => { onTrip(await api.setPacking(trip.id, packing)); setPackSaved(true) })
      }}>
        <Field label="Lista" error={pack.field('text')} hint="jedna rzecz w linii – uczestnik odhacza u siebie w telefonie">
          <textarea rows={5} value={packing} onChange={e => { setPacking(e.target.value); setPackSaved(false) }} />
        </Field>
        <FormError error={pack.error} />
        {packSaved && !pack.error && <p className="positive small" role="status">Zapisano.</p>}
        <div className="actions">
          <button className="primary" disabled={pack.busy || packing === (trip.packing ?? '')}>Zapisz listę</button>
          {(trip.packingSuggestions ?? []).length > 0 &&
            <button type="button" onClick={() => {
              const have = new Set(packing.split('\n').map(x => x.trim().toLowerCase()))
              const add = (trip.packingSuggestions ?? []).filter(x => !have.has(x.toLowerCase()))
              setPacking([packing.trim(), ...add].filter(Boolean).join('\n'))
            }}>💡 Podpowiedz</button>}
        </div>
      </form>

      <h3>Ogłoszenia</h3>
      <form onSubmit={e => {
        e.preventDefault()
        post.run(async () => { onTrip(await api.addAnnouncement(trip.id, text.trim())); setText('') })
      }}>
        <Field label="Nowe ogłoszenie" error={post.field('text')}>
          <textarea rows={2} value={text} placeholder="np. Kolacja przesunięta na 20:00" onChange={e => setText(e.target.value)} />
        </Field>
        <FormError error={post.error} />
        <button className="primary wide" disabled={post.busy || text.trim().length === 0}>Opublikuj w panelu uczestników</button>
      </form>
      {list.length > 0 && <ul className="list announcements">
        {list.map(a => (
          <li key={a.id} className="announcement">
            <span className="small muted">{when(a.createdAt)}{a.pending ? ' · czeka na wysłanie' : ''}</span>
            <span className="block">{a.text}</span>
            <span className="actions">
              <button type="button" className="link-button small" onClick={async () => { await copyText(a.whatsApp); setCopied(a.id) }}>
                {copied === a.id ? 'Skopiowano ✓' : '💬 Kopiuj na WhatsAppa'}
              </button>
              <button type="button" className="link-button small danger" onClick={() =>
                confirm('Usunąć ogłoszenie? Zniknie z panelu uczestników.') && post.run(async () => onTrip(await api.deleteAnnouncement(trip.id, a.id)))}>Usuń</button>
            </span>
          </li>
        ))}
      </ul>}
    </section>
  )
}
