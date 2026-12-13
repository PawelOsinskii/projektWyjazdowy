import { lazy, Suspense, useEffect, useState } from 'react'
import { api } from './api'
import { copyText, formatDate, timeText } from './format'
import { ALL, DaySelect, dayLabel, dayOption, durationText, kinds } from './Days'
import type { Panel, PanelFlight, PanelTrip, TripDetails } from './types'
import { FormError, useSubmit } from './ui'

const MapView = lazy(() => import('./MapView'))
const kindIcon = (k: string) => kinds.find(x => x[0] === k)?.[2] ?? '📌'
const docName = { idCard: 'Dowód osobisty', passport: 'Paszport' } as const

/** Panel uczestnika (osobisty link): tylko do odczytu, bez kwot i danych wrażliwych – dane przygotowuje serwer. */
export function ParticipantPanel({ token }: { token: string }) {
  const [panel, setPanel] = useState<Panel | null>(null)
  const [offline, setOffline] = useState(false)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    document.title = 'Mój wyjazd'
    api.panel(token).then(r => { setPanel(r.data); setOffline(r.offline) },
      e => setError(e instanceof Error ? e.message : 'Nie udało się wczytać.'))
  }, [token])

  if (error) return <main><p className="error card">{error}</p></main>
  if (!panel) return <main><p className="muted">Wczytywanie…</p></main>

  return (
    <main className="panel">
      <header className="bar"><h1>Cześć, {panel.firstName}!</h1></header>
      {offline && <p className="small muted">Bez internetu – pokazuję ostatnio pobrane informacje.</p>}
      <InstallHint />

      {panel.nearest
        ? <>
          <NextUp trip={panel.nearest} />
          <TripInfo trip={panel.nearest} />
        </>
        : <p className="card">Nie masz teraz zaplanowanego wyjazdu.</p>}

      {panel.upcoming.length > 0 && <>
        <h2>Kolejne wyjazdy</h2>
        {panel.upcoming.map(t => (
          <details key={t.id} className="card trip-more">
            <summary><strong>{t.name}</strong> <span className="muted small">{period(t)}</span></summary>
            <TripInfo trip={t} />
          </details>
        ))}
      </>}

      <Documents panel={panel} />
      <Contact panel={panel} token={token} offline={offline} />

      {panel.history.length > 0 && <>
        <h2>Historia</h2>
        {panel.history.map(t => (
          <details key={t.id} className="card trip-more past">
            <summary><strong>{t.name}</strong> <span className="muted small">{period(t)}</span></summary>
            <TripInfo trip={t} />
          </details>
        ))}
      </>}
    </main>
  )
}

const period = (t: PanelTrip) =>
  t.period.start ? `${formatDate(t.period.start)}${t.period.end ? ' – ' + formatDate(t.period.end) : ''}` : ''

/** Duża karta na górze: wylot, „bądź na lotnisku”, hotel z pokojem. */
function NextUp({ trip }: { trip: PanelTrip }) {
  const first = trip.flights.find(f => f.airport && !f.airport.isConnection) ?? trip.flights[0]
  const hotel = trip.hotels[0]
  return (
    <section className="card next-up">
      <p className="muted small">Najbliższy wyjazd{trip.period.status === 'ongoing' ? ' · trwa' : ''}</p>
      <h2>{trip.name}</h2>
      <p className="small">{period(trip)}</p>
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
      {!first && <p className="muted small">Loty jeszcze nie są przypisane – organizator je doda.</p>}
      {hotel && (
        <p>🏨 <strong>{hotel.name}</strong>{hotel.myRoom && <> · {hotel.myRoom.name}</>}
          <span className="small block">{hotel.fullAddress} · <a href={hotel.mapsLink} target="_blank" rel="noreferrer">mapa ↗</a></span>
        </p>
      )}
    </section>
  )
}

function TripInfo({ trip }: { trip: PanelTrip }) {
  const [day, setDay] = useState(ALL)
  const [map, setMap] = useState(false)
  const asTrip = trip as unknown as TripDetails            // mapa i wybór dnia potrzebują tylko dni, punktów, hoteli i tras
  return (
    <div className="trip-info">
      <h3>Loty</h3>
      {trip.flights.length === 0 && <p className="muted small">Brak przypisanych lotów.</p>}
      <ul className="list">{trip.flights.map(f => <li key={f.id}><FlightCard f={f} /></li>)}</ul>

      {trip.hotels.length > 0 && <>
        <h3>Noclegi</h3>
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
      </>}

      {trip.days.length > 0 && trip.planItems.length > 0 && <>
        <h3>Plan</h3>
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
      </>}

      {(trip.insurance || trip.ownPolicy) && <>
        <h3>Ubezpieczenie</h3>
        <div className="card small">
          {trip.ownPolicy
            ? <span className="block">🛡️ Twoja polisa: <strong>{trip.ownPolicy}</strong></span>
            : trip.insurance && <span className="block">🛡️ {trip.insurance.company} · polisa <strong>{trip.insurance.policy}</strong></span>}
          {trip.insurance?.phone && <span className="block">📞 Telefon alarmowy: <a href={`tel:${trip.insurance.phone.replace(/\s/g, '')}`}>{trip.insurance.phone}</a></span>}
        </div>
      </>}

      {trip.companions.length > 0 && <>
        <h3>Jadą też</h3>
        <p className="small">{trip.companions.join(', ')}</p>
      </>}
    </div>
  )
}

function FlightCard({ f }: { f: PanelFlight }) {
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
      <div className="actions">
        <a className="button small-button" href={f.checkInUrl} target="_blank" rel="noreferrer">✅ Zrób odprawę</a>
        <a className="small" href={f.link} target="_blank" rel="noreferrer">Śledź lot ↗</a>
      </div>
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

function Contact({ panel, token, offline }: { panel: Panel; token: string; offline: boolean }) {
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
