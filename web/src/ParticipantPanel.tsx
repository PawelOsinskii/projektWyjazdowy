import { createContext, lazy, Suspense, useContext, useEffect, useState } from 'react'
import { api } from './api'
import { WeatherCard } from './Weather'
import { copyText, formatDate, money, timeText } from './format'
import { GuestTripCard, GuestTripPage } from './GuestView'
import { Scene } from './Scene'
import { ALL, DaySelect, dayLabel, dayOption, durationText, kinds } from './Days'
import type { GuestTripDetails, Panel, PanelFlight, PanelTrip, TripDetails } from './types'
import { FormError, useSubmit } from './ui'

const MapView = lazy(() => import('./MapView'))
const kindIcon = (k: string) => kinds.find(x => x[0] === k)?.[2] ?? '📌'
const docName = { idCard: 'Dowód osobisty', passport: 'Paszport' } as const

/** Kod linku i aktualizacja panelu po zmianie (odprawa, karta pokładowa). */
const PanelCtx = createContext<{ token: string; setPanel: (p: Panel) => void }>({ token: '', setPanel: () => {} })

/** Panel uczestnika (osobisty link): tylko do odczytu, bez kwot i danych wrażliwych – dane przygotowuje serwer. */
type Tab = 'flights' | 'hotels' | 'plan' | 'packing' | 'info'
const allTabs: [Tab, string][] = [['flights', '✈️ Loty'], ['hotels', '🏨 Nocleg'], ['plan', '🗓️ Plan'], ['packing', '🎒 Co zabrać'], ['info', 'ℹ️ Info']]

/** Panel uczestnika: strona główna z listą wyjazdów (#/u/{kod}) albo jeden wyjazd (#/u/{kod}/t/{id}). */
export function ParticipantPanel({ token, tripId, otherId }: { token: string; tripId?: string; otherId?: string }) {
  const [panel, setPanel] = useState<Panel | null>(null)
  const [offline, setOffline] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    document.title = 'Moje wyjazdy'
    api.panel(token).then(r => { setPanel(r.data); setOffline(r.offline) },
      e => setError(e instanceof Error ? e.message : 'Nie udało się wczytać.'))
  }, [token])

  if (error) return <main><p className="error card">{error}</p></main>
  if (!panel) return <main><p className="muted">Wczytywanie…</p></main>

  const home = `#/u/${token}`
  const all = [...(panel.nearest ? [panel.nearest] : []), ...panel.upcoming, ...panel.history]
  const trip = tripId ? all.find(t => t.id === tripId) : undefined
  return (
    <PanelCtx.Provider value={{ token, setPanel: p => { setPanel(p); setOffline(false) } }}>
      <main className="panel">
        {offline && <p className="small muted">Bez internetu – pokazuję ostatnio pobrane informacje.</p>}
        {otherId ? <OtherTrip token={token} tripId={otherId} panel={panel} home={home} />
          : trip ? <TripPage trip={trip} home={home} nearest={trip === panel.nearest} />
          : <Home panel={panel} token={token} offline={offline} home={home} />}
      </main>
    </PanelCtx.Provider>
  )
}

