import { useState } from 'react'
import { api } from './api'
import { Warnings } from './ClaudePlan'
import { copyText, formatDate as dateText, money as amountText, timeText, today } from './format'
import type { ImportChoice, TripDetails, TripImport } from './types'
import { Field, FormError, useSubmit } from './ui'

type Section = keyof ImportChoice

/** Domyślnie zaznaczone: wszystko, czego jeszcze nie ma w wyjeździe. */
function initialChoice(d: TripImport, organized: boolean): ImportChoice {
  const fresh = <T,>(list: T[], isNew: (x: T) => boolean) => list.flatMap((x, i) => (isNew(x) ? [i] : []))
  return {
    flights: fresh(d.flights, f => !f.exists),
    participants: organized ? fresh(d.participants, p => !p.existingParticipantId) : [],
    hotels: fresh(d.hotels, h => !h.exists),
    costs: fresh(d.costs, c => !c.exists),
  }
}

/**
 * Import lotów, uczestników (z wpłatami i rezerwacjami), hoteli z pokojami i kosztów z odpowiedzi Claude:
 * 1) prompt do skopiowania, 2) wklejenie odpowiedzi, 3) podgląd z odznaczaniem, 4) zapis zwykłymi zmianami.
 */
export function ClaudeImport({ trip, onTrip, onClose }: { trip: TripDetails; onTrip: (t: TripDetails) => void; onClose: () => void }) {
  const [promptText, setPromptText] = useState<string | null>(null)
  const [copied, setCopied] = useState(false)
  const [answer, setAnswer] = useState('')
  const [data, setData] = useState<TripImport | null>(null)
  const [choice, setChoice] = useState<ImportChoice>({ flights: [], participants: [], hotels: [], costs: [] })
  const [done, setDone] = useState<number | null>(null)
  const s = useSubmit()

  if (done !== null)
    return (
      <div className="card">
        <h2>Zaimportowano ✓</h2>
        <p>Dodano {done} {done === 1 ? 'pozycję' : 'pozycji'}. Sprawdź loty, noclegi, uczestników i koszty.</p>
        <div className="actions"><span className="grow" /><button onClick={onClose}>Zamknij</button></div>
      </div>
    )

  if (data) {
    const toggle = (sec: Section, i: number) => setChoice(c => ({
      ...c, [sec]: c[sec].includes(i) ? c[sec].filter(x => x !== i) : [...c[sec], i].sort((a, b) => a - b),
    }))
    const on = (sec: Section, i: number) => choice[sec].includes(i)
    const count = choice.flights.length + choice.participants.length + choice.hotels.length + choice.costs.length
    // Uczestnik / pokój wskazujący na odznaczony lot albo uczestnika z importu – to powiązanie przepadnie.
    const lostFlight = (refs: { index: number | null }[]) => refs.some(r => r.index !== null && !on('flights', r.index))
    const lostPerson = (refs: { index: number | null }[]) => refs.some(r => r.index !== null && !on('participants', r.index))
    const empty = data.flights.length + data.participants.length + data.hotels.length + data.costs.length === 0

    return (
      <div className="card form">
        <h2>Podgląd importu</h2>
        <Warnings list={data.warnings} />
        {empty && <p className="muted">Nie ma czego zaimportować.</p>}

        {data.flights.length > 0 && <ImportSection title="✈️ Loty">
          {data.flights.map((f, i) => (
            <Row key={i} checked={on('flights', i)} onChange={() => toggle('flights', i)} exists={f.exists}>
              <strong>{f.number}</strong> {f.fromCode || f.fromCity} → {f.toCode || f.toCity}
              <span className="block small muted">{dateText(f.departureDate)} {timeText(f.departureTime)}
                {f.arrivalTime && ` – przylot ${timeText(f.arrivalTime)}`}{f.airline && ` · ${f.airline}`}</span>
            </Row>
          ))}
        </ImportSection>}

        {data.participants.length > 0 && <ImportSection title="👥 Uczestnicy">
          {!trip.organized && <p className="small muted">W wyjeździe rodzinnym nie ma listy uczestników – ta sekcja zostanie pominięta.</p>}
          {data.participants.map((p, i) => (
            <Row key={i} checked={on('participants', i)} onChange={() => toggle('participants', i)}
              exists={!!p.existingParticipantId} disabled={!trip.organized || !!p.existingParticipantId}>
              <strong>{p.fullName}</strong>{p.organizer &&  <span className="badge family">organizator</span>}
              <span className="block small muted">
                {p.personId ? 'z bazy osób' : 'nowa osoba w bazie'}
                {p.amountDue !== null && ` · do zapłaty ${amountText(p.amountDue)}`}
                {p.payments.length > 0 && ` · wpłaty: ${p.payments.map(x => amountText(x.amount)).join(', ')}`}
                {p.bookingCode && ` · 🎫 ${p.bookingCode}`}
                {` · lotów: ${p.flights.length}`}
              </span>
              {on('participants', i) && lostFlight(p.flights) && <span className="block small warn">Część jego lotów jest odznaczona – nie zostanie do nich przypięty.</span>}
            </Row>
          ))}
        </ImportSection>}

        {data.hotels.length > 0 && <ImportSection title="🏨 Noclegi">
          {data.hotels.map((h, i) => (
            <Row key={i} checked={on('hotels', i)} onChange={() => toggle('hotels', i)} exists={h.exists}>
              <strong>{h.name}</strong>{h.city && `, ${h.city}`}
              <span className="block small muted">
                {h.checkIn && dateText(h.checkIn)}{h.checkOut && ` – ${dateText(h.checkOut)}`}
                {h.price !== null && ` · ${amountText(h.price, h.currency)}`}
                {h.rooms.length > 0 && ` · pokoje: ${h.rooms.length}`}
              </span>
              {h.rooms.map((r, n) => (
                <span key={n} className="block small">🛏️ {r.name} ({r.beds} os.){r.price !== null && ` · ${amountText(r.price, h.currency)}`}
                  {r.peopleNames.length > 0 && ` – ${r.peopleNames.join(', ')}`}</span>
              ))}
              {on('hotels', i) && h.rooms.some(r => lostPerson(r.people)) && <span className="block small warn">Część osób z pokoi jest odznaczona – nie trafią do pokoju.</span>}
            </Row>
          ))}
        </ImportSection>}

        {data.costs.length > 0 && <ImportSection title="💸 Koszty">
          {data.costs.map((c, i) => (
            <Row key={i} checked={on('costs', i)} onChange={() => toggle('costs', i)} exists={c.exists}>
              <strong>{c.name || c.categoryName}</strong> · {amountText(c.amount, c.currency)}{c.perPerson && ' za osobę'}
              <span className="block small muted">{c.categoryName}
                {c.dueDate && ` · termin ${dateText(c.dueDate)}`}
                {c.payments.length > 0 && ` · zapłacono: ${c.payments.map(x => amountText(x.amount, c.currency)).join(', ')}`}</span>
            </Row>
          ))}
        </ImportSection>}

        {trip.pendingChanges ? <p className="pending-note">Najpierw poczekaj na wysłanie zmian ({trip.pendingChanges}).</p> : null}
        <p className="small muted">Wpłaty bez daty dostaną dzisiejszą datę. Wszystko da się potem poprawić ręcznie.</p>
        <FormError error={s.error} />
        <div className="actions">
          <button onClick={() => setData(null)}>Wstecz</button>
          <span className="grow" />
          {count > 0 && (
            <button className="primary" disabled={s.busy || !!trip.pendingChanges}
              onClick={() => s.run(async () => {
                const t = await api.applyTripImport(trip.id, data, choice, today())
                onTrip(t); setDone(count)
              })}>
              {s.busy ? 'Zapisuję…' : `Importuj (${count})`}
            </button>
          )}
        </div>
      </div>
    )
  }

  return (
    <div className="card form">
      <h2>🤖 Import z Claude</h2>
      <p className="small"><strong>1.</strong> Skopiuj prompt i wklej go w aplikacji Claude razem ze swoimi materiałami
        (potwierdzenia lotów i hoteli, PDF z Bookinga, tabelka z uczestnikami i wpłatami).</p>
      <div className="actions">
        <button className="primary" disabled={s.busy} onClick={() => s.run(async () => {
          const p = await api.tripImportPrompt(trip.id)
          setPromptText(p.text)
          try { await copyText(p.text); setCopied(true) } catch { setCopied(false) }
        })}>{copied ? 'Skopiowano ✓' : 'Kopiuj prompt'}</button>
        <a className="button" href="https://claude.ai/new" target="_blank" rel="noreferrer">Otwórz Claude ↗</a>
      </div>
      {promptText && !copied && (
        <><p className="hint">Nie udało się skopiować automatycznie – zaznacz tekst i skopiuj ręcznie.</p>
          <textarea readOnly rows={6} value={promptText} onFocus={e => e.target.select()} /></>
      )}
      <p className="small"><strong>2.</strong> Całą odpowiedź Claude wklej tutaj – przed zapisem zobaczysz podgląd.</p>
      <Field label="Odpowiedź Claude">
        <textarea rows={5} value={answer} onChange={e => setAnswer(e.target.value)} placeholder="Wklej całą odpowiedź (z blokiem JSON)" />
      </Field>
      <FormError error={s.error} />
      <div className="actions">
        <button onClick={onClose}>Anuluj</button>
        <span className="grow" />
        <button className="primary" disabled={s.busy || !answer.trim()}
          onClick={() => s.run(async () => {
            const d = await api.tripImportPreview(trip.id, answer)
            setChoice(initialChoice(d, trip.organized)); setData(d)
          })}>
          {s.busy ? 'Sprawdzam…' : 'Pokaż podgląd'}
        </button>
      </div>
    </div>
  )
}

function ImportSection({ title, children }: { title: string; children: React.ReactNode }) {
  return <div className="import-day"><h3>{title}</h3><ul className="import-pick">{children}</ul></div>
}

function Row({ checked, onChange, exists, disabled, children }:
  { checked: boolean; onChange: () => void; exists: boolean; disabled?: boolean; children: React.ReactNode }) {
  return (
    <li>
      <label className="check">
        <input type="checkbox" checked={checked} disabled={disabled} onChange={onChange} />
        <span>{children}{exists && <span className="block small muted">już jest w wyjeździe – pomijam</span>}</span>
      </label>
    </li>
  )
}
