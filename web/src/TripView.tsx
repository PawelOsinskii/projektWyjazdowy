import { useState } from 'react'
import { api, tripInput } from './api'
import { CheckInReminders } from './CheckIns'
import { Costs } from './Costs'
import { useCategories, useTrip } from './data'
import { money, people } from './format'
import { Participants } from './Participants'
import { Plan, Travel } from './Plan'
import { Settings } from './Settings'
import type { TripDetails } from './types'
import { FormError, Signed, useSubmit } from './ui'

type Tab = 'costs' | 'participants' | 'plan' | 'travel' | 'settings'

const tabNames: Tab[] = ['costs', 'participants', 'plan', 'travel', 'settings']

export function TripView({ id, tab: initialTab }: { id: string; tab?: string }) {
  const { data: trip, setData: setTrip, error: loadError, reload } = useTrip(id)
  const { data: categoriesData, setData: setCategoriesData } = useCategories()
  const categories = categoriesData ?? []
  const setCategories = (c: typeof categories) => setCategoriesData(c)
  const [tab, setTabState] = useState<Tab>(tabNames.includes(initialTab as Tab) ? initialTab as Tab : 'costs')
  // Zakładka w adresie: odświeżenie strony lub link otwiera tę samą zakładkę (bez dodawania wpisu w historii).
  const setTab = (t: Tab) => { setTabState(t); history.replaceState(null, '', `#/trip/${id}/${t}`) }

  const back = <header className="bar"><a href="#/" className="back">‹ Wyjazdy</a></header>

  if (!trip)
    return (
      <main>
        {back}
        {loadError
          ? <p className="error" role="alert">{loadError} <button className="link-button" onClick={() => void reload()}>Spróbuj ponownie</button></p>
          : <p className="muted">Wczytywanie…</p>}
      </main>
    )

  const tabs: [Tab, string][] = trip.organized
    ? [['costs', 'Koszty'], ['participants', `Uczestnicy (${trip.participants.length})`], ['plan', 'Plan'], ['travel', '✈️ Loty i noclegi'], ['settings', 'Ustawienia']]
    : [['costs', 'Koszty'], ['plan', 'Plan'], ['travel', '✈️ Loty i noclegi'], ['settings', 'Ustawienia']]

  return (
    <main>
      {back}
      <div className="row title">
        <h1>{trip.name}</h1>
        <span className={'badge' + (trip.organized ? '' : ' family')}>{trip.organized ? 'Organizowany' : 'Rodzinny'}</span>
      </div>

      <CheckInReminders trip={trip} onOpen={() => setTab('travel')} />

      <SummaryCard trip={trip} onTrip={setTrip} />

      <nav className="tabs" role="tablist">
        {tabs.map(([key, label]) => (
          <button key={key} role="tab" aria-selected={tab === key}
            onClick={e => { setTab(key); e.currentTarget.scrollIntoView({ block: 'nearest', inline: 'center', behavior: 'smooth' }) }}>{label}</button>
        ))}
      </nav>

      {tab === 'costs' && <Costs trip={trip} categories={categories} onTrip={setTrip} onCategories={setCategories} />}
      {tab === 'participants' && trip.organized && <Participants trip={trip} onTrip={setTrip} />}
      {tab === 'travel' && <Travel trip={trip} onTrip={setTrip} />}
      {tab === 'plan' && <Plan trip={trip} categories={categories} onTrip={setTrip} />}
      {tab === 'settings' && <Settings key={JSON.stringify(tripInput(trip))} trip={trip} categories={categories} onTrip={setTrip} onCategories={setCategories} />}
    </main>
  )
}

function SummaryCard({ trip, onTrip }: { trip: TripDetails; onTrip: (t: TripDetails) => void }) {
  const s = trip.summary
  const apply = useSubmit()
  const stale = trip.pendingChanges
    ? <p className="pending-note">Podsumowanie nieaktualne – przeliczy się po wysłaniu zmian ({trip.pendingChanges}).</p>
    : null

  if (!trip.organized)
    return (
      <section className="card summary">
        <div className="stats">
          <Stat label="Koszty razem" value={money(s.totalCost)} />
          <Stat label="Na osobę" value={money(s.costPerPayer)} strong />
          <Stat label="Opłacone" value={money(s.costsPaid)} />
          <Stat label="Zostało do zapłaty" value={money(s.costsToPay)} />
        </div>
        <p className="muted small">{people(s.people)}</p>
        {stale}
      </section>
    )

  const canApply = s.suggestedPrice > 0 && s.suggestedPrice !== trip.pricePerPerson
  return (
    <section className="card summary">
      <div className="stats">
        <Stat label="Cena od osoby" value={money(trip.pricePerPerson)} strong />
        <Stat label="Koszty razem" value={money(s.totalCost)} />
        <Stat label="Koszt na płacącego" value={money(s.costPerPayer)} />
        <Stat label="Sugerowana cena" value={money(s.suggestedPrice)}
          hint={trip.targetProfit > 0 ? `przy zysku ${money(trip.targetProfit)}` : 'bez zysku'} />
        <Stat label="Wpłacono" value={money(s.paid)} />
        <Stat label="Do zapłaty" value={money(s.outstanding)} />
        <Stat label="Zysk na dziś" value={<Signed value={s.profitToday} />} />
        <Stat label="Zysk po pełnych wpłatach" value={<Signed value={s.profitAtFullPayment} />} />
        <Stat label="Koszty opłacone" value={money(s.costsPaid)} />
        <Stat label="Koszty do opłacenia" value={money(s.costsToPay)} />
      </div>
      <p className="muted small">
        {s.payers} płacących{trip.organizers > 0 && ` + ${trip.organizers} org.`} = {people(s.people)}
      </p>
      {stale}
      {canApply && (
        <button className="small-button" disabled={apply.busy}
          onClick={() => apply.run(async () => onTrip(await api.updateTrip(trip.id, { ...tripInput(trip), pricePerPerson: s.suggestedPrice })))}>
          Ustaw cenę {money(s.suggestedPrice)}
        </button>
      )}
      <FormError error={apply.error} />
    </section>
  )
}

function Stat(props: { label: string; value: React.ReactNode; hint?: string; strong?: boolean }) {
  return (
    <div className={'stat' + (props.strong ? ' strong' : '')}>
      <span className="label">{props.label}</span>
      <span className="value">{props.value}</span>
      {props.hint && <span className="hint">{props.hint}</span>}
    </div>
  )
}