/** Strona główna: wyróżniony najbliższy wyjazd, kolejne, zwinięte przeszłe; dokumenty i kontakt. */
function Home({ panel, token, offline, home }: { panel: Panel; token: string; offline: boolean; home: string }) {
  const [showPast, setShowPast] = useState(false)
  const [writing, setWriting] = useState(false)
  const card = (t: PanelTrip) => (
    <li key={t.id}>
      <a className={'card item trip-card compact' + (t.period.status === 'past' ? ' past' : '')} href={`${home}/t/${t.id}`}>
        <div className="trip-banner">
          <Scene theme={t.theme} />
          {t.period.status === 'ongoing' ? <span className="banner-chip when now">● trwa</span>
            : t.daysUntil !== null ? <span className="banner-chip when">⏳ {countdown(t.daysUntil)}</span> : null}
        </div>
        <div className="trip-body">
          <strong className="trip-name">{t.name}</strong>
          <span className="small block muted">📅 {period(t) || 'daty wkrótce'}</span>
        </div>
      </a>
    </li>
  )
  return <>
    <header className="bar"><h1>Cześć, {panel.firstName}!</h1></header>
    <InstallHint />
    {panel.nearest ? <NearestCard trip={panel.nearest} href={`${home}/t/${panel.nearest.id}`} />
      : <p className="card">Nie masz teraz zaplanowanego wyjazdu.</p>}
    {panel.upcoming.length > 0 && <>
      <h2>Kolejne wyjazdy</h2>
      <ul className="list">{panel.upcoming.map(t => card(t))}</ul>
    </>}
    {panel.history.length > 0 && (
      <section className="past-trips">
        <button className="wide past-toggle" aria-expanded={showPast} onClick={() => setShowPast(!showPast)}>
          {showPast ? '▾' : '▸'} Wyjazdy przeszłe ({panel.history.length})
        </button>
        {showPast && <ul className="list">{panel.history.map(t => card(t))}</ul>}
      </section>
    )}
    {(panel.otherTrips ?? []).length > 0 && <>
      <h2>Inne wyjazdy</h2>
      <ul className="list">{panel.otherTrips.map(t => <GuestTripCard key={t.id} trip={t} organizer={panel.organizer} href={`${home}/o/${t.id}`} notSigned />)}</ul>
    </>}
    <Documents panel={panel} />
    {(panel.nearest || panel.upcoming.length > 0) && <CalendarCard token={token} />}
    {writing
      ? <Contact panel={panel} token={token} offline={offline} onClose={() => setWriting(false)} />
      : <button className="wide" onClick={() => setWriting(true)}>✉️ Napisz do organizatora{panel.organizer.name && ` (${panel.organizer.name})`}</button>}
  </>
}

/** Jeden wyjazd: karta z wylotem i „bądź na lotnisku”, zakładki, powrót na stronę główną. */
function TripPage({ trip, home, nearest }: { trip: PanelTrip; home: string; nearest: boolean }) {
  const ctx = useContext(PanelCtx)
  const [tab, setTab] = useState<Tab>((sessionStorage.getItem('wyjazdy.panel.tab') as Tab) || 'flights')
  const tabs = allTabs.filter(([k]) => k !== 'packing' || (trip.packing ?? []).length > 0)
  const current = tabs.some(([k]) => k === tab) ? tab : 'flights'
  useEffect(() => { document.title = trip.name }, [trip.name])
  return <>
    <a className="back" href={home}>‹ Moje wyjazdy</a>
    <NextUp trip={trip} nearest={nearest} />
    <MeetingAndNews trip={trip} />
    <MyTickets trip={trip} />
    <ToPayLine trip={trip} />
    <nav className="tabs" role="tablist">
      {tabs.map(([key, label]) => (
        <button key={key} role="tab" aria-selected={current === key}
          onClick={e => { setTab(key); sessionStorage.setItem('wyjazdy.panel.tab', key); e.currentTarget.scrollIntoView({ block: 'nearest', inline: 'center', behavior: 'smooth' }) }}>
          {label}
        </button>
      ))}
    </nav>
    {current === 'flights' && <FlightsSection trip={trip} />}
    {current === 'hotels' && <HotelsSection trip={trip} />}
    {current === 'plan' && <><WeatherCard tripId={trip.id} token={ctx.token} /><PlanSection trip={trip} /></>}
    {current === 'packing' && <PackingList trip={trip} />}
    {current === 'info' && <InfoSection trip={trip} />}
  </>
}

