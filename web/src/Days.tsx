import { useState } from 'react'
import { api } from './api'
import { CurrencySelect } from './Currency'
import { NearbyPanel } from './Nearby'
import { amountText, dateValue, timeText, timeValue } from './format'
import type { Category, PlanItem, PlanItemFields, PlanItemKind, Place, TripDetails } from './types'
import { Field, FormError, Segmented, amountProps, readAmount, useSubmit } from './ui'

type Props = { trip: TripDetails; categories: Category[]; onTrip: (t: TripDetails) => void }

export const kinds: [PlanItemKind, string, string][] = [
  ['sightseeing', 'Zwiedzanie', '🏛️'],
  ['food', 'Jedzenie', '🍽️'],
  ['activity', 'Aktywność', '🏃'],
  ['transport', 'Transport', '🚌'],
  ['other', 'Inne', '📌'],
]
const kindIcon = (k: PlanItemKind) => kinds.find(x => x[0] === k)?.[2] ?? '📌'

/** Rodzaj kosztu podpowiadany przy „dodaj jako koszt”. */
const costCategoryFor: Record<PlanItemKind, string> = {
  sightseeing: 'Bilety', activity: 'Bilety', food: 'Jedzenie', transport: 'Transport na miejscu', other: 'Inne',
}

const weekday = ['niedziela', 'poniedziałek', 'wtorek', 'środa', 'czwartek', 'piątek', 'sobota']
const pad = (n: number) => String(n).padStart(2, '0')
/** „piątek 29.01” */
export function dayLabel(iso: string) {
  const d = new Date(iso + 'T00:00:00')
  return `${weekday[d.getDay()]} ${pad(d.getDate())}.${pad(d.getMonth() + 1)}`
}
/** „Dzień 1 · piątek 29.01” – do list wyboru dnia (mieści się na telefonie). */
export const dayOption = (iso: string, n: number) => `Dzień ${n + 1} · ${dayLabel(iso)}`

/** Wybór widoku planu i mapy: cały wyjazd, jeden dzień albo pomysły. */
export const ALL = 'all'
export const IDEAS = 'ideas'

export function DaySelect({ trip, value, onChange, label }:
  { trip: TripDetails; value: string; onChange: (v: string) => void; label: string }) {
  const i = trip.days.indexOf(value)
  return (
    <div className="day-select">
      <Field label={label}>
        <select value={value} onChange={e => onChange(e.target.value)}>
          <option value={ALL}>Cały wyjazd</option>
          {trip.days.map((d, n) => <option key={d} value={d}>{dayOption(d, n)}</option>)}
          <option value={IDEAS}>Do zaplanowania</option>
        </select>
      </Field>
      {i >= 0 && (
        <div className="day-step">
          <button disabled={i === 0} onClick={() => onChange(trip.days[i - 1])} aria-label="Poprzedni dzień">‹</button>
          <button disabled={i === trip.days.length - 1} onClick={() => onChange(trip.days[i + 1])} aria-label="Następny dzień">›</button>
        </div>
      )}
    </div>
  )
}

const durations: [number | null, string][] = [
  [null, 'brak'], [30, '30 min'], [60, '1 h'], [90, '1,5 h'], [120, '2 h'], [180, '3 h'], [240, '4 h'], [360, '6 h'], [480, 'cały dzień'],
]
export const durationText = (m: number | null) =>
  m === null ? '' : durations.find(d => d[0] === m)?.[1] ?? (m < 60 ? `${m} min` : `${amountText(Math.round(m / 6) / 10)} h`)

const byOrder = (a: PlanItem, b: PlanItem) => a.order - b.order

