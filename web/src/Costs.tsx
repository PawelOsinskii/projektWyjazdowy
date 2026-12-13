import { useState } from 'react'
import { api } from './api'
import { amountText, formatDate, money, rate, today } from './format'
import type { Category, Cost, TripDetails } from './types'
import { Field, FormError, readAmount, Segmented, amountProps, useSubmit } from './ui'

type Props = {
  trip: TripDetails
  categories: Category[]
  onTrip: (t: TripDetails) => void
  onCategories: (c: Category[]) => void
}

export function Costs(props: Props) {
  const { trip } = props
  const [editing, setEditing] = useState<string | null>(null) // id kosztu albo 'new'

  // Koszty przychodzą z API już posortowane po rodzaju – tu tylko grupujemy kolejne pozycje do wyświetlenia.
  const groups: { name: string; costs: Cost[] }[] = []
  for (const c of trip.costs) {
    const last = groups.at(-1)
    if (last && last.name === c.categoryName) last.costs.push(c)
    else groups.push({ name: c.categoryName, costs: [c] })
  }

  const form = (cost?: Cost) => (
    <>
      <CostForm {...props} cost={cost} onClose={() => setEditing(null)} />
      {cost && <CostPayments trip={trip} cost={cost} onTrip={props.onTrip} />}
    </>
  )

  return (
    <section>
      {editing === 'new' ? form() : (
        <button className="primary wide" onClick={() => setEditing('new')}>+ Dodaj koszt</button>
      )}

      {trip.costs.length === 0 && editing !== 'new' && (
        <p className="empty">Brak kosztów. Dodaj pierwszy, np. nocleg albo loty.</p>
      )}

      {groups.map(g => (
        <div key={g.name} className="group">
          <h3>{g.name}</h3>
          <ul className="list">
            {g.costs.map(c => (
              <li key={c.id}>
                {editing === c.id ? form(c) : (
                  <button className="card item row" onClick={() => setEditing(c.id)} aria-label={`Edytuj: ${c.name}`}>
                    <span className="grow">
                      {c.name}
                      <span className="muted small block">{c.pending ? <span className="pending-tag">czeka na wysłanie</span> : costDetail(c)}</span>
                      {!c.pending && <PaidStatus cost={c} />}
                    </span>
                    <strong className="nowrap">{c.pending ? money(c.amount, c.inEur) : money(c.totalPln)}</strong>
                  </button>
                )}
              </li>
            ))}
          </ul>
        </div>
      ))}

      {trip.costs.length > 0 && (
        <>
          <p className="total row"><span>Razem</span><strong>{money(trip.summary.totalCost)}</strong></p>
          <p className="row small"><span className="muted">Opłacone</span><span>{money(trip.summary.costsPaid)}</span></p>
          <p className="row small"><span className="muted">Zostało do zapłaty</span><strong>{money(trip.summary.costsToPay)}</strong></p>
        </>
      )}
      <p className="muted small">Kurs euro: 1 € = {rate(trip.eurRate)} zł (zmienisz w Ustawieniach)</p>
    </section>
  )
}

/** Stan opłacenia na liście kosztów. */
function PaidStatus({ cost: c }: { cost: Cost }) {
  if (c.remaining === 0) return <span className="paid-tag full block">opłacone ✓</span>
  if (c.paid === 0) return <span className="paid-tag none block">nieopłacone</span>
  return (
    <span className="paid-tag part block">
      zostało {money(c.remaining, c.inEur)}{c.inEur && ` (${money(c.remainingPln)})`}
    </span>
  )
}

/** Wpłaty na koszt: kilka wpłat (np. zaliczka i dopłata) albo „opłacone w całości” w podanym dniu. */
function CostPayments({ trip, cost: c, onTrip }: { trip: TripDetails; cost: Cost; onTrip: (t: TripDetails) => void }) {
  const [amount, setAmount] = useState('')
  const [date, setDate] = useState(today())
  const pay = useSubmit()
  const del = useSubmit()
  const cur = (v: number) => money(v, c.inEur)

  return (
    <div className="card form">
      <h2>Płatności</h2>
      {c.pending
        ? <p className="pending-note">Stan opłacenia przeliczy się po wysłaniu zmian.</p>
        : (
          <p className="small">
            Opłacono {cur(c.paid)} z {cur(c.total)}
            {c.remaining > 0
              ? <> · zostało <strong>{cur(c.remaining)}</strong>{c.inEur && ` (${money(c.remainingPln)})`}</>
              : <span className="positive"> · opłacone w całości ✓</span>}
          </p>
        )}
      {c.payments.length > 0 && (
        <ul className="payments">
          {c.payments.map(x => (
            <li key={x.id} className="row">
              <span>{formatDate(x.paidOn)}{x.pending && <span className="pending-tag"> czeka</span>}</span>
              <strong className="grow right">{cur(x.amount)}</strong>
              <button type="button" className="icon danger" aria-label={`Usuń wpłatę ${cur(x.amount)} z ${formatDate(x.paidOn)}`} disabled={del.busy}
                onClick={() => confirm(`Usunąć wpłatę ${cur(x.amount)} z ${formatDate(x.paidOn)}?`) &&
                  del.run(async () => onTrip(await api.deleteCostPayment(trip.id, c.id, x.id)))}>×</button>
            </li>
          ))}
        </ul>
      )}
      <FormError error={del.error} />

      {(c.remaining > 0 || c.pending) && (
        <>
          <div className="grid2">
            <Field label={`Kwota wpłaty (${c.inEur ? '€' : 'zł'})`} error={pay.field('amount')}>
              <input {...amountProps} value={amount} onChange={e => setAmount(e.target.value)} />
            </Field>
            <Field label="Data" error={pay.field('paidOn')}>
              <input type="date" value={date} onChange={e => setDate(e.target.value)} required />
            </Field>
          </div>
          <FormError error={pay.error} />
          <div className="actions">
            <button type="button" disabled={pay.busy}
              onClick={() => pay.run(async () => {
                onTrip(await api.addCostPayment(trip.id, c.id, { amount: readAmount('amount', amount, true)!, paidOn: date }))
                setAmount('')
              })}>
              Dodaj wpłatę
            </button>
            <span className="grow" />
            <button type="button" className="primary" disabled={pay.busy || !date}
              onClick={() => pay.run(async () => { onTrip(await api.payCostRest(trip.id, c.id, date)); setAmount('') })}>
              Opłacone w całości
            </button>
          </div>
          <p className="hint">„Opłacone w całości” dodaje wpłatę na całą resztę ({cur(c.remaining)}) z wybraną datą.</p>
        </>
      )}
    </div>
  )
}