/** Własna dopłata: po „Budżet potwierdzony” kwota (i wpłacone), wcześniej „do potwierdzenia”; organizator – nic. */
function ToPayLine({ trip }: { trip: PanelTrip }) {
  const p = trip.toPay
  if (!p) return null
  const deposit = trip.depositText ? <span className="small block muted">{trip.depositText}</span> : null
  if (!p.confirmed) return <p className="to-pay">💳 Do dopłaty: <strong>do potwierdzenia</strong>{deposit}</p>
  return (
    <p className="to-pay">
      💳 Do dopłaty: <strong className={p.remaining ? '' : 'positive'}>{p.remaining ? money(p.remaining) : 'nic – wszystko opłacone ✓'}</strong>
      {p.paid ? <span className="muted small"> (wpłacono {money(p.paid)})</span> : null}
      {p.remaining ? deposit : null}
    </p>
  )
}

/** „Inne wyjazdy”: ta sama strona wyjazdu co dla gościa, z czerwonym „Nie jesteś zapisany”. */
function OtherTrip({ token, tripId, panel, home }: { token: string; tripId: string; panel: Panel; home: string }) {
  const [details, setDetails] = useState<GuestTripDetails | null>(null)
  const [error, setError] = useState('')
  useEffect(() => {
    setDetails(null)
    api.panelOtherTrip(token, tripId).then(setDetails, e => setError(e instanceof Error ? e.message : 'Nie udało się wczytać.'))
    scrollTo(0, 0)
  }, [token, tripId])
  if (error) return <><a className="back-link" href={home}>‹ Moje wyjazdy</a><p className="error card">{error}</p></>
  if (!details) return <p className="muted">Wczytywanie…</p>
  return <GuestTripPage details={details} organizer={panel.organizer} back={home} backLabel="Moje wyjazdy"
    weather={{ tripId, token }} notSigned />
}

/** „dziś”, „jutro”, „za 12 dni”. */
const countdown = (n: number) => (n <= 0 ? 'dziś' : n === 1 ? 'jutro' : `za ${n} dni`)

/** „20.09, 23:55” z daty i godziny lokalnej (bez strefy). */
const dateTimeText = (iso: string) => {
  const [d, t] = iso.split('T')
  const [, m, day] = d.split('-')
  return `${day}.${m}, ${t.slice(0, 5)}`
}

const nextFlight = (t: PanelTrip) => t.flights.find(f => f.id === t.nextDepartureId) ?? null

/** Wyróżniona karta najbliższego wyjazdu na stronie głównej. */
function NearestCard({ trip, href }: { trip: PanelTrip; href: string }) {
  const f = nextFlight(trip)
  return (
    <div className="card next-up trip-card featured">
      <a className="next-link" href={href}>
        <div className="trip-banner">
          <Scene theme={trip.theme} />
          {trip.daysUntil !== null && <span className="banner-chip when big">⏳ {countdown(trip.daysUntil)}</span>}
        </div>
        <div className="trip-body">
        <span className="eyebrow">{trip.period.status === 'ongoing' ? 'Trwa teraz' : 'Najbliższy wyjazd'}</span>
        <strong className="next-name block">{trip.name}</strong>
        <span className="small block muted">📅 {period(trip) || 'daty wkrótce'}</span>
        {f && <>
          <span className="block">✈️ Wylot: <strong>{dayLabel(f.departureDate)}{f.departureTime && ` o ${timeText(f.departureTime)}`}</strong>
            {' '}· {f.fromCity || f.fromCode}{f.fromCode && f.fromCity ? ` (${f.fromCode})` : ''}</span>
          {f.airport?.beAt && <span className="be-at block">⏰ Bądź na lotnisku najpóźniej o {timeText(f.airport.beAt)}</span>}
        </>}
        {trip.meeting?.text && <span className="block">📍 Zbiórka: <strong>{trip.meeting.text}</strong></span>}
        {newCount(trip) > 0 && <span className="banner-chip inline">📢 {newCount(trip) === 1 ? 'nowe ogłoszenie' : `nowe ogłoszenia: ${newCount(trip)}`}</span>}
        <span className="small block open-hint">Kliknij, aby zobaczyć szczegóły ›</span>
        </div>
      </a>
      <div className="trip-body">
        <ToPayLine trip={trip} />
        {f && <CheckInButton tripId={trip.id} f={f} />}
      </div>
    </div>
  )
}