export function Days({ trip, categories, onTrip, view, onView }: Props & { view: string; onView: (v: string) => void }) {
  // id punktu albo 'new:<data>' / 'new:' (pomysł)
  const [editing, setEditing] = useState<string | null>(null)
  const move = useSubmit()
  // dzień, dla którego otwarty jest panel „w pobliżu” ('' – bez dnia), albo null
  const [nearby, setNearby] = useState<string | null>(null)
  const panel = (day: string) => nearby === day &&
    <NearbyPanel trip={trip} day={day || null} onTrip={onTrip} onClose={() => setNearby(null)} />
  const ideas = trip.planItems.filter(i => i.date === null).sort(byOrder)

  const list = (items: PlanItem[], date: string | null) => (
    <>
      <ul className="list">
        {items.map((i, n) => (
          <li key={i.id}>
            {editing === i.id
              ? <ItemForm trip={trip} categories={categories} item={i} onTrip={onTrip} onClose={() => setEditing(null)} />
              : <ItemCard item={i} first={n === 0} last={n === items.length - 1} busy={move.busy}
                  onEdit={() => setEditing(i.id)}
                  onMove={delta => move.run(async () => onTrip(await api.movePlanItem(trip.id, i.id, delta)))} />}
          </li>
        ))}
      </ul>
      {editing === 'new:' + (date ?? '')
        ? <ItemForm trip={trip} categories={categories} date={date} onTrip={onTrip} onClose={() => setEditing(null)} />
        : <div className="day-actions">
            <button className={items.length ? 'grow' : 'grow add-empty'} onClick={() => setEditing('new:' + (date ?? ''))}>
              {date ? '+ Dodaj punkt' : '+ Dodaj pomysł'}
            </button>
            {date && nearby !== date && (
              <button className={items.length ? '' : 'add-empty'} onClick={() => setNearby(date)} aria-label={`Atrakcje w pobliżu – ${dayLabel(date)}`}>🔍 W pobliżu</button>
            )}
          </div>}
      {date && panel(date)}
    </>
  )

  return (
    <section>
      {trip.days.length === 0 && <DatesCard trip={trip} onTrip={onTrip} />}
      <FormError error={move.error} />
      {nearby === ''
        ? panel('')
        : <button className="wide" onClick={() => setNearby('')}>🔍 Atrakcje w pobliżu</button>}

      {trip.days.length > 0 && <DaySelect trip={trip} value={view} onChange={onView} label="Pokaż dni" />}

      {trip.days.map((day, n) => (view === ALL || view === day) && (
        <div key={day} className="day">
          <div className="row day-head">
            <h3>Dzień {n + 1} · {dayLabel(day)}</h3>
            {trip.dayRoutes.find(r => r.date === day) && (
              <a className="small" href={trip.dayRoutes.find(r => r.date === day)!.link} target="_blank" rel="noreferrer">🧭 Trasa dnia</a>
            )}
          </div>
          {list(trip.planItems.filter(i => i.date === day).sort(byOrder), day)}
        </div>
      ))}

      {(view === ALL || view === IDEAS) && <div className="day">
        <h3>Do zaplanowania</h3>
        {ideas.length === 0 && <p className="muted small">Pomysły bez dnia – np. atrakcje, które chcesz zobaczyć. Dzień ustawisz później.</p>}
        {list(ideas, null)}
      </div>}
    </section>
  )
}

function DatesCard({ trip, onTrip }: { trip: TripDetails; onTrip: (t: TripDetails) => void }) {
  const [start, setStart] = useState(trip.suggestedStart ?? '')
  const [end, setEnd] = useState(trip.suggestedEnd ?? '')
  const s = useSubmit()
  return (
    <form className="card form" onSubmit={e => {
      e.preventDefault()
      s.run(async () => onTrip(await api.updateTrip(trip.id, {
        name: trip.name, organized: trip.organized, plannedPayers: trip.plannedPayers, organizers: trip.organizers,
        pricePerPerson: trip.pricePerPerson, targetProfit: trip.targetProfit,
        startDate: dateValue(start), endDate: dateValue(end),
      })))
    }}>
      <h2>Kiedy jedziecie?</h2>
      <p className="muted small">
        {trip.suggestedStart ? 'Podpowiedź z lotów i hoteli – popraw, jeśli trzeba.' : 'Z dat powstaną dni planu.'}
      </p>
      <div className="grid2">
        <Field label="Początek" error={s.field('startDate')}>
          <input type="date" value={start} onChange={e => setStart(e.target.value)} required />
        </Field>
        <Field label="Koniec" error={s.field('endDate')}>
          <input type="date" value={end} min={start || undefined} onChange={e => setEnd(e.target.value)} required />
        </Field>
      </div>
      <FormError error={s.error} />
      <button className="primary wide" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Ustaw daty'}</button>
    </form>
  )
}

