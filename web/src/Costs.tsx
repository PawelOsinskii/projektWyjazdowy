import { useState, type ReactNode } from 'react'
import { api, ApiError } from './api'
import { amountText, copyText, dateValue, formatDate, money, rate, today } from './format'
import { CurrencySelect, RateNote, symbolOf } from './Currency'
import type { Category, Cost, TripDetails } from './types'
import { Field, FormError, readAmount, Segmented, amountProps, useSubmit } from './ui'
import { PaymentList } from './Payments'

const VIEW_KEY = 'wyjazdy.costsView'

type Props = {
  trip: TripDetails
  categories: Category[]
  onTrip: (t: TripDetails) => void
  onCategories: (c: Category[]) => void
}

export function Costs(props: Props) {
  const { trip } = props
  const [editing, setEditing] = useState<string | null>(null) // id kosztu albo 'new'
  const [paying, setPaying] = useState<string | null>(null)   // koszt w obcej walucie: okienko „ile pobrało z karty”
  const [view, setViewState] = useState<'all' | 'toPay'>(() => sessionStorage.getItem(VIEW_KEY) === 'toPay' ? 'toPay' : 'all')
  const setView = (v: 'all' | 'toPay') => { sessionStorage.setItem(VIEW_KEY, v); setViewState(v); setEditing(null) }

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

  // remaining – w widoku „Do opłacenia” po prawej kwota, która została (w zł).
  const quick = useSubmit()
  // Koszt w zł: „Opłacone” od razu (dziś); w obcej walucie najpierw kwota pobrana z karty w zł.
  const payRest = (c: Cost, date: string) =>
    c.currency === 'PLN' ? quick.run(async () => props.onTrip(await api.payCostRest(trip.id, c.id, date))) : setPaying(c.id)

  const row = (c: Cost, remaining = false) => editing === c.id ? form(c) : (
    <>
    <div className="quick-row">
      <button className="card item row" onClick={() => setEditing(c.id)} aria-label={`Edytuj: ${c.name}`}>
        <span className="grow">
          {c.name}
          <span className="muted small block">{c.pending ? <span className="pending-tag">czeka na wysłanie</span> : costDetail(c)}</span>
          {!c.pending && <PaidStatus cost={c} />}
        </span>
        <strong className="nowrap">{c.pending ? money(c.amount, c.currency) : money(remaining ? c.remainingPln : c.totalPln)}</strong>
      </button>
      {!c.pending && c.remaining > 0 && (
        // Płatność automatyczna po terminie: „Pobrano” z dniem pobrania z karty; inaczej „Opłacone” z dzisiejszą datą.
        c.payState === 'awaitingConfirmation' && c.dueDate ? (
          <button className="quick-pay" disabled={quick.busy} aria-label={`Opłatę pobrano ${formatDate(c.dueDate)}: ${c.name}`}
            title="Karta pobrała opłatę – wpłata z dniem pobrania"
            onClick={() => payRest(c, c.dueDate!)}>
            ✓<span>Pobrano</span>
          </button>
        ) : (
          <button className="quick-pay" disabled={quick.busy} aria-label={`Opłacone w całości (dziś): ${c.name}`}
            title="Opłacone w całości – z dzisiejszą datą (zmienisz ją w szczegółach)"
            onClick={() => payRest(c, today())}>
            ✓<span>Opłacone</span>
          </button>
        )
      )}
    </div>
    {paying === c.id && <PayInPln trip={trip} cost={c} onTrip={props.onTrip} onClose={() => setPaying(null)} />}
    </>
  )

  return (
    <section>
      <FormError error={quick.error} />
      {trip.costs.length > 0 && (
        <Segmented label="Pokaż" value={view} onChange={setView}
          options={[['all', `Wszystkie (${trip.costs.length})`], ['toPay', `Do opłacenia (${trip.toPay.items.length})`]]} />
      )}

      {view === 'toPay' && trip.costs.length > 0
        ? <ToPayView trip={trip} row={row} onTrip={props.onTrip} />
        : <>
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
            {g.costs.map(c => <li key={c.id}>{row(c)}</li>)}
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
      </>}
      {trip.missingRates?.length > 0 && (
        <p className="error small">Brak kursu: {trip.missingRates.join(', ')} – koszty w tej walucie liczą się jako 0 zł. Uzupełnij w Ustawieniach.</p>
      )}
      {trip.rates?.filter(r => r.inUse).length > 0 && (
        <p className="muted small">Kursy: {trip.rates.filter(r => r.inUse).map(r => `1 ${r.symbol} = ${rate(r.rate)} zł`).join(' · ')} (zmienisz w Ustawieniach)</p>
      )}
    </section>
  )
}