/**
 * Odprawa online (otwiera się wg linii – liczy serwer): link do linii i „Zaznacz: odprawa zrobiona” (nie zaznacza się sama,
 * bo na stronie linii coś może się nie udać). Po odprawie: „Odprawa zrobiona” i karta pokładowa (pokaż albo wgraj).
 */
function CheckInButton({ tripId, f, small = false }: { tripId: string; f: PanelFlight; small?: boolean }) {
  const { token, setPanel } = useContext(PanelCtx)
  const s = useSubmit()
  const size = small ? ' small-button' : ' wide'
  const save = (call: () => Promise<Panel>) => s.run(async () => setPanel(await call()))
  const undo = () => {
    if (f.hasPass && !confirm('Cofnąć odprawę? Wgrana karta pokładowa też zostanie usunięta.')) return
    void save(() => api.panelCheckIn(token, tripId, f.id, false))
  }
  const upload = (file: File | undefined) => file && void save(() => api.panelUploadPass(token, tripId, f.id, file))
  return (
    <div className={'checkin-box' + (small ? ' small' : '')}>
      {f.checkInDone
        ? <p className="checkin-done">✓ Odprawa zrobiona{' '}
            <button type="button" className="link-button small" disabled={s.busy} onClick={undo}>cofnij</button></p>
        : f.checkInOpen
          ? <>
              <a className={'button primary' + size} href={f.checkInUrl} target="_blank" rel="noreferrer">✅ Odprawa dostępna – odpraw się ↗</a>
              <button type="button" className={size.trim()} disabled={s.busy}
                onClick={() => void save(() => api.panelCheckIn(token, tripId, f.id, true))}>☑️ Zaznacz: odprawa zrobiona</button>
            </>
          : <span className={'button disabled' + size} aria-disabled>🕓 Odprawa od {dateTimeText(f.checkInOpensAt)}</span>}
      {f.checkInDone && (f.hasPass
        ? <a className={'button' + size} href={api.panelPassUrl(token, tripId, f.id)} target="_blank" rel="noreferrer">🎫 Karta pokładowa</a>
        : f.canUploadPass && (
          <label className={'button file-button' + size}>
            {s.busy ? 'Wgrywanie…' : '📤 Wgraj kartę pokładową'}
            <input type="file" accept="application/pdf,image/*" hidden disabled={s.busy}
              onChange={e => { upload(e.target.files?.[0]); e.target.value = '' }} />
          </label>
        ))}
      {f.checkInDone && f.hasPass && (
        <p className="small muted">
          <label className="link-button small">wgraj inną<input type="file" accept="application/pdf,image/*" hidden
            onChange={e => { upload(e.target.files?.[0]); e.target.value = '' }} /></label>
          {' · '}
          <button type="button" className="link-button small" disabled={s.busy}
            onClick={() => confirm('Usunąć kartę pokładową?') && void save(() => api.panelDeletePass(token, tripId, f.id))}>usuń kartę</button>
        </p>
      )}
      <FormError error={s.error} />
    </div>
  )
}

const period = (t: PanelTrip) =>
  t.period.start ? `${formatDate(t.period.start)}${t.period.end ? ' – ' + formatDate(t.period.end) : ''}` : ''

