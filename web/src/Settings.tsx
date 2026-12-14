import { useState } from 'react'
import { api } from './api'
import { amountText, dateValue, formatDate } from './format'
import { CurrencySelect } from './Currency'
import { Scene, themes } from './Scene'
import type { Category, Rate, TripDetails, GuestInfoInput } from './types'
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
        <FormError error={s.error} />
        {saved && !s.error && <p className="positive small" role="status">Zapisano.</p>}
        <button className="primary wide" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Zapisz'}</button>
      </form>

      <ThemeCard trip={trip} onTrip={onTrip} />
      {trip.organized && <SharingCard key={JSON.stringify(trip.guests)} trip={trip} onTrip={onTrip} />}

      <RatesCard trip={trip} onTrip={onTrip} />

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

/**
 * Udostępnianie: strona gościa (limit miejsc, cena dla gości – tylko informacja, „Pokaż gościom”)
 * i „Budżet potwierdzony” – dopiero wtedy uczestnik widzi w panelu swoją kwotę do dopłaty.
 */
/** Ilustracja wyjazdu: „Automatycznie” (z nazwy i planu – liczy serwer) albo wybrana ręcznie. */
function ThemeCard({ trip, onTrip }: { trip: TripDetails; onTrip: (t: TripDetails) => void }) {
  const s = useSubmit()
  const chosen = trip.theme?.chosen ?? null
  const pick = (theme: string | null) => s.run(async () => onTrip(await api.setTheme(trip.id, theme)))
  return (
    <section className="card">
      <h2>Ilustracja wyjazdu</h2>
      <p className="hint">Widać ją na liście wyjazdów, w panelu uczestnika i na stronie gościa.</p>
      <div className="theme-grid">
        <button type="button" className={'theme-option' + (chosen === null ? ' selected' : '')} disabled={s.busy} onClick={() => pick(null)}>
          <Scene theme={trip.theme?.theme} /><span>✨ Automatycznie</span>
        </button>
        {themes.map(([key, label, icon]) => (
          <button key={key} type="button" className={'theme-option' + (chosen === key ? ' selected' : '')} disabled={s.busy} onClick={() => pick(key)}>
            <Scene theme={key} /><span>{icon} {label}</span>
          </button>
        ))}
      </div>
      <FormError error={s.error} />
    </section>
  )
}

function SharingCard({ trip, onTrip }: { trip: TripDetails; onTrip: (t: TripDetails) => void }) {
  const g = trip.guests
  const [max, setMax] = useState(String(g.maxPeople))
  const [price, setPrice] = useState(amountText(g.guestPrice))
  const [show, setShow] = useState(g.showToGuests)
  const [confirmed, setConfirmed] = useState(g.budgetConfirmed)
  const [included, setIncluded] = useState(g.included ?? '')
  const [excluded, setExcluded] = useState(g.excluded ?? '')
  const [doc, setDoc] = useState<string>(g.document ?? '')
  const [deadline, setDeadline] = useState(g.signupDeadline ?? '')
  const [deposit, setDeposit] = useState(amountText(g.deposit))
  const [depositDue, setDepositDue] = useState(g.depositDue ?? '')
  const [saved, setSaved] = useState(false)
  const s = useSubmit()
  return (
    <form className="card form" onSubmit={e => {
      e.preventDefault()
      setSaved(false)
      s.run(async () => {
        onTrip(await api.setGuestInfo(trip.id, {
          maxPeople: readCount('maxPeople', max), guestPrice: readAmount('guestPrice', price, false),
          showToGuests: show, budgetConfirmed: confirmed,
          included, excluded, document: (doc || null) as GuestInfoInput['document'], signupDeadline: deadline || null,
          deposit: readAmount('deposit', deposit, false), depositDue: depositDue || null,
        }))
        setSaved(true)
      })
    }}>
      <h2>Udostępnianie</h2>
      <p className="muted small">Zapisanych: <strong>{g.signed}/{g.maxPeople}</strong> (bez organizatorów).</p>
      <div className="grid2">
        <Field label="Limit miejsc" error={s.field('maxPeople')} hint="bez organizatorów">
          <input inputMode="numeric" value={max} onChange={e => setMax(e.target.value)} />
        </Field>
        <Field label="Cena dla gości (zł)" error={s.field('guestPrice')} hint="tylko informacja – nie liczy się do budżetu">
          <input {...amountProps} placeholder="bez ceny" value={price} onChange={e => setPrice(e.target.value)} />
        </Field>
      </div>
      <label className="check">
        <input type="checkbox" checked={show} onChange={e => setShow(e.target.checked)} />
        <span>Pokaż gościom<span className="muted small block">wyjazd na stronie gościa: nazwa, daty, hotele, cena dla gości i „zapisanych {g.signed}/{max || g.maxPeople}”</span></span>
      </label>
      <h3>Strona wyjazdu dla gości</h3>
      <Field label="Co w cenie" error={s.field('included')} hint="jedna pozycja w linii, np. lot z bagażem podręcznym">
        <textarea rows={4} value={included} onChange={e => setIncluded(e.target.value)} />
      </Field>
      <Field label="Poza ceną" error={s.field('excluded')} hint="jedna pozycja w linii, np. jedzenie, podatek miejski">
        <textarea rows={3} value={excluded} onChange={e => setExcluded(e.target.value)} />
      </Field>
      <div className="grid2">
        <Field label="Dokument" error={s.field('document')}>
          <select value={doc} onChange={e => setDoc(e.target.value)}>
            <option value="">nie podawaj</option>
            <option value="idCard">wystarczy dowód osobisty</option>
            <option value="passport">potrzebny paszport</option>
          </select>
        </Field>
        <Field label="Zapisy do" error={s.field('signupDeadline')}>
          <input type="date" value={deadline} onChange={e => setDeadline(e.target.value)} />
        </Field>
        <Field label="Zaliczka (zł)" error={s.field('deposit')} hint="tylko informacja – nie liczy się do budżetu">
          <input {...amountProps} placeholder="bez zaliczki" value={deposit} onChange={e => setDeposit(e.target.value)} />
        </Field>
        <Field label="Zaliczka do" error={s.field('depositDue')}>
          <input type="date" value={depositDue} onChange={e => setDepositDue(e.target.value)} />
        </Field>
      </div>
      <label className="check">
        <input type="checkbox" checked={confirmed} onChange={e => setConfirmed(e.target.checked)} />
        <span>Budżet potwierdzony<span className="muted small block">uczestnicy widzą w panelu, ile mają dopłacić; bez tego – „do potwierdzenia”</span></span>
      </label>
      <FormError error={s.error} />
      {saved && !s.error && <p className="positive small" role="status">Zapisano.</p>}
      <button className="primary wide" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Zapisz udostępnianie'}</button>
    </form>
  )
}

