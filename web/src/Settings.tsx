import { useState } from 'react'
import { api } from './api'
import { amountText, dateValue, formatDate } from './format'
import type { Category, TripDetails } from './types'
import { Field, FormError, readAmount, readCount, amountProps, useSubmit } from './ui'

type Props = {
  trip: TripDetails
  categories: Category[]
  onTrip: (t: TripDetails) => void
  onCategories: (c: Category[]) => void
}

export function Settings({ trip, categories, onTrip, onCategories }: Props) {
  const [name, setName] = useState(trip.name)
  const [payers, setPayers] = useState(String(trip.plannedPayers))
  const [organizers, setOrganizers] = useState(String(trip.organizers))
  const [price, setPrice] = useState(amountText(trip.pricePerPerson))
  const [rate, setRate] = useState(amountText(trip.eurRate))
  const [profit, setProfit] = useState(amountText(trip.targetProfit))
  const [start, setStart] = useState(trip.startDate ?? '')
  const [end, setEnd] = useState(trip.endDate ?? '')
  const [saved, setSaved] = useState(false)
  const s = useSubmit()
  const del = useSubmit()
  const cat = useSubmit()
  const custom = categories.filter(c => !c.builtIn)

  return (
    <section>
      <form className="card form" onSubmit={e => {
        e.preventDefault()
        setSaved(false)
        s.run(async () => {
          onTrip(await api.updateTrip(trip.id, {
            name,
            organized: trip.organized,
            plannedPayers: readCount('plannedPayers', payers),
            organizers: trip.organized ? readCount('organizers', organizers) : 0,
            eurRate: readAmount('eurRate', rate, true)!,
            pricePerPerson: trip.organized ? readAmount('pricePerPerson', price, false) ?? 0 : 0,
            targetProfit: trip.organized ? readAmount('targetProfit', profit, false) ?? 0 : 0,
            startDate: dateValue(start),
            endDate: dateValue(end),
          }))
          setSaved(true)
        })
      }}>
        <h2>Wyjazd</h2>
        <Field label="Nazwa" error={s.field('name')}>
          <input value={name} onChange={e => setName(e.target.value)} required />
        </Field>
        <div className="grid2">
          <Field label={trip.organized ? 'Planowani płacący' : 'Liczba osób'} error={s.field('plannedPayers')}>
            <input inputMode="numeric" value={payers} onChange={e => setPayers(e.target.value)} />
          </Field>
          {trip.organized && (
            <Field label="Organizatorzy" error={s.field('organizers')} hint="jadą, nie płacą">
              <input inputMode="numeric" value={organizers} onChange={e => setOrganizers(e.target.value)} />
            </Field>
          )}
        </div>
        {trip.organized && (
          <div className="grid2">
            <Field label="Cena od osoby (zł)" error={s.field('pricePerPerson')}>
              <input {...amountProps} value={price} onChange={e => setPrice(e.target.value)} />
            </Field>
            <Field label="Zakładany zysk (zł)" error={s.field('targetProfit')} hint="do sugerowanej ceny">
              <input {...amountProps} value={profit} onChange={e => setProfit(e.target.value)} />
            </Field>
          </div>
        )}
        <div className="grid2">
          <Field label="Początek wyjazdu" error={s.field('startDate')}>
            <input type="date" value={start} onChange={e => setStart(e.target.value)} />
          </Field>
          <Field label="Koniec wyjazdu" error={s.field('endDate')}>
            <input type="date" value={end} min={start || undefined} onChange={e => setEnd(e.target.value)} />
          </Field>
        </div>
        {!start && !end && trip.suggestedStart && (
          <button type="button" className="link-button small" onClick={() => { setStart(trip.suggestedStart!); setEnd(trip.suggestedEnd ?? '') }}>
            Użyj dat z lotów i hoteli ({formatDate(trip.suggestedStart)}–{formatDate(trip.suggestedEnd ?? trip.suggestedStart)})
          </button>
        )}
        <Field label="Kurs euro (zł za 1 €)" error={s.field('eurRate')}>
          <input {...amountProps} placeholder="4,30" value={rate} onChange={e => setRate(e.target.value)} />
        </Field>
        <FormError error={s.error} />
        {saved && !s.error && <p className="positive small" role="status">Zapisano.</p>}
        <button className="primary wide" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Zapisz'}</button>
      </form>

      <div className="card">
        <h2>Własne rodzaje kosztów</h2>
        {custom.length === 0
          ? <p className="muted small">Brak. Nowy rodzaj dodasz przy dodawaniu kosztu („+ Nowy rodzaj…”).</p>
          : (
            <ul className="payments">
              {custom.map(c => (
                <li key={c.id} className="row">
                  <span className="grow">{c.name}</span>
                  {c.inUse
                    ? <span className="muted small">używany</span>
                    : <button className="icon danger" aria-label={`Usuń rodzaj ${c.name}`} disabled={cat.busy}
                        onClick={() => confirm(`Usunąć rodzaj „${c.name}”?`) &&
                          cat.run(async () => onCategories(await api.deleteCategory(c.id)))}>×</button>}
                </li>
              ))}
            </ul>
          )}
        <FormError error={cat.error} />
      </div>

      <div className="card">
        <button className="danger wide" disabled={del.busy}
          onClick={() => confirm(`Usunąć wyjazd „${trip.name}” razem z kosztami${trip.organized ? ', uczestnikami i wpłatami' : ''}? Tego nie da się cofnąć.`) &&
            del.run(async () => { await api.deleteTrip(trip.id); location.hash = '#/' })}>
          Usuń wyjazd
        </button>
        <FormError error={del.error} />
      </div>
    </section>
  )
}