/** Stan opłacenia na liście kosztów, z terminem (stan względem dzisiejszej daty liczy serwer). */
function PaidStatus({ cost: c }: { cost: Cost }) {
  if (c.payState === 'paid') return <span className="paid-tag full block">opłacone ✓</span>
  const due = c.dueDate ? shortDate(c.dueDate) : ''
  const when = {
    awaitingConfirmation: ` · karta miała pobrać ${due} – potwierdź`,
    overdue: ` · po terminie (do ${due})`,
    autoScheduled: ` · karta pobierze ${due}`,
    due: ` · zapłać do ${due}`,
    noDate: '',
  }[c.payState]
  const late = c.payState === 'overdue' || c.payState === 'awaitingConfirmation'
  return (
    <span className={`paid-tag block ${late ? 'late' : c.paid === 0 ? 'none' : 'part'}`}>
      {c.paid === 0 ? 'nieopłacone' : <>zostało {money(c.remaining, c.currency)}{c.currency !== 'PLN' && ` (${money(c.remainingPln)})`}</>}
      {when}
    </span>
  )
}

const shortDate = (iso: string) => formatDate(iso).replace(/\.\d{4}$/, '')

/** Nieopłacone koszty wg terminu: wymagające uwagi, najbliższe 30 dni, później, bez terminu; sumy i eksport. */
function ToPayView({ trip, row, onTrip }: { trip: TripDetails; row: (c: Cost, remaining?: boolean) => ReactNode; onTrip: (t: TripDetails) => void }) {
  const copy = useSubmit()
  const [copied, setCopied] = useState(false)
  const { toPay } = trip
  const groups: { title: string; costs: Cost[] }[] = []
  for (const i of toPay.items) {
    const c = trip.costs.find(x => x.id === i.costId)
    if (!c) continue
    const last = groups.at(-1)
    if (last && last.title === i.groupTitle) last.costs.push(c)
    else groups.push({ title: i.groupTitle, costs: [c] })
  }

  return (
    <>
      {!!trip.pendingChanges && (
        <p className="pending-note">Lista przeliczy się po wysłaniu zmian ({trip.pendingChanges}).</p>
      )}
      {toPay.items.length === 0 && <p className="empty">Wszystko opłacone ✓</p>}

      {groups.map(g => (
        <div key={g.title} className="group">
          <h3>{g.title}</h3>
          <ul className="list">
            {g.costs.map(c => (
              <li key={c.id}>
                {row(c, true)}
              </li>
            ))}
          </ul>
        </div>
      ))}

      {toPay.items.length > 0 && (
        <>
          <p className="row small"><span className="muted">Pobierze się automatycznie</span><span>{money(toPay.autoPln)}</span></p>
          <p className="row small"><span className="muted">Do zapłacenia ręcznie</span><span>{money(toPay.manualPln)}</span></p>
          <p className="total row"><span>Razem do opłacenia</span><strong>{money(toPay.totalPln)}</strong></p>
          <div className="actions">
            <button disabled={copy.busy} onClick={() => copy.run(async () => {
              let text: string
              try { text = (await api.toPayText(trip.id)).text }
              catch (e) { throw e instanceof ApiError && e.message.startsWith('Brak internetu') ? new ApiError('Kopiowanie listy wymaga internetu.') : e }
              try { await copyText(text); setCopied(true) }
              catch { throw new ApiError('Nie udało się skopiować listy.') }
            })}>{copied ? 'Skopiowano ✓' : 'Kopiuj listę'}</button>
            <a className="button" href={api.toPayCsvUrl(trip.id)} download>Pobierz CSV (Excel)</a>
          </div>
          <FormError error={copy.error} />
        </>
      )}
    </>
  )
}