/** Duża karta na górze: wylot, „bądź na lotnisku”, hotel z pokojem. */
function NextUp({ trip, nearest }: { trip: PanelTrip; nearest: boolean }) {
  const first = nextFlight(trip)
  const hotel = trip.hotels[0]
  return (
    <section className="card next-up with-banner">
      <Scene theme={trip.theme} className="card-banner" />
      <p className="eyebrow">{trip.period.status === 'ongoing' ? 'Trwa wyjazd' : nearest ? 'Najbliższy wyjazd' : trip.period.status === 'past' ? 'Wyjazd zakończony' : 'Wyjazd'}</p>
      <h2>{trip.name}</h2>
      <p className="small">{period(trip)}{trip.daysUntil !== null && <> · <strong>{countdown(trip.daysUntil)}</strong></>}</p>
      {first && (
        <div className="next-flight">
          <p>✈️ <strong>Wylot: {first.fromCity || first.fromCode}{first.fromCode && first.fromCity ? ` (${first.fromCode})` : ''}</strong>,{' '}
            {dayLabel(first.departureDate)}{first.departureTime && <> o <strong>{timeText(first.departureTime)}</strong></>}</p>
          {first.airport && !first.airport.isConnection && first.airport.beAt && (
            <p className="be-at">⏰ Bądź na lotnisku najpóźniej o {timeText(first.airport.beAt)}</p>
          )}
          <p className="small">{first.number} · {first.routeText}</p>
        </div>
      )}
      {!first && trip.flights.length === 0 && <p className="muted small">Loty jeszcze nie są przypisane – organizator je doda.</p>}
      {hotel && (
        <p>🏨 <strong>{hotel.name}</strong>{hotel.myRoom && <> · {hotel.myRoom.name}</>}
          <span className="small block">{hotel.fullAddress} · <a href={hotel.mapsLink} target="_blank" rel="noreferrer">mapa ↗</a></span>
        </p>
      )}
    </section>
  )
}

function FlightsSection({ trip }: { trip: PanelTrip }) {
  return <>
    {trip.flights.length === 0 && <p className="muted small">Loty jeszcze nie są przypisane – organizator je doda.</p>}
    <ul className="list">{trip.flights.map(f => <li key={f.id}><FlightCard tripId={trip.id} f={f} /></li>)}</ul>
  </>
}

function HotelsSection({ trip }: { trip: PanelTrip }) {
  if (trip.hotels.length === 0) return <p className="muted small">Noclegi jeszcze nie są dodane.</p>
  return (
    <ul className="list">
      {trip.hotels.map(h => (
        <li key={h.id} className="card">
          <strong className="block">{h.name}</strong>
          {(h.checkIn || h.checkOut) && <span className="muted small block">{h.checkIn && formatDate(h.checkIn)} – {h.checkOut && formatDate(h.checkOut)}</span>}
          {h.fullAddress && <span className="small block">{h.fullAddress}</span>}
          {h.myRoom && (
            <span className="small block">🛏 Twój pokój: <strong>{h.myRoom.name}</strong> ({h.myRoom.beds}-os.{h.myRoom.description && `, ${h.myRoom.description}`})
              {h.myRoom.roommates.length > 0 && <> · razem z: {h.myRoom.roommates.join(', ')}</>}</span>
          )}
          <a className="small" href={h.mapsLink} target="_blank" rel="noreferrer">Mapa ↗</a>
        </li>
      ))}
    </ul>
  )
}

function PlanSection({ trip }: { trip: PanelTrip }) {
  const [day, setDay] = useState(ALL)
  const [map, setMap] = useState(false)
  const asTrip = trip as unknown as TripDetails            // mapa i wybór dnia potrzebują tylko dni, punktów, hoteli i tras
  if (trip.days.length === 0 || trip.planItems.length === 0) return <p className="muted small">Plan wyjazdu jeszcze nie jest gotowy.</p>
  return <>
    <DaySelect trip={asTrip} value={day} onChange={setDay} label="Pokaż" />
    <button type="button" className="small-button" onClick={() => setMap(m => !m)}>{map ? 'Ukryj mapę' : '🗺️ Pokaż na mapie'}</button>
    {map && <Suspense fallback={<p className="muted small">Wczytywanie mapy…</p>}><MapView trip={asTrip} day={day} onDay={setDay} /></Suspense>}
    {trip.days.map((d, n) => (day === ALL || day === d) && (
      <section key={d} className="panel-day">
        <h4>{dayOption(d, n)}
          {trip.dayRoutes.find(r => r.date === d) && <> · <a className="small" href={trip.dayRoutes.find(r => r.date === d)!.link} target="_blank" rel="noreferrer">🧭 trasa</a></>}
        </h4>
        {trip.planItems.filter(i => i.date === d).length === 0 && <p className="muted small">Czas wolny.</p>}
        {trip.planItems.filter(i => i.date === d).map(i => (
          <div key={i.id} className="plan-row">
            <span className="kind-icon" aria-hidden>{kindIcon(i.kind)}</span>
            <span>
              {i.time && <strong>{timeText(i.time)} </strong>}{i.title}
              {i.durationMinutes && <span className="muted small"> · {durationText(i.durationMinutes)}</span>}
              {i.placeName && i.placeName !== i.title && <span className="muted small block">{i.placeName}</span>}
              {i.description && <span className="small block">{i.description}</span>}
              {i.mapsLink && <> <a className="small" href={i.mapsLink} target="_blank" rel="noreferrer">mapa ↗</a></>}
            </span>
          </div>
        ))}
      </section>
    ))}
  </>
}

