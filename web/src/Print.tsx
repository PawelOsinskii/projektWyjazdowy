import { useEffect, useState } from 'react'
import { useTrip } from './data'
import { dayLabel, durationText, kinds } from './Days'
import { formatDate, money, people, timeText } from './format'
import type { PlanItem, TripDetails } from './types'

/** Widok do druku / „Zapisz jako PDF” w przeglądarce. Niczego nie liczy – pokazuje dane z serwera. */
export function PrintView({ id }: { id: string }) {
  const { data: trip, error } = useTrip(id)
  const [withCosts, setWithCosts] = useState(false)
  const [withNotes, setWithNotes] = useState(true)

  useEffect(() => {
    if (!trip) return
    const old = document.title
    document.title = trip.name   // nazwa pliku PDF
    return () => { document.title = old }
  }, [trip])

  if (!trip) return <main><p className="muted">{error ?? 'Wczytywanie…'}</p></main>

  const byOrder = (a: PlanItem, b: PlanItem) => a.order - b.order
  const route = (d: string) => trip.dayRoutes.find(r => r.date === d)
  const ideas = trip.planItems.filter(i => i.date === null).sort(byOrder)
  const start = trip.startDate ?? trip.days[0]
  const end = trip.endDate ?? trip.days[trip.days.length - 1]

  return (
    <main className="print">
      <div className="no-print print-tools card">
        <div className="row">
          <a href={`#/trip/${trip.id}/plan`} className="back">‹ Wróć</a>
          <button className="primary" onClick={() => print()}>🖨️ Drukuj / Zapisz jako PDF</button>
        </div>
        <label className="check"><input type="checkbox" checked={withNotes} onChange={e => setWithNotes(e.target.checked)} /> Opisy punktów</label>
        <label className="check"><input type="checkbox" checked={withCosts} onChange={e => setWithCosts(e.target.checked)} /> Koszty, płatności i nr rezerwacji (tylko dla Ciebie)</label>
        <p className="hint">W oknie drukowania wybierz „Zapisz jako PDF”. Linki w PDF są klikalne.
          {trip.pendingChanges ? ` Zmiany czekające na wysłanie (${trip.pendingChanges}) mogą jeszcze nie być widoczne w kwotach.` : ''}</p>
      </div>

      <header className="print-head">
        <h1>{trip.name}</h1>
        <p className="muted">
          {start && end ? `${formatDate(start)} – ${formatDate(end)} · ` : ''}{people(trip.summary.people)}
          {trip.organized && trip.pricePerPerson > 0 ? ` · cena od osoby ${money(trip.pricePerPerson)}` : ''}
        </p>
      </header>

      {trip.flights.length > 0 && (
        <section className="print-block">
          <h2>✈️ Loty</h2>
          <table className="print-table">
            <tbody>
              {trip.flights.map(f => (
                <tr key={f.id}>
                  <td className="nowrap">{f.timeText}</td>
                  <td className="nowrap"><a href={f.link}>{f.number}</a>{f.airline && <span className="muted"> · {f.airline}</span>}
                    {withCosts && (f.bookings ?? []).length > 0 && <span className="block small">rez. {f.bookings.map(b => b.code).join(', ')}</span>}</td>
                  <td>{f.routeText}
                    {(f.airport ?? []).map(a => (
                      <span key={a.text} className="block small"><strong>{a.isConnection ? '🔁' : '⏰'} {a.text}</strong>{a.names.length > 0 && ` (${a.names.join(', ')})`}</span>
                    ))}
                    {trip.organized && f.passengers.length > 0 && <span className="block small">Lecą: {f.passengers.join(', ')}</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      )}

      {trip.hotels.length > 0 && (
        <section className="print-block">
          <h2>🏨 Noclegi</h2>
          {trip.hotels.map(h => (
            <p key={h.id} className="print-hotel">
              <strong>{h.name}</strong>
              {(h.checkIn || h.checkOut) && <span className="muted"> · {h.checkIn ? formatDate(h.checkIn) : '…'} – {h.checkOut ? formatDate(h.checkOut) : '…'}</span>}
              <span className="block">{h.fullAddress} · <a href={h.mapsLink}>mapa</a></span>
              {(h.rooms ?? []).map(r => (
                <span key={r.id} className="block">🛏 {r.name} ({r.beds}-os.{r.description && `, ${r.description}`}): {r.people.join(', ') || '—'}</span>
              ))}
            </p>
          ))}
        </section>
      )}

      {trip.insurance && (trip.insurance.company || trip.insurance.policy || trip.insurance.phone) && (
        <section className="print-block">
          <h2>🛡️ Ubezpieczenie</h2>
          <p>{[trip.insurance.company, trip.insurance.policy && `polisa ${trip.insurance.policy}`,
            trip.insurance.phone && `telefon alarmowy ${trip.insurance.phone}`].filter(Boolean).join(' · ')}</p>
        </section>
      )}

      {trip.days.map((d, n) => {
        const items = trip.planItems.filter(i => i.date === d).sort(byOrder)
        const r = route(d)
        return (
          <section key={d} className="print-block print-day">
            <h2>Dzień {n + 1} · {dayLabel(d)}
              {r?.link && <a className="print-route" href={r.link}>🧭 trasa dnia</a>}</h2>
            {items.length === 0
              ? <p className="muted">Wolne – nic nie zaplanowano.</p>
              : <Items items={items} notes={withNotes} />}
          </section>
        )
      })}

      {ideas.length > 0 && (
        <section className="print-block">
          <h2>💡 Do zaplanowania</h2>
          <Items items={ideas} notes={withNotes} />
        </section>
      )}

      {withCosts && <CostsBlock trip={trip} />}
    </main>
  )
}

function Items({ items, notes }: { items: PlanItem[]; notes: boolean }) {
  return (
    <table className="print-table">
      <tbody>
        {items.map(i => (
          <tr key={i.id}>
            <td className="nowrap print-time">{timeText(i.time) || '–'}</td>
            <td>
              <strong>{kinds.find(k => k[0] === i.kind)?.[2]} {i.title}</strong>
              {i.durationMinutes !== null && <span className="muted"> · {durationText(i.durationMinutes)}</span>}
              {(i.placeName || i.address) && (
                <span className="block small">
                  {[i.placeName, i.address].filter(Boolean).join(', ')}
                  {i.mapsLink && <> · <a href={i.mapsLink}>mapa</a></>}
                </span>
              )}
              {notes && i.description && <span className="block small print-note">{i.description}</span>}
              {notes && i.link && <span className="block small"><a href={i.link}>{i.link.replace(/^https?:\/\/(www\.)?/, '').slice(0, 60)}</a></span>}
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function CostsBlock({ trip }: { trip: TripDetails }) {
  const s = trip.summary
  const cost = (id: string) => trip.costs.find(c => c.id === id)
  return (
    <section className="print-block print-costs">
      <h2>💰 Koszty</h2>
      <p>
        Razem <strong>{money(s.totalCost)}</strong> · {trip.organized ? 'na płacącego' : 'na osobę'} {money(s.costPerPayer)}
        {' · '}opłacone {money(s.costsPaid)} · zostało {money(s.costsToPay)}
      </p>
      <table className="print-table">
        <thead><tr><th>Koszt</th><th className="right">Kwota</th><th className="right">Zostało</th></tr></thead>
        <tbody>
          {trip.costs.map(c => (
            <tr key={c.id}>
              <td>{c.name} <span className="muted small">· {c.categoryName}</span></td>
              <td className="right nowrap">{money(c.totalPln)}{c.currency !== 'PLN' && <span className="block small muted">{money(c.total, c.currency)}</span>}</td>
              <td className="right nowrap">{c.remaining > 0 ? money(c.remainingPln) : '✓'}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {trip.toPay.items.length > 0 && (
        <>
          <h3>Do opłacenia</h3>
          <table className="print-table">
            <tbody>
              {trip.toPay.items.map(x => {
                const c = cost(x.costId)
                return c && (
                  <tr key={x.costId}>
                    <td>{c.name}<span className="block small muted">{x.groupTitle}{c.dueDate ? ` · ${c.autoPay ? 'karta pobierze' : 'termin'} ${formatDate(c.dueDate)}` : ''}</span></td>
                    <td className="right nowrap">{money(c.remainingPln)}</td>
                  </tr>
                )
              })}
            </tbody>
          </table>
          <p className="small">Pobierze się automatycznie {money(trip.toPay.autoPln)} · do zapłacenia ręcznie {money(trip.toPay.manualPln)}</p>
        </>
      )}
    </section>
  )
}