/** Waluty i kursy wyjazdu: z NBP (jednym przyciskiem) albo wpisane ręcznie (np. kurs kantoru). */
function RatesCard({ trip, onTrip }: { trip: TripDetails; onTrip: (t: TripDetails) => void }) {
  const [adding, setAdding] = useState('EUR')
  const nbp = useSubmit()
  const rates = trip.rates ?? []
  const free = (trip.currencies ?? []).filter(c => c.code !== 'PLN' && !rates.some(r => r.code === c.code))

  return (
    <div className="card form">
      <h2>Waluty i kursy</h2>
      <p className="muted small">Ile złotych za 1 jednostkę. Kurs dodaje się sam przy pierwszym koszcie w danej walucie (średni kurs NBP).</p>
      {trip.missingRates?.length > 0 && <p className="error small">Brak kursu: {trip.missingRates.join(', ')}.</p>}
      {rates.length === 0
        ? <p className="muted small">Wyjazd ma tylko koszty w złotych.</p>
        : <ul className="rates">{rates.map(r => <RateRow key={r.code} trip={trip} rate={r} onTrip={onTrip} />)}</ul>}
      {rates.length > 0 && (
        <button type="button" disabled={nbp.busy} onClick={() => nbp.run(async () => onTrip(await api.nbpRates(trip.id)))}>
          {nbp.busy ? 'Pobieram…' : '🔄 Pobierz aktualne kursy z NBP'}
        </button>
      )}
      {free.length > 0 && (
        <div className="inline-add">
          <CurrencySelect trip={{ ...trip, currencies: free }} value={free.some(c => c.code === adding) ? adding : free[0].code} onChange={setAdding} />
          <button type="button" disabled={nbp.busy}
            onClick={() => nbp.run(async () => onTrip(await api.nbpRates(trip.id, [free.some(c => c.code === adding) ? adding : free[0].code])))}>
            Dodaj walutę (kurs z NBP)
          </button>
        </div>
      )}
      <FormError error={nbp.error} />
    </div>
  )
}

function RateRow({ trip, rate: r, onTrip }: { trip: TripDetails; rate: Rate; onTrip: (t: TripDetails) => void }) {
  const [value, setValue] = useState(amountText(r.rate))
  const s = useSubmit()
  const changed = value !== amountText(r.rate)
  return (
    <li>
      <div className="row rate-row">
        <strong className="rate-code">{r.code}</strong>
        <span className="muted small grow">{r.name}</span>
        <input className="rate-input" {...amountProps} placeholder="0,0000" aria-label={`Kurs ${r.code} w zł`}
          value={value} onChange={e => setValue(e.target.value)} />
        <span className="small">zł</span>
      </div>
      <div className="row small">
        <span className="muted grow">
          {r.pending ? 'czeka na wysłanie' : r.nbpDate ? `NBP z ${formatDate(r.nbpDate)}` : 'wpisany ręcznie'}
          {!r.inUse && ' · nieużywana'}
        </span>
        {changed && (
          <button type="button" className="small-button" disabled={s.busy}
            onClick={() => s.run(async () => onTrip(await api.setRate(trip.id, r.code, readAmount('rate', value, true)!)))}>Zapisz kurs</button>
        )}
        {!r.inUse && !changed && (
          <button type="button" className="icon danger" aria-label={`Usuń walutę ${r.code}`} disabled={s.busy}
            onClick={() => s.run(async () => onTrip(await api.deleteRate(trip.id, r.code)))}>×</button>
        )}
      </div>
      {s.field('rate') && <p className="error small">{s.field('rate')}</p>}
      <FormError error={s.field('rate') ? null : s.error} />
    </li>
  )
}
