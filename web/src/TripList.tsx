import { MainNav } from './PeopleView'
import { useState } from 'react'
import { api } from './api'
import { useTrips } from './data'
import { formatDate, money } from './format'
import type { Period, TripListItem } from './types'
import { Field, FormError, readAmount, readCount, Segmented, Signed, amountProps, useSubmit } from './ui'

export function TripList() {
  const { data: trips, error: loadError, loading, reload } = useTrips()
  const [adding, setAdding] = useState(false)
  const [showPast, setShowPast] = useState(false)
  const past = trips?.filter(t => periodOf(t).status === 'past') ?? []

  return (
    <main>
      <header className="bar">
        <h1>Wyjazdy</h1>
        {!adding && <button className="primary" onClick={() => setAdding(true)}>+ Nowy wyjazd</button>}
      </header>
      <MainNav current="trips" />

      {adding && <NewTripForm onCancel={() => setAdding(false)} onCreated={id => (location.hash = `#/trip/${id}`)} />}

      {loadError && (
        <p className="error" role="alert">
          {loadError} <button className="link-button" onClick={() => void reload()}>Spróbuj ponownie</button>
        </p>
      )}
      {trips === null && loading && <p className="muted">Wczytywanie…</p>}
      {trips?.length === 0 && !adding && <p className="empty">Nie masz jeszcze wyjazdów. Dodaj pierwszy przyciskiem „+ Nowy wyjazd”.</p>}

      <TripItems trips={trips?.filter(t => periodOf(t).status !== 'past') ?? []} />

      {past.length > 0 && (
        <section className="past-trips">
          <button className="wide past-toggle" aria-expanded={showPast} onClick={() => setShowPast(!showPast)}>
            {showPast ? '▾' : '▸'} Wyjazdy przeszłe ({past.length})
          </button>
          {showPast && <TripItems trips={past} />}
        </section>
      )}
    </main>
  )
}

// Lista zapisana w telefonie przed dodaniem dat nie ma pola period – do czasu odświeżenia traktujemy ją jak „bez dat”.
const periodOf = (t: TripListItem): Period => t.period ?? { start: null, end: null, status: 'noDates' }

const statusText = { ongoing: 'trwa', upcoming: '', past: '', noDates: '' }

function periodText(p: Period) {
  if (!p.start || !p.end) return 'Bez dat'
  return p.start === p.end ? formatDate(p.start) : `${formatDate(p.start)} – ${formatDate(p.end)}`
}

function TripItems({ trips }: { trips: TripListItem[] }) {
  return (
    <ul className="list">
      {trips.map(t => (
        <li key={t.id}>
          <a className={'card item' + (periodOf(t).status === 'past' ? ' past' : '')} href={`#/trip/${t.id}`}>
            <div className="row">
              <strong>{t.name}</strong>
              <span className={'badge' + (t.organized ? '' : ' family')}>{t.organized ? 'Organizowany' : 'Rodzinny'}</span>
            </div>
            <div className="small trip-dates">
              📅 {periodText(periodOf(t))}
              {statusText[periodOf(t).status] && <span className="now-tag"> {statusText[periodOf(t).status]}</span>}
              {t.daysUntil != null && <span className="countdown-tag"> · ⏳ {t.daysUntil <= 0 ? 'dziś' : t.daysUntil === 1 ? 'jutro' : `za ${t.daysUntil} dni`}</span>}
            </div>
            {t.checkIn && <span className={'checkin-tag' + (t.checkIn.open ? ' open' : '')}>🛂 {t.checkIn.text}</span>}
            {t.pending && <span className="pending-tag">czeka na wysłanie</span>}
            <div className="muted small">
              Koszty {money(t.summary.totalCost)} · {t.organized ? 'na płacącego' : 'na osobę'} {money(t.summary.costPerPayer)}
            </div>
            {t.organized && (
              <div className="small">
                Wpłacono {money(t.summary.paid)} · zysk po wpłatach <Signed value={t.summary.profitAtFullPayment} />
                {t.signed != null && t.maxPeople != null && <span className="signed-tag"> · 👥 {t.signed}/{t.maxPeople}</span>}
              </div>
            )}
          </a>
        </li>
      ))}
    </ul>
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
