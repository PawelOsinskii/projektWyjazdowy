import { useState } from 'react'
import { api } from './api'
import { amountText, money, rate } from './format'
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

  const form = (cost?: Cost) => <CostForm {...props} cost={cost} onClose={() => setEditing(null)} />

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
        <p className="total row"><span>Razem</span><strong>{money(trip.summary.totalCost)}</strong></p>
      )}
      <p className="muted small">Kurs euro: 1 € = {rate(trip.eurRate)} zł (zmienisz w Ustawieniach)</p>
    </section>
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