function InfoSection({ trip }: { trip: PanelTrip }) {
  return <>
    <h3>Ubezpieczenie</h3>
    {trip.insurance || trip.ownPolicy
      ? (
        <div className="card small">
          {trip.ownPolicy
            ? <span className="block">🛡️ Twoja polisa: <strong>{trip.ownPolicy}</strong></span>
            : trip.insurance && <span className="block">🛡️ {trip.insurance.company} · polisa <strong>{trip.insurance.policy}</strong></span>}
          {trip.insurance?.phone && <span className="block">📞 Telefon alarmowy: <a href={`tel:${trip.insurance.phone.replace(/\s/g, '')}`}>{trip.insurance.phone}</a></span>}
        </div>
      )
      : <p className="muted small">Organizator nie dodał jeszcze ubezpieczenia.</p>}
    <h3>Jadą też</h3>
    {trip.companions.length > 0
      ? <ul className="list companions">{trip.companions.map(c => <li key={c}>{c}</li>)}</ul>
      : <p className="muted small">Lista uczestników jeszcze się tworzy.</p>}
  </>
}

function FlightCard({ tripId, f }: { tripId: string; f: PanelFlight }) {
  const [copied, setCopied] = useState('')
  return (
    <div className="card">
      <span className="muted small block">{f.timeText}</span>
      <strong className="block">{f.number}{f.airline && <span className="muted"> · {f.airline}</span>}</strong>
      <span className="block">{f.routeText}</span>
      {f.airport && <span className="small block"><strong>{f.airport.isConnection ? '🔁' : '⏰'} {f.airport.text}</strong></span>}
      {f.bookingCodes.map(code => (
        <span key={code} className="small block">🎫 Rezerwacja: <strong className="mono">{code}</strong>{' '}
          <button type="button" className="link-button" onClick={() => void copyText(code).then(() => setCopied(code))}>
            {copied === code ? 'skopiowano ✓' : 'kopiuj'}
          </button>
        </span>
      ))}
      <CheckInButton tripId={tripId} f={f} small />
      <a className="small" href={f.link} target="_blank" rel="noreferrer">Śledź lot ↗</a>
    </div>
  )
}

function Documents({ panel }: { panel: Panel }) {
  return (
    <section>
      <h2>Moje dokumenty</h2>
      {panel.documents.length === 0
        ? <p className="small muted card">Organizator nie ma jeszcze Twoich dokumentów – napisz mu, jaki masz dowód lub paszport i do kiedy jest ważny.</p>
        : (
          <ul className="list">
            {panel.documents.map((d, i) => (
              <li key={i} className="card small">
                📄 {docName[d.kind]}{d.expiresOn ? <> – ważny do <strong>{formatDate(d.expiresOn)}</strong></> : ' (bez daty ważności)'}
                {d.warning && <span className="block warn">⚠️ {d.warning}</span>}
              </li>
            ))}
          </ul>
        )}
    </section>
  )
}

