import { lazy, Suspense, useState } from 'react'
import { CheckInChecklist } from './CheckIns'
import { api, ApiError } from './api'
import { WeatherCard } from './Weather'
import { amountText, copyText, dateValue, formatDate, money, timeText, timeValue } from './format'
import { ClaudePlan } from './ClaudePlan'
import { ClaudeImport } from './ClaudeImport'
import { ALL, Days, IDEAS } from './Days'
import type { Booking, Category, Flight, FlightFields, Hotel, HotelFields, Place, RoomFields, TripDetails } from './types'
import { amountProps, Field, FormError, readAmount, Segmented, useSubmit } from './ui'
import { CurrencySelect } from './Currency'
import { uuid } from './offline/uuid'

type Props = { trip: TripDetails; onTrip: (t: TripDetails) => void }

type Section = 'days' | 'map'
// Leaflet ładowany dopiero przy otwarciu mapy (mniejszy start aplikacji).
const MapView = lazy(() => import('./MapView'))
const sectionKey = 'wyjazdy.planSection'

/** Zakładka „Plan”: dni wyjazdu oraz loty i noclegi (z kopiowaniem na WhatsAppa). */
export function Plan({ trip, categories, onTrip }: Props & { categories: Category[] }) {
  const [section, setSectionState] = useState<Section>(() => (sessionStorage.getItem(sectionKey) === 'map' ? 'map' : 'days'))
  const setSection = (s: Section) => { setSectionState(s); sessionStorage.setItem(sectionKey, s) }
  const [claude, setClaude] = useState(false)
  // Wybrany dzień (albo cały wyjazd / pomysły) – wspólny dla planu dni i mapy, pamiętany dla wyjazdu.
  const viewKey = `wyjazdy.planDay.${trip.id}`
  const [viewState, setViewState] = useState(() => sessionStorage.getItem(viewKey) ?? ALL)
  const view = viewState === ALL || viewState === IDEAS || trip.days.includes(viewState) ? viewState : ALL
  const setView = (v: string) => { setViewState(v); sessionStorage.setItem(viewKey, v) }
  return (
    <>
      <div className="plan-switch">
        <Segmented label="Pokaż" value={section} onChange={setSection}
          options={[['days', 'Plan dni'], ['map', 'Mapa']]} />
      </div>
      <div className="share-row">
        <ShareCard trip={trip} />
        <a className="button wide" href={`#/trip/${trip.id}/print`}>🖨️ Plan do druku / PDF</a>
        <a className="button wide" href={api.tripCalendarUrl(trip.id)} download>📅 Do kalendarza (loty, noclegi, plan, płatności)</a>
        {claude
          ? <ClaudePlan trip={trip} onTrip={onTrip} onShowMap={() => setSection('map')} onClose={() => setClaude(false)} />
          : <button className="wide" onClick={() => setClaude(true)}>🤖 Plan od Claude (prompt i import)</button>}
      </div>
      {section === 'days' && <WeatherCard tripId={trip.id} />}
      {section === 'days' && <Days trip={trip} categories={categories} onTrip={onTrip} view={view} onView={setView} />}
      {section === 'map' && <Suspense fallback={<p className="muted small">Wczytywanie mapy…</p>}><MapView trip={trip} day={view} onDay={setView} /></Suspense>}
    </>
  )
}