function ItemCard(props: { item: PlanItem; first: boolean; last: boolean; busy: boolean; onEdit: () => void; onMove: (d: -1 | 1) => void }) {
  const i = props.item
  const meta = [timeText(i.time), durationText(i.durationMinutes)].filter(Boolean).join(' · ')
  return (
    <div className="card plan-item">
      <div className="row top">
        <span className="kind-icon" aria-hidden>{kindIcon(i.kind)}</span>
        <button className="item plain grow" onClick={props.onEdit}>
          {meta && <span className="muted small block">{meta}</span>}
          <strong className="block">{i.title}</strong>
          {i.placeName && i.placeName !== i.title && <span className="small block">{i.placeName}</span>}
          {i.description && <span className="muted small block clamp">{i.description}</span>}
          {i.pending && <span className="pending-tag block">czeka na wysłanie</span>}
        </button>
        <span className="move">
          <button className="icon" aria-label="Wyżej" disabled={props.first || props.busy} onClick={() => props.onMove(-1)}>↑</button>
          <button className="icon" aria-label="Niżej" disabled={props.last || props.busy} onClick={() => props.onMove(1)}>↓</button>
        </span>
      </div>
      {(i.mapsLink || i.link) && (
        <div className="actions small">
          {i.mapsLink && <a href={i.mapsLink} target="_blank" rel="noreferrer">Mapa ↗</a>}
          {i.link && <a href={i.link} target="_blank" rel="noreferrer">Strona ↗</a>}
        </div>
      )}
    </div>
  )
}

const emptyItem = (date: string | null): PlanItemFields => ({
  date, time: null, title: '', description: '', kind: 'sightseeing', durationMinutes: null,
  placeName: '', address: '', latitude: null, longitude: null, link: null,
})