function Contact({ panel, token, offline, onClose }: { panel: Panel; token: string; offline: boolean; onClose: () => void }) {
  const [text, setText] = useState('')
  const [sent, setSent] = useState(false)
  const s = useSubmit()
  const o = panel.organizer
  return (
    <section>
      <h2>Napisz do organizatora{o.name && ` (${o.name})`}</h2>
      <form className="card form" onSubmit={e => {
        e.preventDefault()
        s.run(async () => { await api.sendPanelMessage(token, text, panel.nearest?.id ?? null); setText(''); setSent(true) })
      }}>
        <textarea value={text} onChange={e => { setText(e.target.value); setSent(false) }} rows={3} maxLength={1000}
          placeholder="Np. mam nowy paszport ważny do…, mam pytanie o bagaż…" required />
        {s.field('text') && <span className="field-error">{s.field('text')}</span>}
        <FormError error={s.field('text') ? null : s.error} />
        {sent && <p className="positive small">Wysłano ✓ Organizator zobaczy wiadomość w aplikacji.</p>}
        <div className="actions">
          {o.whatsApp && (
            <a className="button" href={`https://wa.me/${o.whatsApp}${text.trim() ? '?text=' + encodeURIComponent(text) : ''}`} target="_blank" rel="noreferrer">
              💬 WhatsApp
            </a>
          )}
          <span className="grow" />
          <button type="button" onClick={onClose}>Zamknij</button>
          <button className="primary" disabled={s.busy || offline || !text.trim()}>{s.busy ? 'Wysyłanie…' : 'Wyślij'}</button>
        </div>
        {o.phone && <p className="small muted">Pilne? Zadzwoń: <a href={`tel:${o.phone.replace(/\s/g, '')}`}>{o.phone}</a></p>}
      </form>
    </section>
  )
}

/** Jednorazowa wskazówka: dodaj do ekranu głównego, żeby otwierać panel jak aplikację. */
function InstallHint() {
  const [hidden, setHidden] = useState(localStorage.getItem('wyjazdy.panel.hint') === '1')
  if (hidden || matchMedia('(display-mode: standalone)').matches) return null
  return (
    <p className="card small hint-card">
      📲 Dodaj tę stronę do ekranu głównego telefonu (menu przeglądarki → „Dodaj do ekranu głównego”) – będziesz mieć wyjazd pod ręką jak aplikację.{' '}
      <button type="button" className="link-button" onClick={() => { localStorage.setItem('wyjazdy.panel.hint', '1'); setHidden(true) }}>OK</button>
    </p>
  )
}

/**
 * Kalendarz telefonu: subskrypcja (webcal – iPhone i Mac same pobierają zmiany) albo jednorazowy plik (Android, Outlook).
 * W kalendarzu: moje loty z przypomnieniem, otwarcie odprawy, noclegi i plan – bez kwot.
 */
function CalendarCard({ token }: { token: string }) {
  const [copied, setCopied] = useState(false)
  const path = api.panelCalendarUrl(token)
  const https = `${location.origin}${path}`
  const webcal = https.replace(/^https?:/, 'webcal:')
  const copy = async () => {
    try { await navigator.clipboard.writeText(https); setCopied(true) } catch { prompt('Skopiuj adres kalendarza:', https) }
  }
  return (
    <section className="card calendar-card">
      <h2>📅 Dodaj do kalendarza</h2>
      <p className="small muted">Loty z przypomnieniem, otwarcie odprawy, noclegi i plan dni – w kalendarzu telefonu.</p>
      <a className="button primary wide" href={webcal}>iPhone / Mac – subskrybuj</a>
      <a className="button wide" href={path} download="moje-wyjazdy.ics">Android / Outlook – pobierz plik</a>
      <button type="button" className="link-button small" onClick={() => void copy()}>
        {copied ? 'Skopiowano ✓' : 'Kopiuj adres (Kalendarz Google: „Dodaj kalendarz → Z adresu URL”)'}
      </button>
      <p className="small muted">Subskrypcja sama pobiera zmiany planu. Plik to jednorazowa kopia – po zmianach pobierz go ponownie.</p>
    </section>
  )
}