/** Zakładka „Loty i noclegi”. */
export function Travel({ trip, onTrip }: Props) {
  const [editingFlight, setEditingFlight] = useState<string | null>(null) // id albo 'new'
  const [editingHotel, setEditingHotel] = useState<string | null>(null)
  const [importing, setImporting] = useState(false)

  return (
    <section>
      {importing
        ? <ClaudeImport trip={trip} onTrip={onTrip} onClose={() => setImporting(false)} />
        : <button className="wide" onClick={() => setImporting(true)}>🤖 Import z Claude (loty, noclegi, uczestnicy, koszty)</button>}

      <CheckInChecklist trip={trip} onTrip={onTrip} />

      <InsuranceCard trip={trip} onTrip={onTrip} />

      <h3>Loty</h3>
      {trip.organized && trip.flights.length > 0 && <AssignAll trip={trip} onTrip={onTrip} />}
      <ul className="list">
        {trip.flights.map(f => (
          <li key={f.id}>
            {editingFlight === f.id
              ? <FlightForm trip={trip} flight={f} onTrip={onTrip} onClose={() => setEditingFlight(null)} />
              : <FlightItem flight={f} organized={trip.organized} onEdit={() => setEditingFlight(f.id)} />}
          </li>
        ))}
      </ul>
      {editingFlight === 'new'
        ? <FlightForm trip={trip} onTrip={onTrip} onClose={() => setEditingFlight(null)} />
        : <button className="wide" onClick={() => setEditingFlight('new')}>+ Dodaj lot</button>}

      <BookingsSection trip={trip} onTrip={onTrip} />

      <h3>Noclegi</h3>
      <ul className="list">
        {trip.hotels.map(h => (
          <li key={h.id}>
            {editingHotel === h.id
              ? <HotelForm trip={trip} hotel={h} onTrip={onTrip} onClose={() => setEditingHotel(null)} />
              : <HotelItem hotel={h} onEdit={() => setEditingHotel(h.id)} />}
          </li>
        ))}
      </ul>
      {editingHotel === 'new'
        ? <HotelForm trip={trip} onTrip={onTrip} onClose={() => setEditingHotel(null)} />
        : <button className="wide" onClick={() => setEditingHotel('new')}>+ Dodaj hotel</button>}
    </section>
  )
}

/** Rezerwacje lotów: numer + osoby + loty. Numery widzi tylko organizator (nie idą na WhatsAppa). */
function BookingsSection({ trip, onTrip }: Props) {
  const [editing, setEditing] = useState<string | null>(null)
  const bookings = trip.bookings ?? []
  const flightName = (id: string) => trip.flights.find(f => f.id === id)?.number ?? '?'
  if (trip.flights.length === 0 && bookings.length === 0) return null
  return (
    <>
      <h3>Rezerwacje</h3>
      {bookings.length === 0 && editing !== 'new' && (
        <p className="muted small">Numer rezerwacji (np. XNDQFY) z osobami, których dotyczy – przyda się do odprawy.</p>
      )}
      <ul className="list">
        {bookings.map(b => (
          <li key={b.id}>
            {editing === b.id
              ? <BookingForm trip={trip} booking={b} onTrip={onTrip} onClose={() => setEditing(null)} />
              : (
                <div className="card"><button className="item plain" onClick={() => setEditing(b.id)} aria-label={`Edytuj rezerwację ${b.code}`}>
                  <strong className="mono">{b.code}</strong>
                  {b.pending && <span className="pending-tag"> czeka na wysłanie</span>}
                  <span className="block small">{b.people.length > 0 ? b.people.join(', ') : <span className="muted">bez przypisanych osób</span>}</span>
                  <span className="block small muted">
                    ✈ {b.flightIds.length === 0 ? 'wszystkie loty' : b.flightIds.map(flightName).join(', ')}{b.note && ` · ${b.note}`}
                  </span>
                </button></div>
              )}
          </li>
        ))}
      </ul>
      {editing === 'new'
        ? <BookingForm trip={trip} onTrip={onTrip} onClose={() => setEditing(null)} />
        : <button className="wide" onClick={() => setEditing('new')}>+ Dodaj rezerwację</button>}
    </>
  )
}