function ItemForm(props: Props & { item?: PlanItem; date?: string | null; onClose: () => void }) {
  const { trip, item } = props
  const [f, setF] = useState<PlanItemFields>(() => item ? { ...item } : emptyItem(props.date ?? null))
  const set = (patch: Partial<PlanItemFields>) => setF(x => ({ ...x, ...patch }))
  const [query, setQuery] = useState('')
  const [results, setResults] = useState<Place[] | null>(null)
  const [asCost, setAsCost] = useState(false)
  const [costAmount, setCostAmount] = useState('')
  const [perPerson, setPerPerson] = useState(true)
  const [currency, setCurrency] = useState('PLN')
  const s = useSubmit()
  const del = useSubmit()
  const search = useSubmit()
  const pinned = f.latitude !== null

  const choose = (p: Place) => {
    set({ placeName: p.name, address: [p.address, p.city].filter(Boolean).join(', ').replace(/^(.*), (.*), \2$/, '$1, $2'),
      latitude: p.latitude, longitude: p.longitude, title: f.title || p.name })
    setResults(null)
  }

  return (
    <form className="card form" onSubmit={e => {
      e.preventDefault()
      s.run(async () => {
        const amount = asCost ? readAmount('costAmount', costAmount, true)! : null
        let d = await api.savePlanItem(trip.id, item?.id, { ...f, link: f.link?.trim() || null })
        if (amount !== null) {
          const category = props.categories.find(c => c.name === costCategoryFor[f.kind]) ?? props.categories.find(c => c.name === 'Inne')
          d = await api.saveCost(trip.id, undefined, { categoryId: category!.id, name: f.title.trim(), amount, currency, perPerson, dueDate: null, autoPay: false })
        }
        props.onTrip(d)
        props.onClose()
      })
    }}>
      <h2>{item ? 'Punkt planu' : f.date ? `Nowy punkt · ${dayLabel(f.date)}` : 'Nowy pomysł'}</h2>
      <Field label="Nazwa" error={s.field('title')}>
        <input value={f.title} onChange={e => set({ title: e.target.value })} placeholder="np. Twierdza Hohensalzburg" required autoFocus={!item} />
      </Field>
      <Field label="Rodzaj" error={s.field('kind')}>
        <select value={f.kind} onChange={e => set({ kind: e.target.value as PlanItemKind })}>
          {kinds.map(([k, name, icon]) => <option key={k} value={k}>{icon} {name}</option>)}
        </select>
      </Field>
      <Field label="Dzień" error={s.field('date')}>
        <select value={f.date ?? ''} onChange={e => set({ date: dateValue(e.target.value) })}>
          <option value="">Do zaplanowania (bez dnia)</option>
          {trip.days.map((d, n) => <option key={d} value={d}>{dayOption(d, n)}</option>)}
        </select>
      </Field>
      <div className="grid2">
        <Field label="Godzina" error={s.field('time')} hint="opcjonalnie">
          <input type="time" value={timeText(f.time)} onChange={e => set({ time: timeValue(e.target.value) })} />
        </Field>
        <Field label="Czas trwania" error={s.field('durationMinutes')}>
          <select value={f.durationMinutes ?? ''} onChange={e => set({ durationMinutes: e.target.value ? Number(e.target.value) : null })}>
            {durations.map(([m, t]) => <option key={t} value={m ?? ''}>{t}</option>)}
            {f.durationMinutes !== null && !durations.some(d => d[0] === f.durationMinutes) &&
              <option value={f.durationMinutes}>{durationText(f.durationMinutes)}</option>}
          </select>
        </Field>
      </div>

      <div className="inline-add">
        <Field label="Miejsce – szukaj" error={search.field('query')} hint="nazwa lub adres; ustawi dokładną pinezkę">
          <input value={query} onChange={e => setQuery(e.target.value)} placeholder="np. Hohensalzburg, Salzburg"
            onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); (e.currentTarget.form?.querySelector('[data-search]') as HTMLButtonElement)?.click() } }} />
        </Field>
        <button type="button" data-search disabled={search.busy || !query.trim()}
          onClick={() => search.run(async () => setResults(await api.searchPlaces(query)))}>
          {search.busy ? 'Szukam…' : 'Szukaj'}
        </button>
        {!search.field('query') && <FormError error={search.error} />}
        {results?.length === 0 && <p className="muted small">Nic nie znaleziono – zmień zapytanie albo wpisz adres ręcznie.</p>}
        {results && results.length > 0 && (
          <ul className="list">
            {results.map((p, n) => (
              <li key={n} className="card place">
                <button type="button" className="item plain" onClick={() => choose(p)}>
                  {p.name && <strong className="block">{p.name}</strong>}
                  <span className="small">{[p.address, p.city].filter(Boolean).join(', ')}</span>
                </button>
                <div className="actions">
                  <a className="small" href={p.mapsLink} target="_blank" rel="noreferrer">Sprawdź na mapie ↗</a>
                  <span className="grow" />
                  <button type="button" className="small-button" onClick={() => choose(p)}>Wybierz</button>
                </div>
              </li>
            ))}
          </ul>
        )}
        <Field label="Nazwa miejsca" error={s.field('placeName')}>
          <input value={f.placeName} onChange={e => set({ placeName: e.target.value })} />
        </Field>
        <Field label="Adres" error={s.field('address')}>
          <input value={f.address} onChange={e => set({ address: e.target.value, latitude: null, longitude: null })} />
        </Field>
        {pinned
          ? <p className="small"><span className="positive">Pinezka ustawiona ✓</span>{' '}
              <button type="button" className="link-button" onClick={() => set({ latitude: null, longitude: null })}>usuń</button></p>
          : <FormError error={s.field('latitude') ? s.error : null} />}
      </div>

      <Field label="Opis" error={s.field('description')}>
        <textarea rows={3} value={f.description} onChange={e => set({ description: e.target.value })}
          placeholder="np. bilety online, wejście od strony kolejki" />
      </Field>
      <Field label="Link (strona, bilety)" error={s.field('link')}>
        <input type="url" inputMode="url" value={f.link ?? ''} onChange={e => set({ link: e.target.value })} placeholder="https://" />
      </Field>

      {!item && (
        <label className="check">
          <input type="checkbox" checked={asCost} onChange={e => setAsCost(e.target.checked)} />
          Dodaj też jako koszt ({costCategoryFor[f.kind]})
        </label>
      )}
      {asCost && (
        <div className="inline-add">
          <Field label="Kwota" error={s.field('costAmount') ?? s.field('amount')}>
            <input {...amountProps} value={costAmount} onChange={e => setCostAmount(e.target.value)} />
          </Field>
          <CurrencySelect trip={trip} value={currency} onChange={setCurrency} error={s.field('currency')} />
          <Segmented label="Liczona" value={perPerson} options={[[true, 'za osobę'], [false, 'za grupę']]} onChange={setPerPerson} />
        </div>
      )}

      <FormError error={s.error} />
      <div className="actions">
        {item && (
          <button type="button" className="danger" disabled={del.busy}
            onClick={() => confirm(`Usunąć „${item.title}” z planu?`) &&
              del.run(async () => { props.onTrip(await api.deletePlanItem(trip.id, item.id)); props.onClose() })}>
            Usuń
          </button>
        )}
        <span className="grow" />
        <button type="button" onClick={props.onClose}>Anuluj</button>
        <button className="primary" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Zapisz'}</button>
      </div>
      <FormError error={del.error} />
    </form>
  )
}
