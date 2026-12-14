import { useEffect, useState } from 'react'
import { api } from './api'
import { ForParticipants } from './ForParticipants'
import { TicketsCard } from './Tickets'
import { amountText, formatDate, money, today } from './format'
import type { Participant, TripDetails } from './types'
import { Field, FormError, readAmount, amountProps, useSubmit } from './ui'
import { PaymentList } from './Payments'
import { PersonLink } from './PersonLink'

type Props = { trip: TripDetails; onTrip: (t: TripDetails) => void }

export function Participants({ trip, onTrip }: Props) {
  const [adding, setAdding] = useState(false)
  const [open, setOpen] = useState<string | null>(null)
  const quick = useSubmit()
  const s = trip.summary
  const unlisted = s.payers - trip.participants.length

  return (
    <section>
      <div className="card row small">
        <span>Wpłacono <strong>{money(s.paid)}</strong></span>
        <span>Do zapłaty <strong>{money(s.outstanding)}</strong></span>
      </div>
      {unlisted > 0 && (
        <p className="muted small">
          Na liście {trip.participants.length} z {s.payers} płacących. „Do zapłaty” obejmuje też wolne miejsca po {money(trip.pricePerPerson)}.
        </p>
      )}

      {adding
        ? <ParticipantForm trip={trip} onTrip={onTrip} onClose={() => setAdding(false)} />
        : <button className="primary wide" onClick={() => setAdding(true)}>+ Dodaj uczestnika</button>}

      {trip.participants.length === 0 && !adding && <p className="empty">Brak uczestników na liście.</p>}

      <FormError error={quick.error} />
      <ul className="list">
        {trip.participants.map(p => (
          <li key={p.id} className={open === p.id ? 'card open' : 'quick-row'}>
            <button className={'item row' + (open === p.id ? '' : ' card')} aria-expanded={open === p.id}
              onClick={() => setOpen(open === p.id ? null : p.id)}>
              <span className="grow">
                {p.fullName}
                {p.amountDue !== null && <span className="muted small block">kwota indywidualna {money(p.amountDue)}</span>}
                {p.flightIds.length > 0 && (
                  <span className="muted small block">
                    ✈ {p.flightIds.map(id => trip.flights.find(f => f.id === id)?.number).filter(Boolean).join(', ')}
                  </span>
                )}
                {(p.bookingCodes ?? []).length > 0 && <span className="muted small block">🎫 {p.bookingCodes.join(', ')}</span>}
                {p.insurancePolicy && <span className="muted small block">🛡️ polisa {p.insurancePolicy}</span>}
                {(p.checkIn ?? []).length > 0 && <span className="small block check-in">⚠️ {p.checkIn.join(', ')}</span>}
              </span>
              {p.pending
                ? <span className="right small"><span className="pending-tag">czeka na wysłanie</span></span>
                : p.organizer ? <span className="right small"><span className="badge family">organizator</span><span className="block muted">nie płaci</span></span>
                : (
                  <span className="right small">
                    <span className="block">wpłacono {money(p.paid)}</span>
                    {p.remaining === 0
                      ? <span className="block positive">opłacone</span>
                      : <span className="block">do zapłaty <strong>{money(p.remaining)}</strong></span>}
                  </span>
                )}
            </button>
            {open !== p.id && !p.pending && p.remaining > 0 && (
              <button className="quick-pay" disabled={quick.busy} aria-label={`Opłacił(a) całość (dziś): ${p.fullName}`}
                title="Opłacone w całości – z dzisiejszą datą (zmienisz ją w szczegółach)"
                onClick={() => quick.run(async () => onTrip(await api.payParticipantRest(trip.id, p.id, today())))}>
                ✓<span>Opłacone</span>
              </button>
            )}
            {open === p.id && <ParticipantDetails trip={trip} participant={p} onTrip={onTrip} onDeleted={() => setOpen(null)} />}
          </li>
        ))}
      </ul>

      <ForParticipants key={trip.id} trip={trip} onTrip={onTrip} />
      <TicketsCard trip={trip} onTrip={onTrip} />
    </section>
  )
}