function BookingForm({ trip, booking, onTrip, onClose }: Props & { booking?: Booking; onClose: () => void }) {
  const [code, setCode] = useState(booking?.code ?? '')
  const [note, setNote] = useState(booking?.note ?? '')
  const [people, setPeople] = useState<string[]>(booking?.participantIds ?? [])
  const [flights, setFlights] = useState<string[]>(booking?.flightIds ?? [])
  const s = useSubmit()
  const del = useSubmit()
  const toggle = (list: string[], set: (v: string[]) => void, id: string) => set(list.includes(id) ? list.filter(x => x !== id) : [...list, id])

  return (
    <form className="card form" onSubmit={e => {
      e.preventDefault()
      s.run(async () => {
        onTrip(await api.saveBooking(trip.id, booking?.id, { code, note, participantIds: people, flightIds: flights }))
        onClose()
      })
    }}>
      <h2>{booking ? 'Edycja rezerwacji' : 'Nowa rezerwacja'}</h2>
      <Field label="Numer rezerwacji" error={s.field('code')}>
        <input className="mono" value={code} onChange={e => setCode(e.target.value)} placeholder="XNDQFY" maxLength={24}
          autoCapitalize="characters" autoComplete="off" required autoFocus />
      </Field>
      {trip.participants.length > 0 && (
        <fieldset className="field">
          <legend className="label">Osoby w rezerwacji</legend>
          {trip.participants.map(p => (
            <label key={p.id} className="check">
              <input type="checkbox" checked={people.includes(p.id)} onChange={() => toggle(people, setPeople, p.id)} />
              {p.fullName}
            </label>
          ))}
          {s.field('participantIds') && <span className="field-error">{s.field('participantIds')}</span>}
        </fieldset>
      )}
      {trip.flights.length > 0 && (
        <fieldset className="field">
          <legend className="label">Loty <span className="muted small">(nic nie zaznaczone = wszystkie)</span></legend>
          {trip.flights.map(f => (
            <label key={f.id} className="check">
              <input type="checkbox" checked={flights.includes(f.id)} onChange={() => toggle(flights, setFlights, f.id)} />
              {f.number} · {f.routeText} <span className="muted small">{f.timeText}</span>
            </label>
          ))}
        </fieldset>
      )}
      <Field label="Notatka (opcjonalnie)" error={s.field('note')}>
        <input value={note} onChange={e => setNote(e.target.value)} placeholder="np. bagaż 20 kg" maxLength={200} />
      </Field>
      <FormError error={s.error ?? del.error} />
      <div className="actions">
        {booking && (
          <button type="button" className="danger" disabled={del.busy}
            onClick={() => confirm(`Usunąć rezerwację ${booking.code}?`) && del.run(async () => { onTrip(await api.deleteBooking(trip.id, booking.id)); onClose() })}>
            Usuń
          </button>
        )}
        <span className="grow" />
        <button type="button" onClick={onClose}>Anuluj</button>
        <button className="primary" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Zapisz'}</button>
      </div>
    </form>
  )
}

/** Ubezpieczenie grupowe: ubezpieczyciel, numer polisy, telefon alarmowy (trafia też na WhatsAppa i do wydruku). */
function InsuranceCard({ trip, onTrip }: Props) {
  const ins = trip.insurance ?? { company: '', policy: '', phone: '' }
  const [open, setOpen] = useState(false)
  const [f, setF] = useState(ins)
  const s = useSubmit()
  const empty = !ins.company && !ins.policy && !ins.phone

  if (!open)
    return (
      <button className="card insurance" onClick={() => { setF(ins); setOpen(true) }} aria-label="Edytuj ubezpieczenie">
        <span className="muted small block">🛡️ Ubezpieczenie</span>
        {empty ? <span className="muted">Dodaj polisę grupową (ubezpieczyciel, numer, telefon alarmowy)</span> : (
          <>
            <strong>{ins.company || 'Polisa'}</strong>{ins.policy && <span> · nr <span className="mono">{ins.policy}</span></span>}
            {ins.phone && <span className="block small">Telefon alarmowy: <a href={`tel:${ins.phone.replace(/\s/g, '')}`} onClick={e => e.stopPropagation()}>{ins.phone}</a></span>}
          </>
        )}
      </button>
    )

  return (
    <form className="card form" onSubmit={e => {
      e.preventDefault()
      s.run(async () => { onTrip(await api.setInsurance(trip.id, f)); setOpen(false) })
    }}>
      <h2>Ubezpieczenie grupowe</h2>
      <Field label="Ubezpieczyciel" error={s.field('company')}>
        <input value={f.company} onChange={e => setF({ ...f, company: e.target.value })} placeholder="np. Warta" maxLength={100} />
      </Field>
      <div className="grid2">
        <Field label="Numer polisy" error={s.field('policy')}>
          <input value={f.policy} onChange={e => setF({ ...f, policy: e.target.value })} maxLength={50} />
        </Field>
        <Field label="Telefon alarmowy" error={s.field('phone')}>
          <input type="tel" value={f.phone} onChange={e => setF({ ...f, phone: e.target.value })} placeholder="+48 …" maxLength={30} />
        </Field>
      </div>
      <p className="hint">Własną polisę uczestnika wpiszesz w jego szczegółach (zakładka Uczestnicy).</p>
      <FormError error={s.error} />
      <div className="actions">
        <button type="button" onClick={() => setOpen(false)}>Anuluj</button>
        <span className="grow" />
        <button className="primary" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Zapisz'}</button>
      </div>
    </form>
  )
}

// --- Kopiowanie na WhatsAppa ---

type Scope = 'all' | 'day' | 'travel'