function costDetail(c: Cost) {
  const amount = money(c.amount, c.inEur) + (c.inEur ? ` (${money(c.unitPln)})` : '')
  return c.perPerson ? `${amount} × ${c.multiplier} os.` : `${amount} za grupę`
}

const NEW_CATEGORY = '__new'

function CostForm(props: Props & { cost?: Cost; onClose: () => void }) {
  const { trip, cost, categories } = props
  const [categoryId, setCategoryId] = useState(cost?.categoryId ?? categories[0]?.id ?? '')
  const [newCategory, setNewCategory] = useState('')
  const [name, setName] = useState(cost?.name ?? '')
  const [amount, setAmount] = useState(amountText(cost?.amount))
  const [inEur, setInEur] = useState(cost?.inEur ?? false)
  const [perPerson, setPerPerson] = useState(cost?.perPerson ?? false)
  const s = useSubmit()
  const cat = useSubmit()

  const addCategory = () =>
    cat.run(async () => {
      const list = await api.addCategory(newCategory)
      props.onCategories(list)
      const added = list.find(c => c.name.toLowerCase() === newCategory.trim().toLowerCase())
      if (added) setCategoryId(added.id)
      setNewCategory('')
    })

  return (
    <form
      className="card form"
      onSubmit={e => {
        e.preventDefault()
        s.run(async () => {
          props.onTrip(await api.saveCost(trip.id, cost?.id, {
            categoryId, name, amount: readAmount('amount', amount, true)!, inEur, perPerson,
          }))
          props.onClose()
        })
      }}
    >
      <h2>{cost ? 'Edycja kosztu' : 'Nowy koszt'}</h2>

      <Field label="Rodzaj" error={s.field('categoryId')}>
        <select value={categoryId} onChange={e => setCategoryId(e.target.value)}>
          {categories.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
          <option value={NEW_CATEGORY}>+ Nowy rodzaj…</option>
        </select>
      </Field>

      {categoryId === NEW_CATEGORY && (
        <div className="inline-add">
          <Field label="Nazwa nowego rodzaju" error={cat.field('name')}>
            <input value={newCategory} onChange={e => setNewCategory(e.target.value)} placeholder="np. Sprzęt"
              onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); addCategory() } }} autoFocus />
          </Field>
          <button type="button" onClick={addCategory} disabled={cat.busy}>Dodaj rodzaj</button>
          {!cat.field('name') && <FormError error={cat.error} />}
        </div>
      )}

      <Field label="Nazwa (opcjonalnie)" error={s.field('name')} hint="puste = nazwa rodzaju">
        <input value={name} onChange={e => setName(e.target.value)} placeholder="np. Lot dla Andrzeja" />
      </Field>

      <div className="grid2">
        <Field label={`Kwota (${inEur ? '€' : 'zł'})`} error={s.field('amount')}>
          <input {...amountProps} value={amount} onChange={e => setAmount(e.target.value)} required />
        </Field>
        <Segmented label="Waluta" value={inEur} onChange={setInEur} options={[[false, 'PLN'], [true, 'EUR']]} />
      </div>

      <Segmented label="Liczony" value={perPerson} onChange={setPerPerson}
        options={[[false, 'Za grupę'], [true, `Za osobę (×${trip.summary.people})`]]} />

      <FormError error={s.error} />
      <div className="actions">
        {cost && (
          <button type="button" className="danger" disabled={s.busy}
            onClick={() => confirm(`Usunąć koszt „${cost.name}”?`) &&
              s.run(async () => { props.onTrip(await api.deleteCost(trip.id, cost.id)); props.onClose() })}>
            Usuń
          </button>
        )}
        <span className="grow" />
        <button type="button" onClick={props.onClose}>Anuluj</button>
        <button className="primary" disabled={s.busy || categoryId === NEW_CATEGORY}>{s.busy ? 'Zapisywanie…' : 'Zapisz'}</button>
      </div>
    </form>
  )
}