function ParticipantDetails({ trip, participant: p, onTrip, onDeleted }: Props & { participant: Participant; onDeleted: () => void }) {
  const [editing, setEditing] = useState(false)
  const [amount, setAmount] = useState(amountText(p.remaining || null))
  const [date, setDate] = useState(today())
  const pay = useSubmit()
  const del = useSubmit()

  return (
    <div className="details">
      {!p.organizer && <>
      <h3>Wpłaty</h3>
      {p.payments.length === 0 ? <p className="muted small">Brak wpłat.</p> : (
        <PaymentList payments={p.payments} format={v => money(v)}
          onDate={async (x, d) => onTrip(await api.setPaymentDate(trip.id, p.id, x.id, d))}
          onDelete={async x => onTrip(await api.deletePayment(trip.id, p.id, x.id))} />
      )}
      <FormError error={del.error} />

      <form className="form" onSubmit={e => {
        e.preventDefault()
        pay.run(async () => {
          const d = await api.addPayment(trip.id, p.id, { amount: readAmount('amount', amount, true)!, paidOn: date })
          onTrip(d)
          const updated = d.participants.find(x => x.id === p.id)
          setAmount(updated && !updated.pending ? amountText(updated.remaining || null) : '')
        })
      }}>
        <div className="grid2">
          <Field label="Kwota wpłaty (zł)" error={pay.field('amount')}>
            <input {...amountProps} value={amount} onChange={e => setAmount(e.target.value)} required />
          </Field>
          <Field label="Data" error={pay.field('paidOn')}>
            <input type="date" value={date} onChange={e => setDate(e.target.value)} required />
          </Field>
        </div>
        <FormError error={pay.error} />
        <button className="primary wide" disabled={pay.busy}>{pay.busy ? 'Zapisywanie…' : 'Dodaj wpłatę'}</button>
      </form>
      </>}

      {editing
        ? <ParticipantForm trip={trip} participant={p} onTrip={onTrip} onClose={() => setEditing(false)} />
        : (
          <div className="actions">
            <button type="button" className="danger" disabled={del.busy}
              onClick={() => confirm(`Usunąć uczestnika ${p.fullName} razem z jego wpłatami?`) &&
                del.run(async () => { onTrip(await api.deleteParticipant(trip.id, p.id)); onDeleted() })}>
              Usuń uczestnika
            </button>
            <span className="grow" />
            <button type="button" onClick={() => setEditing(true)}>Edytuj</button>
          </div>
        )}
      {p.personId && !p.pending && <>
        <h3>Panel uczestnika</h3>
        <PersonLink personId={p.personId} firstName={p.fullName.split(' ')[0]}
          phone={api.cachedPeople().find(x => x.id === p.personId)?.phone ?? ''} />
      </>}
    </div>
  )
}