function ShareCard({ trip }: { trip: TripDetails }) {
  const [open, setOpen] = useState(false)
  const [scope, setScope] = useState<Scope>('all')
  const [day, setDay] = useState(trip.days[0] ?? '')
  const [links, setLinks] = useState(false)
  const [text, setText] = useState<string | null>(null)
  const [cached, setCached] = useState(false)
  const [copied, setCopied] = useState(false)
  const s = useSubmit()

  if (!open)
    return <button className="wide share-open" onClick={() => setOpen(true)}>💬 Kopiuj plan na WhatsAppa</button>

  if (text === null)
    return (
      <div className="card form">
        <h2>Plan na WhatsAppa</h2>
        <Segmented label="Co wysłać" value={scope} onChange={setScope}
          options={[['all', 'Cały wyjazd'], ['day', 'Jeden dzień'], ['travel', 'Loty i noclegi']]} />
        {scope === 'day' && (
          <Field label="Dzień">
            <select value={day} onChange={e => setDay(e.target.value)}>
              {trip.days.map((d, n) => <option key={d} value={d}>Dzień {n + 1} · {formatDate(d)}</option>)}
            </select>
          </Field>
        )}
        {scope !== 'travel' && (
          <label className="check">
            <input type="checkbox" checked={links} onChange={e => setLinks(e.target.checked)} />
            Link do mapy przy każdym punkcie (dłuższa wiadomość)
          </label>
        )}
        <p className="hint">
          {scope === 'travel' ? `Loty z lecącymi, noclegi${trip.organized ? ' i cena od osoby' : ''}.`
            : scope === 'day' ? 'Loty i punkty tego dnia z godzinami oraz trasą w Mapach Google.'
            : 'Loty, noclegi, plan dzień po dniu z trasami i pomysły.'} Bez kosztów, zysku i wpłat.
        </p>
        <FormError error={s.error} />
        <div className="actions">
          <button onClick={() => setOpen(false)}>Anuluj</button>
          <span className="grow" />
          <button className="primary" disabled={s.busy || (scope === 'day' && !day)}
            onClick={() => s.run(async () => {
              const m = await api.message(trip.id, { scope, day, links })
              setText(m.text); setCached(m.cached); setCopied(false)
            })}>
            {s.busy ? 'Przygotowuję…' : 'Pokaż wiadomość'}
          </button>
        </div>
      </div>
    )

  return (
    <div className="card">
      <h2>Plan do wysłania</h2>
      {(cached || !!trip.pendingChanges) && (
        <p className="pending-note">
          {cached ? 'Bez internetu – to ostatnio pobrana wersja planu.' : ''}
          {trip.pendingChanges ? ` Nie zawiera zmian czekających na wysłanie (${trip.pendingChanges}).` : ''}
        </p>
      )}
      <pre className="message">{text}</pre>
      <div className="actions">
        <button className="primary" onClick={() => s.run(async () => {
          try { await copyText(text); setCopied(true) }
          catch { throw new ApiError('Nie udało się skopiować. Zaznacz tekst palcem i skopiuj ręcznie.') }
        })}>{copied ? 'Skopiowano ✓' : 'Kopiuj'}</button>
        <a className="button" href={`https://wa.me/?text=${encodeURIComponent(text)}`} target="_blank" rel="noreferrer">Otwórz WhatsApp</a>
        <span className="grow" />
        <button onClick={() => setText(null)}>Wstecz</button>
        <button onClick={() => { setText(null); setOpen(false) }}>Zamknij</button>
      </div>
      <FormError error={s.error} />
    </div>
  )
}

// --- Loty ---

function FlightItem({ flight: f, organized, onEdit }: { flight: Flight; organized: boolean; onEdit: () => void }) {
  return (
    <div className="card">
      <button className="item plain" onClick={onEdit} aria-label={`Edytuj lot ${f.number}`}>
        <span className="muted small block">{f.timeText}</span>
        <strong>{f.number}</strong>{f.airline && <span className="muted"> · {f.airline}</span>}
        {f.pending && <span className="pending-tag"> czeka na wysłanie</span>}
        <span className="block">{f.routeText}</span>
        {f.airport.map(a => (
          <span key={a.text} className={`block small airport-note${a.isConnection ? ' connection' : ''}`}>
            {a.isConnection ? '🔁' : '⏰'} {a.text}{a.names.length > 0 && <span className="muted"> ({a.names.join(', ')})</span>}
          </span>
        ))}
        {(f.bookings ?? []).length > 0 && (
          <span className="block small muted">🎫 {f.bookings.map(b => `${b.code}${b.people ? ` (${b.people} os.)` : ''}`).join(', ')}</span>
        )}
        {(f.withoutBooking ?? []).length > 0 && <span className="block small warn">Bez rezerwacji: {f.withoutBooking.join(', ')}</span>}
        {organized && (
          <span className="small block">
            {f.passengers.length > 0 ? <>Lecą: {f.passengers.join(', ')}</> : <span className="muted">Nikt nie jest przypięty</span>}
          </span>
        )}
      </button>
      {f.link && <a className="small" href={f.link} target="_blank" rel="noreferrer">Śledź lot (Flightradar24) ↗</a>}
    </div>
  )
}

