import { useState } from 'react'
import { api } from './api'
import type { FlightCheckIns, TripDetails } from './types'
import { FormError, useSubmit } from './ui'

type Props = { trip: TripDetails; onTrip: (t: TripDetails) => void }

/**
 * Checklista odpraw organizatora: przy każdym locie lecący z zaznaczeniem „odprawa zrobiona” i kartą pokładową
 * (wgranie / pokazanie / usunięcie – dopiero po odprawie). Loty, które się już odbyły, są zwinięte.
 */
export function CheckInChecklist({ trip, onTrip }: Props) {
  const [showPast, setShowPast] = useState(false)
  const lists = (trip.checkIns ?? []).filter(l => l.people.length > 0)
  if (lists.length === 0) return null
  const upcoming = lists.filter(l => l.state !== 'departed')
  const past = lists.filter(l => l.state === 'departed')
  return (
    <section className="checkins">
      <h3>🛂 Odprawy</h3>
      {upcoming.map(l => <FlightChecklist key={l.flightId} trip={trip} list={l} onTrip={onTrip} />)}
      {past.length > 0 && <>
        <button className="link-button small" aria-expanded={showPast} onClick={() => setShowPast(!showPast)}>
          {showPast ? '▾' : '▸'} Loty, które się odbyły ({past.length})
        </button>
        {showPast && past.map(l => <FlightChecklist key={l.flightId} trip={trip} list={l} onTrip={onTrip} />)}
      </>}
    </section>
  )
}

function FlightChecklist({ trip, list: l, onTrip }: { trip: TripDetails; list: FlightCheckIns; onTrip: (t: TripDetails) => void }) {
  const s = useSubmit()
  const save = (call: () => Promise<TripDetails>) => s.run(async () => onTrip(await call()))
  const toggle = (participantId: string, done: boolean, hasPass: boolean) => {
    if (!done && hasPass && !confirm('Cofnąć odprawę? Wgrana karta pokładowa też zostanie usunięta.')) return
    void save(() => done ? api.markCheckIn(trip.id, l.flightId, participantId) : api.undoCheckIn(trip.id, l.flightId, participantId))
  }
  return (
    <div className={'card checkin-flight' + (l.state === 'open' && l.pending > 0 ? ' attention' : '')}>
      <strong className="block">{l.number} · {l.routeText}</strong>
      <span className="small muted block">{l.timeText}</span>
      <span className={'small block' + (l.state === 'open' ? ' checkin-open' : ' muted')}>{l.statusText}</span>
      <ul className="checkin-people">
        {l.people.map(p => (
          <li key={p.participantId} className={p.pending ? 'pending' : undefined}>
            <label className="check">
              <input type="checkbox" checked={p.done} disabled={s.busy} onChange={e => toggle(p.participantId, e.target.checked, p.hasPass)} />
              <span>{p.fullName}</span>
            </label>
            {p.done && p.doneBy === 'participant' && <span className="small muted"> (sam/a)</span>}
            {p.done && <PassActions trip={trip} flightId={l.flightId} participantId={p.participantId} hasPass={p.hasPass} onTrip={onTrip} />}
          </li>
        ))}
      </ul>
      {l.pending > 0 && l.people.length > 1 && l.state !== 'departed' && (
        <button className="small-button" disabled={s.busy} onClick={() => void save(() => api.markAllCheckIns(trip.id, l.flightId))}>
          ✓ Wszyscy odprawieni
        </button>
      )}
      <FormError error={s.error} />
    </div>
  )
}

function PassActions({ trip, flightId, participantId, hasPass, onTrip }:
  { trip: TripDetails; flightId: string; participantId: string; hasPass: boolean; onTrip: (t: TripDetails) => void }) {
  const s = useSubmit()
  const upload = (file: File | undefined) =>
    file && void s.run(async () => onTrip(await api.uploadPass(trip.id, flightId, participantId, file)))
  return (
    <span className="pass-actions small">
      {hasPass ? <>
        {' '}<a href={api.passUrl(trip.id, flightId, participantId)} target="_blank" rel="noreferrer">🎫 karta</a>
        {' · '}<button type="button" className="link-button small" disabled={s.busy}
          onClick={() => confirm('Usunąć kartę pokładową?') && void s.run(async () => onTrip(await api.deletePass(trip.id, flightId, participantId)))}>
          usuń</button>
      </> : (
        <label className="link-button small"> {s.busy ? 'wgrywanie…' : '📤 wgraj kartę'}
          <input type="file" accept="application/pdf,image/*" hidden disabled={s.busy}
            onChange={e => { upload(e.target.files?.[0]); e.target.value = '' }} />
        </label>
      )}
      {s.error && <span className="error block">{s.error.message}</span>}
    </span>
  )
}

/** Przypomnienia na górze wyjazdu: „zrób odprawę” (kliknięcie – zakładka Loty i noclegi). */
export function CheckInReminders({ trip, onOpen }: { trip: TripDetails; onOpen: () => void }) {
  const items = trip.checkInReminders ?? []
  if (items.length === 0) return null
  return (
    <ul className="reminders">
      {items.map(r => (
        <li key={r.flightId}>
          <button type="button" className={'reminder' + (r.open ? ' open' : '')} onClick={onOpen}>🛂 {r.text} ›</button>
        </li>
      ))}
    </ul>
  )
}