function ParticipantForm(props: Props & { participant?: Participant; onClose: () => void }) {
  const { trip, participant } = props
  const [fullName, setFullName] = useState(participant?.fullName ?? '')
  const [personId, setPersonId] = useState<string | null>(participant?.personId ?? null)
  const [people, setPeople] = useState(api.cachedPeople())
  useEffect(() => { api.people().then(setPeople, () => {}) }, [])
  const taken = new Set(trip.participants.filter(x => x.id !== participant?.id).map(x => x.personId))
  const q = fullName.trim().toLowerCase()
  const suggestions = personId || q.length < 2 ? []
    : people.filter(p => !taken.has(p.id) && p.fullName.toLowerCase().includes(q)).slice(0, 6)
  const exact = people.some(p => p.fullName.toLowerCase() === q)
  const [amountDue, setAmountDue] = useState(amountText(participant?.amountDue))
  const [flightIds, setFlightIds] = useState<string[]>(participant?.flightIds ?? [])
  const [policy, setPolicy] = useState(participant?.insurancePolicy ?? '')
  const [organizer, setOrganizer] = useState(participant?.organizer ?? false)
  const codes = participant?.bookingCodes ?? []
  const [bookingCode, setBookingCode] = useState(codes.length === 1 ? codes[0] : '')
  const s = useSubmit()
  const toggle = (id: string) => setFlightIds(ids => ids.includes(id) ? ids.filter(x => x !== id) : [...ids, id])

  return (
    <form className="card form" onSubmit={e => {
      e.preventDefault()
      s.run(async () => {
        props.onTrip(await api.saveParticipant(trip.id, participant?.id,
          { fullName, personId, organizer, amountDue: organizer ? null : readAmount('amountDue', amountDue, false), flightIds, insurancePolicy: policy,
            // Numer zmieniony tutaj tylko, gdy osoba ma najwyżej jedną rezerwację (kilka – w sekcji Rezerwacje).
            bookingCode: codes.length > 1 || bookingCode === (codes[0] ?? '') ? null : bookingCode }))
        props.onClose()
      })
    }}>
      <h2>{participant ? 'Edycja uczestnika' : 'Nowy uczestnik'}</h2>
      <Field label="Osoba" error={s.field('fullName') ?? s.field('personId')}
        hint={personId ? 'z bazy osób – dane zmienisz w zakładce Osoby'
          : q.length >= 2 && !exact && suggestions.length === 0 ? 'nowa osoba – trafi do bazy osób' : 'zacznij pisać, wybierz z bazy albo wpisz nową'}>
        <input value={fullName} onChange={e => { setFullName(e.target.value); setPersonId(null) }}
          placeholder="Imię i nazwisko" autoComplete="off" autoFocus={!participant} required />
      </Field>
      {suggestions.length > 0 && (
        <ul className="suggestions">
          {suggestions.map(p => (
            <li key={p.id}>
              <button type="button" onClick={() => { setPersonId(p.id); setFullName(p.fullName) }}>
                {p.fullName}{p.birthDate && <span className="muted small"> · ur. {formatDate(p.birthDate)}</span>}
                {p.trips.length > 0 && <span className="muted small block">✈ {p.trips.slice(0, 3).map(t => t.name).join(', ')}</span>}
              </button>
            </li>
          ))}
        </ul>
      )}
      <label className="check">
        <input type="checkbox" checked={organizer} onChange={e => setOrganizer(e.target.checked)} />
        <span>Organizator / rodzina <span className="muted small block">jedzie, ale nigdy nie płaci</span></span>
      </label>
      {!organizer && (
        <Field label="Kwota do zapłaty (zł)" error={s.field('amountDue')}
          hint={`puste = cena wyjazdu (${money(trip.pricePerPerson)})`}>
          <input {...amountProps} placeholder={amountText(trip.pricePerPerson)} value={amountDue} onChange={e => setAmountDue(e.target.value)} />
        </Field>
      )}
      <Field label="Nr rezerwacji lotów (opcjonalnie)" error={s.field('bookingCode')}
        hint={codes.length > 1 ? `kilka rezerwacji (${codes.join(', ')}) – zmienisz je w Loty i noclegi → Rezerwacje`
          : 'ten sam numer u kilku osób = wspólna rezerwacja; nowa obejmuje wszystkie loty'}>
        <input value={codes.length > 1 ? codes.join(', ') : bookingCode} disabled={codes.length > 1}
          onChange={e => setBookingCode(e.target.value.toUpperCase())} placeholder="np. XNDQFY" maxLength={25} autoComplete="off" />
      </Field>
      <Field label="Własna polisa (opcjonalnie)" error={s.field('insurancePolicy')}
        hint={trip.insurance?.policy ? `puste = polisa grupowa ${trip.insurance.policy}` : 'gdy ubezpiecza się sam'}>
        <input value={policy} onChange={e => setPolicy(e.target.value)} maxLength={50} autoComplete="off" />
      </Field>
      {trip.flights.length > 0 && (
        <fieldset className="field">
          <legend className="label">Loty</legend>
          {trip.flights.map(f => (
            <label key={f.id} className="check">
              <input type="checkbox" checked={flightIds.includes(f.id)} onChange={() => toggle(f.id)} />
              <span><strong>{f.number}</strong> {f.routeText}<span className="muted small block">{f.timeText}</span></span>
            </label>
          ))}
          {s.field('flightIds') && <span className="field-error">{s.field('flightIds')}</span>}
        </fieldset>
      )}
      <FormError error={s.error} />
      <div className="actions">
        <span className="grow" />
        <button type="button" onClick={props.onClose}>Anuluj</button>
        <button className="primary" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Zapisz'}</button>
      </div>
    </form>
  )
}