const emptyFlight: FlightFields = {
  number: '', airline: '', fromCode: '', fromCity: '', toCode: '', toCity: '',
  departureDate: '', departureTime: null, arrivalDate: null, arrivalTime: null,
}

function FlightForm({ trip, flight, onTrip, onClose }: Props & { flight?: Flight; onClose: () => void }) {
  const [f, setF] = useState<FlightFields>(flight ?? emptyFlight)
  const [options, setOptions] = useState<FlightFields[]>([])
  const [found, setFound] = useState(false)
  const s = useSubmit()
  const lookup = useSubmit()
  const set = (patch: Partial<FlightFields>) => setF(x => ({ ...x, ...patch }))

  const choose = (o: FlightFields) => { setF(o); setOptions([]); setFound(true) }

  return (
    <form className="card form" onSubmit={e => {
      e.preventDefault()
      s.run(async () => { onTrip(await api.saveFlight(trip.id, flight?.id, f)); onClose() })
    }}>
      <h2>{flight ? 'Edycja lotu' : 'Nowy lot'}</h2>
      <div className="grid2">
        <Field label="Numer lotu" error={s.field('number') ?? lookup.field('number')}>
          <input value={f.number} onChange={e => set({ number: e.target.value })} placeholder="np. LO 351"
            autoCapitalize="characters" autoComplete="off" autoFocus={!flight} required />
        </Field>
        <Field label="Data wylotu" error={s.field('departureDate') ?? lookup.field('date')}>
          <input type="date" value={f.departureDate} onChange={e => set({ departureDate: e.target.value })} required />
        </Field>
      </div>
      <button type="button" className="wide" disabled={lookup.busy}
        onClick={() => lookup.run(async () => {
          setFound(false)
          const list = await api.lookupFlight(f.number, dateValue(f.departureDate))
          if (list.length === 1) choose(list[0])
          else setOptions(list)
        })}>
        {lookup.busy ? 'Pobieram…' : 'Pobierz dane lotu'}
      </button>
      <FormError error={lookup.error} />
      {found && <p className="positive small" role="status">Pobrano dane lotu – sprawdź i zapisz.</p>}
      {options.length > 1 && (
        <div className="choices">
          <p className="small">Ten numer ma kilka odcinków – wybierz właściwy:</p>
          {options.map((o, i) => (
            <button type="button" key={i} className="item card" onClick={() => choose(o)}>
              {o.fromCity || o.fromCode} → {o.toCity || o.toCode} · {timeText(o.departureTime)}
            </button>
          ))}
        </div>
      )}

      <Field label="Linia lotnicza" error={s.field('airline')}>
        <input value={f.airline} onChange={e => set({ airline: e.target.value })} />
      </Field>
      <div className="grid-route">
        <Field label="Skąd – miasto" error={s.field('fromCity')}>
          <input value={f.fromCity} onChange={e => set({ fromCity: e.target.value })} />
        </Field>
        <Field label="Kod" error={s.field('fromCode')}>
          <input value={f.fromCode} onChange={e => set({ fromCode: e.target.value })} placeholder="WAW" maxLength={4} autoCapitalize="characters" />
        </Field>
        <Field label="Dokąd – miasto" error={s.field('toCity')}>
          <input value={f.toCity} onChange={e => set({ toCity: e.target.value })} />
        </Field>
        <Field label="Kod" error={s.field('toCode')}>
          <input value={f.toCode} onChange={e => set({ toCode: e.target.value })} placeholder="SZG" maxLength={4} autoCapitalize="characters" />
        </Field>
      </div>
      <div className="grid2">
        <Field label="Godzina wylotu" error={s.field('departureTime')}>
          <input type="time" value={timeText(f.departureTime)} onChange={e => set({ departureTime: timeValue(e.target.value) })} />
        </Field>
        <Field label="Godzina przylotu" error={s.field('arrivalTime')}>
          <input type="time" value={timeText(f.arrivalTime)} onChange={e => set({ arrivalTime: timeValue(e.target.value) })} />
        </Field>
      </div>
      <Field label="Data przylotu (jeśli inna)" error={s.field('arrivalDate')}>
        <input type="date" value={f.arrivalDate ?? ''} onChange={e => set({ arrivalDate: dateValue(e.target.value) })} />
      </Field>

      <FormError error={s.error} />
      <div className="actions">
        {flight && (
          <button type="button" className="danger" disabled={s.busy}
            onClick={() => confirm(`Usunąć lot ${flight.number}?${flight.passengers.length ? ' Uczestnicy zostaną od niego odpięci.' : ''}`) &&
              s.run(async () => { onTrip(await api.deleteFlight(trip.id, flight.id)); onClose() })}>
            Usuń
          </button>
        )}
        <span className="grow" />
        <button type="button" onClick={onClose}>Anuluj</button>
        <button className="primary" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Zapisz'}</button>
      </div>
    </form>
  )
}

