import { useEffect, useState } from 'react'
import { api } from './api'
import { money } from './format'
import type { TripListItem } from './types'
import { Field, FormError, readAmount, readCount, Segmented, Signed, amountProps, useSubmit } from './ui'

export function TripList() {
  const [trips, setTrips] = useState<TripListItem[] | null>(null)
  const [loadError, setLoadError] = useState('')
  const [adding, setAdding] = useState(false)

  const load = () => {
    setLoadError('')
    api.trips().then(setTrips, e => setLoadError(e.message))
  }
  useEffect(load, [])

  return (
    <main>
      <header className="bar">
        <h1>Wyjazdy</h1>
        {!adding && <button className="primary" onClick={() => setAdding(true)}>+ Nowy wyjazd</button>}
      </header>

      {adding && <NewTripForm onCancel={() => setAdding(false)} onCreated={id => (location.hash = `#/trip/${id}`)} />}

      {loadError && (
        <p className="error" role="alert">
          {loadError} <button className="link-button" onClick={load}>Spróbuj ponownie</button>
        </p>
      )}
      {trips === null && !loadError && <p className="muted">Wczytywanie…</p>}
      {trips?.length === 0 && !adding && <p className="empty">Nie masz jeszcze wyjazdów. Dodaj pierwszy przyciskiem „+ Nowy wyjazd”.</p>}

      <ul className="list">
        {trips?.map(t => (
          <li key={t.id}>
            <a className="card item" href={`#/trip/${t.id}`}>
              <div className="row">
                <strong>{t.name}</strong>
                <span className={'badge' + (t.organized ? '' : ' family')}>{t.organized ? 'Organizowany' : 'Rodzinny'}</span>
              </div>
              <div className="muted small">
                Koszty {money(t.summary.totalCost)} · {t.organized ? 'na płacącego' : 'na osobę'} {money(t.summary.costPerPayer)}
              </div>
              {t.organized && (
                <div className="small">
                  Wpłacono {money(t.summary.paid)} · zysk po wpłatach <Signed value={t.summary.profitAtFullPayment} />
                </div>
              )}
            </a>
          </li>
        ))}
      </ul>
    </main>
  )
}

function NewTripForm(props: { onCancel: () => void; onCreated: (id: string) => void }) {
  const [name, setName] = useState('')
  const [organized, setOrganized] = useState(true)
  const [payers, setPayers] = useState('10')
  const [organizers, setOrganizers] = useState('1')
  const [price, setPrice] = useState('')
  const s = useSubmit()

  return (
    <form
      className="card form"
      onSubmit={e => {
        e.preventDefault()
        s.run(async () => {
          const t = await api.createTrip({
            name,
            organized,
            plannedPayers: readCount('plannedPayers', payers),
            organizers: organized ? readCount('organizers', organizers) : 0,
            pricePerPerson: organized ? readAmount('pricePerPerson', price, false) ?? 0 : 0,
          })
          props.onCreated(t.id)
        })
      }}
    >
      <h2>Nowy wyjazd</h2>
      <Field label="Nazwa" error={s.field('name')}>
        <input value={name} onChange={e => setName(e.target.value)} placeholder="np. Narty – Austria 2027" autoFocus required />
      </Field>
      <Segmented label="Rodzaj" value={organized} onChange={setOrganized}
        options={[[true, 'Organizowany'], [false, 'Rodzinny']]} />
      <p className="hint">
        {organized
          ? 'Zbierasz pieniądze od uczestników i widzisz swój zysk.'
          : 'Tylko suma kosztów i koszt na osobę – bez wpłat i zysku.'}
      </p>
      <div className="grid2">
        <Field label={organized ? 'Planowani płacący' : 'Liczba osób'} error={s.field('plannedPayers')}>
          <input inputMode="numeric" value={payers} onChange={e => setPayers(e.target.value)} />
        </Field>
        {organized && (
          <Field label="Organizatorzy" error={s.field('organizers')} hint="jadą, nie płacą">
            <input inputMode="numeric" value={organizers} onChange={e => setOrganizers(e.target.value)} />
          </Field>
        )}
      </div>
      {organized && (
        <Field label="Cena od osoby (zł)" error={s.field('pricePerPerson')} hint="można ustalić później">
          <input {...amountProps} value={price} onChange={e => setPrice(e.target.value)} />
        </Field>
      )}
      <FormError error={s.error} />
      <div className="actions">
        <button type="button" onClick={props.onCancel}>Anuluj</button>
        <button className="primary" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Utwórz'}</button>
      </div>
    </form>
  )
}