/** Ostatnio obejrzane ogłoszenia wyjazdu (w telefonie) – „nowe” od tej chwili. */
const seenKey = (tripId: string) => `wyjazdy.panel.seen.${tripId}`
const newCount = (trip: PanelTrip) => {
  const seen = localStorage.getItem(seenKey(trip.id)) ?? ''
  return (trip.announcements ?? []).filter(a => a.createdAt > seen).length
}

/** Zbiórka (z mapą) i ogłoszenia organizatora; nowe od ostatniej wizyty – wyróżnione. */
function MeetingAndNews({ trip }: { trip: PanelTrip }) {
  const [seen] = useState(() => localStorage.getItem(seenKey(trip.id)) ?? '')
  const list = trip.announcements ?? []
  useEffect(() => {
    if (list.length > 0) localStorage.setItem(seenKey(trip.id), list[0].createdAt)
  }, [trip.id, list])
  const m = trip.meeting
  if (!m?.text && list.length === 0) return null
  return (
    <section className="card news">
      {m?.text && <p className="meeting">
        📍 <strong>Zbiórka: {m.text}</strong>
        {m.note && <span className="small block">{m.note}</span>}
        {m.mapsLink && <a className="small" href={m.mapsLink} target="_blank" rel="noreferrer">Mapa ↗</a>}
      </p>}
      {list.length > 0 && <>
        <h3>📢 Ogłoszenia</h3>
        <ul className="announcements">
          {list.map(a => (
            <li key={a.id} className={a.createdAt > seen ? 'announcement fresh' : 'announcement'}>
              <span className="small muted">{new Date(a.createdAt).toLocaleString('pl-PL', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })}
                {a.createdAt > seen && <strong className="new-badge"> nowe</strong>}</span>
              <span className="block">{a.text}</span>
            </li>
          ))}
        </ul>
      </>}
    </section>
  )
}

/** „Co zabrać” od organizatora – odhaczanie zapisuje się tylko w tym telefonie. */
function PackingList({ trip }: { trip: PanelTrip }) {
  const key = `wyjazdy.panel.packed.${trip.id}`
  const [done, setDone] = useState<string[]>(() => { try { return JSON.parse(localStorage.getItem(key) ?? '[]') } catch { return [] } })
  const items = trip.packing ?? []
  const toggle = (x: string) => {
    const next = done.includes(x) ? done.filter(d => d !== x) : [...done, x]
    setDone(next)
    localStorage.setItem(key, JSON.stringify(next))
  }
  const count = items.filter(x => done.includes(x)).length
  return (
    <section className="card packing">
      <h3>🎒 Co zabrać <span className="muted small">({count}/{items.length})</span></h3>
      <ul>
        {items.map(x => (
          <li key={x}><label className="check"><input type="checkbox" checked={done.includes(x)} onChange={() => toggle(x)} />
            <span className={done.includes(x) ? 'packed' : ''}>{x}</span></label></li>
        ))}
      </ul>
      <p className="small muted">{count === items.length && items.length > 0 ? 'Wszystko spakowane ✓' : 'Zaznaczenia widzisz tylko Ty, w tym telefonie.'}</p>
    </section>
  )
}

/** Bilety i vouchery od organizatora (swoje i wspólne). */
function MyTickets({ trip }: { trip: PanelTrip }) {
  const ctx = useContext(PanelCtx)
  const list = trip.tickets ?? []
  if (list.length === 0) return null
  return (
    <section className="card my-tickets">
      <h3>🎟️ Bilety i vouchery</h3>
      <div className="actions">
        {list.map(k => <a key={k.id} className="button" href={api.panelTicketUrl(ctx.token, trip.id, k.id)} target="_blank" rel="noreferrer">
          {k.contentType === 'application/pdf' ? '📄' : '🖼️'} {k.title}{k.shared ? '' : ' (Twój)'}</a>)}
      </div>
    </section>
  )
}