/** Opłacenie reszty kosztu w obcej walucie z listy: podajesz, ile faktycznie pobrało z karty (w zł) – bez tego się nie da. */
function PayInPln({ trip, cost: c, onTrip, onClose }: { trip: TripDetails; cost: Cost; onTrip: (t: TripDetails) => void; onClose: () => void }) {
  const [pln, setPln] = useState('')
  const [date, setDate] = useState(c.payState === 'awaitingConfirmation' && c.dueDate ? c.dueDate : today())
  const s = useSubmit()
  return (
    <form className="card form pay-pln" onSubmit={e => {
      e.preventDefault()
      s.run(async () => { onTrip(await api.payCostRest(trip.id, c.id, date, readAmount('amountPln', pln, true)!)); onClose() })
    }}>
      <p className="small">Opłacasz resztę <strong>{money(c.remaining, c.currency)}</strong> – {c.name}</p>
      <div className="grid2">
        <Field label="Ile pobrało z karty (zł)" error={s.field('amountPln')} hint={`po kursie wyjazdu ok. ${money(c.remainingPln)}`}>
          <input {...amountProps} value={pln} onChange={e => setPln(e.target.value)} required autoFocus />
        </Field>
        <Field label="Data" error={s.field('paidOn')}>
          <input type="date" value={date} onChange={e => setDate(e.target.value)} required />
        </Field>
      </div>
      <FormError error={s.field('amountPln') ? null : s.error} />
      <div className="actions">
        <button type="button" onClick={onClose}>Anuluj</button>
        <span className="grow" />
        <button className="primary" disabled={s.busy || !pln.trim() || !date}>Opłacone</button>
      </div>
    </form>
  )
}

/** Wpłaty na koszt: kilka wpłat (np. zaliczka i dopłata) albo „opłacone w całości” w podanym dniu. */
function CostPayments({ trip, cost: c, onTrip }: { trip: TripDetails; cost: Cost; onTrip: (t: TripDetails) => void }) {
  const [amount, setAmount] = useState('')
  const [pln, setPln] = useState('')
  const foreign = c.currency !== 'PLN'
  // W obcej walucie wpłata zawsze z kwotą faktycznie zapłaconą w zł (bez niej nie da się oznaczyć opłacenia).
  const plnValue = () => (foreign ? readAmount('amountPln', pln, true)! : undefined)
  // Płatność automatyczna po terminie: domyślnie dzień pobrania z karty.
  const [date, setDate] = useState(c.autoPay && c.dueDate && c.dueDate <= today() ? c.dueDate : today())
  const pay = useSubmit()
  const cur = (v: number) => money(v, c.currency)

  return (
    <div className="card form">
      <h2>Płatności</h2>
      {c.pending
        ? <p className="pending-note">Stan opłacenia przeliczy się po wysłaniu zmian.</p>
        : (
          <p className="small">
            Opłacono {cur(c.paid)} z {cur(c.total)}{foreign && c.paid > 0 && ` (zapłacono ${money(c.paidPln)})`}
            {c.remaining > 0
              ? <> · zostało <strong>{cur(c.remaining)}</strong>{c.currency !== 'PLN' && ` (${money(c.remainingPln)})`}</>
              : <span className="positive"> · opłacone w całości ✓</span>}
          </p>
        )}
      <PaymentList payments={c.payments} format={cur} withPln={foreign}
        onDate={async (x, d, amountPln) => onTrip(await api.setCostPaymentDate(trip.id, c.id, x.id, d, amountPln))}
        onDelete={async x => onTrip(await api.deleteCostPayment(trip.id, c.id, x.id))} />

      {(c.remaining > 0 || c.pending) && (
        <>
          <div className="grid2">
            <Field label={`Kwota wpłaty (${symbolOf(trip, c.currency)})`} error={pay.field('amount')}>
              <input {...amountProps} value={amount} onChange={e => setAmount(e.target.value)} />
            </Field>
            <Field label="Data" error={pay.field('paidOn')}>
              <input type="date" value={date} onChange={e => setDate(e.target.value)} required />
            </Field>
          </div>
          {foreign && (
            <Field label="Ile pobrało z karty (zł)" error={pay.field('amountPln')}
              hint="wymagane – zapłacona część liczy się w budżecie w złotych, bez kursu">
              <input {...amountProps} value={pln} onChange={e => setPln(e.target.value)} />
            </Field>
          )}
          <FormError error={pay.field('amountPln') ? null : pay.error} />
          <div className="actions">
            <button type="button" disabled={pay.busy}
              onClick={() => pay.run(async () => {
                onTrip(await api.addCostPayment(trip.id, c.id, { amount: readAmount('amount', amount, true)!, paidOn: date, amountPln: plnValue() }))
                setAmount(''); setPln('')
              })}>
              Dodaj wpłatę
            </button>
            <span className="grow" />
            <button type="button" className="primary" disabled={pay.busy || !date}
              onClick={() => pay.run(async () => { onTrip(await api.payCostRest(trip.id, c.id, date, plnValue())); setAmount(''); setPln('') })}>
              Opłacone w całości
            </button>
          </div>
          <p className="hint">„Opłacone w całości” dodaje wpłatę na całą resztę ({cur(c.remaining)}) z wybraną datą{foreign && ' i kwotą w zł z karty'}.</p>
        </>
      )}
    </div>
  )
}