/** „Wszyscy lecą tymi lotami” – przypina każdego uczestnika do każdego lotu (wyjątki odznacza się przy uczestniku). */
function AssignAll({ trip, onTrip }: Props) {
  const s = useSubmit()
  const all = trip.participants.length > 0 && trip.participants.every(p => trip.flights.every(f => p.flightIds.includes(f.id)))
  return (
    <div className="assign-all">
      <p className="muted small">Uczestników przypinasz do lotów w zakładce Uczestnicy (szczegóły osoby → Edytuj).</p>
      {trip.participants.length > 0 && !all && (
        <button type="button" className="small-button" disabled={s.busy}
          onClick={() => confirm(`Przypiąć wszystkich uczestników (${trip.participants.length}) do wszystkich lotów (${trip.flights.length})? Wyjątki odznaczysz potem przy osobie.`) &&
            s.run(async () => onTrip(await api.assignAllFlights(trip.id)))}>
          ✈️ Wszyscy lecą tymi lotami
        </button>
      )}
      <FormError error={s.error} />
    </div>
  )
}

// --- Hotele ---

function HotelItem({ hotel: h, onEdit }: { hotel: Hotel; onEdit: () => void }) {
  const dates = h.checkIn || h.checkOut
    ? [h.checkIn && formatDate(h.checkIn), h.checkOut && formatDate(h.checkOut)].filter(Boolean).join(' – ')
    : ''
  return (
    <div className="card">
      <button className="item plain" onClick={onEdit} aria-label={`Edytuj hotel ${h.name}`}>
        <strong className="block">{h.name}</strong>
        {h.pending && <span className="pending-tag block">czeka na wysłanie</span>}
        {dates && <span className="muted small block">{dates}</span>}
        {h.fullAddress && <span className="small block">{h.fullAddress}</span>}
        {h.total !== null && h.total !== undefined && (
          <span className="small block">💰 {money(h.total, h.currency)}{h.rooms.length > 0 && ' (suma pokoi)'} · w kosztach</span>
        )}
        {h.rooms.map(r => (
          <span key={r.id} className="small block">
            🛏 <strong>{r.name}</strong> ({r.beds}-os.{r.description && `, ${r.description}`}): {r.people.length > 0 ? r.people.join(', ') : <span className="muted">wolny</span>}
          </span>
        ))}
        {(h.roomIssues ?? []).map(x => <span key={x} className="small block warn">⚠️ {x}</span>)}
        {(h.withoutRoom ?? []).length > 0 && <span className="muted small block">Bez pokoju: {h.withoutRoom.join(', ')}</span>}
      </button>
      {h.mapsLink && (
        <a className="small" href={h.mapsLink} target="_blank" rel="noreferrer">
          {h.latitude !== null || h.mapsUrl ? 'Pinezka w Mapach ↗' : 'Szukaj w Mapach ↗'}
        </a>
      )}
    </div>
  )
}

const emptyHotel: HotelFields = {
  name: '', address: '', city: '', checkIn: null, checkOut: null, latitude: null, longitude: null, mapsUrl: null,
  price: null, currency: 'PLN', rooms: [],
}