function costDetail(c: Cost) {
  // Po kursie tylko, gdy nic jeszcze nie zapłacono – potem kwota w zł zależy od tego, ile pobrało z karty.
  const amount = money(c.amount, c.currency) + (c.currency !== 'PLN' && c.paid === 0 ? ` (${money(c.unitPln)})` : '')
  return c.perPerson ? `${amount} × ${c.multiplier} os.` : `${amount} za grupę`
}

const NEW_CATEGORY = '__new'

function CostForm(props: Props & { cost?: Cost; onClose: () => void }) {
  const { trip, cost, categories } = props
  const [categoryId, setCategoryId] = useState(cost?.categoryId ?? categories[0]?.id ?? '')
  const [newCategory, setNewCategory] = useState('')
  const [name, setName] = useState(cost?.name ?? '')
  const [amount, setAmount] = useState(amountText(cost?.amount))
  const [currency, setCurrency] = useState(cost?.currency ?? 'PLN')
  const [perPerson, setPerPerson] = useState(cost?.perPerson ?? false)
  const fromHotel = !!cost?.hotelId
  const [dueDate, setDueDate] = useState(cost?.dueDate ?? '')
  const [autoPay, setAutoPay] = useState(cost?.autoPay ?? false)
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
            categoryId, name, amount: readAmount('amount', amount, true)!, currency, perPerson,
            dueDate: dateValue(dueDate), autoPay,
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

      {fromHotel && <p className="hint">🏨 Koszt z ceny hotelu – nazwę, kwotę i walutę zmienisz w zakładce „Loty i noclegi”.</p>}
      {!fromHotel && <>
      <Field label="Nazwa (opcjonalnie)" error={s.field('name')} hint="puste = nazwa rodzaju">
        <input value={name} onChange={e => setName(e.target.value)} placeholder="np. Lot dla Andrzeja" />
      </Field>

      <div className="grid2">
        <Field label={`Kwota (${symbolOf(trip, currency)})`} error={s.field('amount')}>
          <input {...amountProps} value={amount} onChange={e => setAmount(e.target.value)} required />
        </Field>
        <CurrencySelect trip={trip} value={currency} onChange={setCurrency} error={s.field('currency')} />
      </div>
      <RateNote trip={trip} code={currency} />

      <Segmented label="Liczony" value={perPerson} onChange={setPerPerson}
        options={[[false, 'Za grupę'], [true, `Za osobę (×${trip.summary.people})`]]} />
      </>}

      <Field label={autoPay ? 'Dzień pobrania z karty' : 'Termin płatności (opcjonalnie)'} error={s.field('dueDate')}
        hint={autoPay ? 'karta pobierze resztę – po tym dniu potwierdzisz „Opłatę pobrano”' : undefined}>
        <input type="date" value={dueDate} onChange={e => setDueDate(e.target.value)} required={autoPay} />
      </Field>
      <label className="check">
        <input type="checkbox" checked={autoPay} onChange={e => setAutoPay(e.target.checked)} />
        Płatność automatyczna (np. karta przypisana do rezerwacji)
      </label>

      <FormError error={s.error} />
      <div className="actions">
        {cost && !fromHotel && (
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