type RoomRow = Omit<RoomFields, 'price'> & { price: string }
const toRow = (r: RoomFields): RoomRow => ({ ...r, price: amountText(r.price) })

function HotelForm({ trip, hotel, onTrip, onClose }: Props & { hotel?: Hotel; onClose: () => void }) {
  const [h, setH] = useState<HotelFields>(hotel ? { ...hotel, rooms: [] } : emptyHotel)
  const [price, setPrice] = useState(amountText(hotel?.price))
  const [rooms, setRooms] = useState<RoomRow[]>((hotel?.rooms ?? []).map(toRow))
  const [withRooms, setWithRooms] = useState(rooms.length > 0)
  const setRoom = (i: number, patch: Partial<RoomRow>) => setRooms(rs => rs.map((r, j) => (j === i ? { ...r, ...patch } : r)))
  const addRoom = () => setRooms(rs => [...rs, { id: uuid(), name: `Pokój ${rs.length + 1}`, beds: 2, description: '', price: '', participantIds: [] }])
  const toggleRooms = (on: boolean) => {
    if (!on && rooms.length > 0 && !confirm('Usunąć wszystkie pokoje? Cenę wpiszesz wtedy ręcznie.')) return
    setWithRooms(on)
    if (on && rooms.length === 0) addRoom()
    if (!on) setRooms([])
  }
  const input = (): HotelFields => ({
    ...h,
    price: withRooms ? null : readAmount('price', price, false),
    rooms: withRooms ? rooms.map(r => ({ ...r, price: readAmount('rooms', r.price, false) })) : [],
  })
  const [query, setQuery] = useState('')
  const [results, setResults] = useState<Place[] | null>(null)
  const s = useSubmit()
  const search = useSubmit()
  const set = (patch: Partial<HotelFields>) => setH(x => ({ ...x, ...patch }))

  // Nazwę z wyszukiwarki bierzemy tylko, gdy jej nie wpisano (nazwa z Bookinga bywa dokładniejsza niż w OpenStreetMap).
  const choose = (p: Place) => {
    setH(x => ({ ...x, name: x.name.trim() || p.name, address: p.address, city: p.city, latitude: p.latitude, longitude: p.longitude }))
    setResults(null)
  }
  const pinned = h.latitude !== null && h.longitude !== null

  return (
    <form className="card form" onSubmit={e => {
      e.preventDefault()
      s.run(async () => { onTrip(await api.saveHotel(trip.id, hotel?.id, input())); onClose() })
    }}>
      <h2>{hotel ? 'Edycja hotelu' : 'Nowy hotel'}</h2>

      <div className="inline-add">
        <Field label="Szukaj adresu" error={search.field('query')} hint="wklej nazwę i adres, np. z Bookinga – ustawi dokładną pinezkę">
          <input value={query} onChange={e => setQuery(e.target.value)} placeholder="Hotel Alpenhof, Zell am See"
            onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); (e.currentTarget.form?.querySelector('[data-search]') as HTMLButtonElement)?.click() } }} />
        </Field>
        <button type="button" data-search disabled={search.busy || !query.trim()}
          onClick={() => search.run(async () => setResults(await api.searchPlaces(query)))}>
          {search.busy ? 'Szukam…' : 'Szukaj'}
        </button>
        {!search.field('query') && <FormError error={search.error} />}
        {results?.length === 0 && <p className="muted small">Nic nie znaleziono – zmień zapytanie albo wpisz dane ręcznie.</p>}
        {results && results.length > 0 && (
          <>
            <ul className="list">
              {results.map((p, i) => (
                <li key={i} className="card place">
                  <button type="button" className="item plain" onClick={() => choose(p)}>
                    {p.name && <strong className="block">{p.name}</strong>}
                    <span className="small">{p.address}</span>
                  </button>
                  <div className="actions">
                    <a className="small" href={p.mapsLink} target="_blank" rel="noreferrer">Sprawdź na mapie ↗</a>
                    <span className="grow" />
                    <button type="button" className="small-button" onClick={() => choose(p)}>Wybierz</button>
                  </div>
                </li>
              ))}
            </ul>
            <p className="hint">Wyniki: © OpenStreetMap, Geoapify</p>
          </>
        )}
      </div>

      {pinned && (
        <p className="small">
          <span className="positive">Pinezka ustawiona ✓</span>{' '}
          <button type="button" className="link-button" onClick={() => set({ latitude: null, longitude: null })}>usuń</button>
        </p>
      )}

      <Field label="Nazwa" error={s.field('name')}>
        <input value={h.name} onChange={e => set({ name: e.target.value })} required />
      </Field>
      <Field label="Adres" error={s.field('address')}>
        <input value={h.address} onChange={e => set({ address: e.target.value })} />
      </Field>
      <Field label="Miasto" error={s.field('city')}>
        <input value={h.city} onChange={e => set({ city: e.target.value })} />
      </Field>
      <div className="grid2">
        <Field label="Zameldowanie" error={s.field('checkIn')}>
          <input type="date" value={h.checkIn ?? ''} onChange={e => set({ checkIn: dateValue(e.target.value) })} />
        </Field>
        <Field label="Wymeldowanie" error={s.field('checkOut')}>
          <input type="date" value={h.checkOut ?? ''} onChange={e => set({ checkOut: dateValue(e.target.value) })} />
        </Field>
      </div>
      <fieldset className="field">
        <legend className="label">Cena hotelu</legend>
        <CurrencySelect trip={trip} value={h.currency} onChange={currency => set({ currency })} error={s.field('currency')} />
        <label className="check">
          <input type="checkbox" checked={withRooms} onChange={e => toggleRooms(e.target.checked)} />
          <span>Wpisz pokoje <span className="muted small block">cena hotelu = suma cen pokoi</span></span>
        </label>
        {!withRooms && (
          <Field label={`Cena całkowita (${h.currency})`} error={s.field('price')} hint="trafi do kosztów jako „Nocleg”; puste = bez kosztu">
            <input {...amountProps} value={price} onChange={e => setPrice(e.target.value)} />
          </Field>
        )}
        {withRooms && rooms.map((r, i) => (
          <div key={r.id} className="room-edit">
            <div className="room-head">
              <input value={r.name} onChange={e => setRoom(i, { name: e.target.value })} aria-label="Nazwa pokoju" maxLength={100} />
              <select value={r.beds} onChange={e => setRoom(i, { beds: Number(e.target.value) })} aria-label="Ile osób">
                {Array.from({ length: 12 }, (_, k) => k + 1).map(n => <option key={n} value={n}>{n}-os.</option>)}
              </select>
              <button type="button" className="icon danger" aria-label={`Usuń ${r.name}`} onClick={() => setRooms(rs => rs.filter((_, j) => j !== i))}>×</button>
            </div>
            <div className="grid2">
              <input value={r.description} onChange={e => setRoom(i, { description: e.target.value })} placeholder="Opis, np. łóżko małżeńskie" aria-label="Opis pokoju" maxLength={200} />
              <input {...amountProps} value={r.price} onChange={e => setRoom(i, { price: e.target.value })} placeholder={`Cena (${h.currency})`} aria-label="Cena pokoju" />
            </div>
            {trip.participants.length > 0 && (
              <div className="room-people">
                {trip.participants.map(p => (
                  <label key={p.id} className="chip-check">
                    <input type="checkbox" checked={r.participantIds.includes(p.id)}
                      onChange={() => setRoom(i, { participantIds: r.participantIds.includes(p.id) ? r.participantIds.filter(x => x !== p.id) : [...r.participantIds, p.id] })} />
                    {p.fullName}
                  </label>
                ))}
              </div>
            )}
          </div>
        ))}
        {withRooms && <button type="button" className="link-button small" onClick={addRoom}>+ Dodaj pokój</button>}
        {s.field('rooms') && <span className="field-error">{s.field('rooms')}</span>}
      </fieldset>

      {!pinned && (
        <Field label="Link do Map Google (opcjonalnie)" error={s.field('mapsUrl')} hint="puste = wyszukiwanie po nazwie i adresie">
          <input type="url" inputMode="url" value={h.mapsUrl ?? ''} onChange={e => set({ mapsUrl: e.target.value || null })} placeholder="https://maps.app.goo.gl/…" />
        </Field>
      )}

      <FormError error={s.error} />
      <div className="actions">
        {hotel && (
          <button type="button" className="danger" disabled={s.busy}
            onClick={() => confirm(`Usunąć hotel „${hotel.name}”?`) &&
              s.run(async () => { onTrip(await api.deleteHotel(trip.id, hotel.id)); onClose() })}>
            Usuń
          </button>
        )}
        <span className="grow" />
        <button type="button" onClick={onClose}>Anuluj</button>
        <button className="primary" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Zapisz'}</button>
      </div>
    </form>
  )
}
