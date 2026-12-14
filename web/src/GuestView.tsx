import { useEffect, useState } from 'react'
import { Scene } from './Scene'
import { api } from './api'
import { copyText, formatDate, money } from './format'
import type { GuestPage, GuestTrip, GuestTripDetails, Organizer, Period } from './types'
import { FormError, useSubmit } from './ui'
import { WeatherCard } from './Weather'

/** Pełny adres strony gościa. */
export const guestUrl = (token: string) => `${location.origin}${location.pathname}#/g/${token}`

const periodText = (p: Period) =>
  p.start ? (p.end && p.end !== p.start ? `${formatDate(p.start)} – ${formatDate(p.end)}` : formatDate(p.start)) : 'daty wkrótce'
const countdown = (n: number) => (n <= 0 ? 'dziś' : n === 1 ? 'jutro' : `za ${n} dni`)

const wantText = (trip: GuestTrip) => `Cześć! Chcę jechać na wyjazd „${trip.name}” (${periodText(trip.period)}). Są jeszcze miejsca?`

function WantButton({ trip, organizer }: { trip: GuestTrip; organizer: Organizer }) {
  if (!organizer.whatsApp || trip.full || trip.availability === 'Zapisy zakończone') return null
  return (
    <a className="button small-button" href={`https://wa.me/${organizer.whatsApp}?text=${encodeURIComponent(wantText(trip))}`} target="_blank" rel="noreferrer">
      ✉️ Chcę jechać – napisz do organizatorów
    </a>
  )
}

/** Cena, „zapisanych 8/12”, wolne miejsca (na czerwono, gdy mało), zapisy do, zaliczka. */
function Facts({ trip }: { trip: GuestTrip }) {
  return <>
    <span className="guest-facts block">
      {trip.guestPrice != null ? <strong>{money(trip.guestPrice)} od osoby</strong> : <span className="muted">cena wkrótce</span>}
      <span className={'signed' + (trip.full ? ' full' : '')}> · 👥 zapisanych {trip.signed}/{trip.maxPeople}</span>
    </span>
    {trip.availability && <span className={'availability block' + (trip.urgent ? ' urgent' : '')}>⚠️ {trip.availability}</span>}
    {(trip.deadlineText || trip.depositText) &&
      <span className="small block">{[trip.deadlineText, trip.depositText].filter(Boolean).join(' · ')}</span>}
  </>
}

/**
 * Wyjazd na stronie gościa (i w „Innych wyjazdach” panelu uczestnika): nazwa, daty, miasta i hotele, cena dla gości,
 * „zapisanych 8/20”, wolne miejsca. Kliknięcie – strona wyjazdu. Zapisów przez stronę nie ma – „Chcę jechać” otwiera WhatsAppa.
 */
export function GuestTripCard({ trip, organizer, href, notSigned = false }: { trip: GuestTrip; organizer: Organizer; href: string; notSigned?: boolean }) {
  return (
    <li className="card guest-trip trip-card">
      <a className="trip-link" href={href}>
        <div className="trip-banner">
          <Scene theme={trip.theme} />
          {trip.period.status === 'ongoing' ? <span className="banner-chip when now">● trwa</span>
            : trip.daysUntil != null ? <span className="banner-chip when">⏳ {countdown(trip.daysUntil)}</span> : null}
          {trip.full && <span className="banner-chip type full">brak miejsc</span>}
        </div>
      </a>
      <div className="trip-body">
        <a className="trip-name" href={href}><strong>{trip.name}</strong></a>
        {notSigned && <span className="not-signed block">✗ Nie jesteś zapisany</span>}
        <span className="small block muted">📅 {periodText(trip.period)}</span>
        {trip.cities.length > 0 && <span className="small block">📍 {trip.cities.join(', ')}</span>}
        {trip.hotels.length > 0 && <span className="small block">🏨 {trip.hotels.join(', ')}</span>}
        <Facts trip={trip} />
        <div className="actions">
          <a className="button small-button" href={href}>Szczegóły ›</a>
          <WantButton trip={trip} organizer={organizer} />
        </div>
      </div>
    </li>
  )
}

/**
 * Strona jednego wyjazdu dla gościa (link do udostępnienia): co w cenie, poza ceną, dokument, warunki zapisu, typowa pogoda,
 * skrócony program. Nigdy imion, lotów, kosztów ani budżetu.
 */
export function GuestTripPage({ details, organizer, back, backLabel, weather, shareUrl, notSigned = false }: {
  details: GuestTripDetails; organizer: Organizer; back: string; backLabel: string
  weather: { tripId: string; token?: string; guestToken?: string }; shareUrl?: string; notSigned?: boolean
}) {
  const t = details.trip
  const [shared, setShared] = useState(false)
  const share = async () => {
    if (!shareUrl) return
    const text = `${t.name} (${periodText(t.period)}) – szczegóły wyjazdu:`
    if (navigator.share) { try { await navigator.share({ title: t.name, text, url: shareUrl }); return } catch { /* anulowano */ } }
    await copyText(shareUrl)
    setShared(true)
  }
  return (
    <main className="panel guest-page">
      <a className="back-link" href={back}>‹ {backLabel}</a>
      <header className="trip-hero">
        <Scene theme={t.theme} className="hero-scene" />
        <div className="hero-text"><h1>{t.name}</h1><p>📅 {periodText(t.period)}{t.daysUntil != null && t.daysUntil > 0 ? ` · ${countdown(t.daysUntil)}` : ''}</p></div>
      </header>
      {notSigned && <p className="not-signed">✗ Nie jesteś zapisany</p>}
      <section className="card">
        <Facts trip={t} />
        {t.cities.length > 0 && <span className="small block">📍 {t.cities.join(', ')}</span>}
        {t.hotels.length > 0 && <span className="small block">🏨 {t.hotels.join(', ')}</span>}
        {details.document && <span className="small block">📄 {details.document}</span>}
        <div className="actions">
          <WantButton trip={t} organizer={organizer} />
          {shareUrl && <button type="button" className="small-button" onClick={() => void share()}>{shared ? 'Skopiowano link ✓' : '🔗 Udostępnij'}</button>}
        </div>
      </section>
      {(details.included.length > 0 || details.excluded.length > 0) && (
        <section className="card price-lists">
          {details.included.length > 0 && <div><h3>✅ W cenie</h3><ul>{details.included.map(x => <li key={x}>{x}</li>)}</ul></div>}
          {details.excluded.length > 0 && <div><h3>➕ Poza ceną</h3><ul>{details.excluded.map(x => <li key={x}>{x}</li>)}</ul></div>}
        </section>
      )}
      <WeatherCard tripId={weather.tripId} token={weather.token} guestToken={weather.guestToken} />
      {details.program.length > 0 && (
        <section className="card">
          <h3>🗓️ Program</h3>
          {details.program.map((d, i) => (
            <div key={d.date} className="guest-day">
              <strong className="small block">Dzień {i + 1} · {formatDate(d.date)}</strong>
              <ul>{d.items.map((x, j) => <li key={j} className="small">{x}</li>)}</ul>
            </div>
          ))}
          <p className="small muted">Program może się jeszcze zmienić.</p>
        </section>
      )}
    </main>
  )
}

/** Strona gościa (wspólny link, bez logowania): lista wyjazdów albo jeden wyjazd (#/g/{kod}/t/{id}). */
export function GuestView({ token, tripId }: { token: string; tripId?: string }) {
  const [page, setPage] = useState<GuestPage | null>(null)
  const [details, setDetails] = useState<GuestTripDetails | null>(null)
  const [error, setError] = useState('')
  useEffect(() => {
    document.title = 'Jedź z nami – wyjazdy'
    api.guestPage(token).then(setPage, e => setError(e.message))
  }, [token])
  useEffect(() => {
    setDetails(null)
    setError('')
    if (tripId) api.guestTrip(token, tripId).then(d => { setDetails(d); document.title = `${d.trip.name} – jedź z nami` }, e => setError(e.message))
    scrollTo(0, 0)
  }, [token, tripId])
  const home = `#/g/${token}`
  if (error) return <main><p className="error card">{error}</p>{tripId && <a href={home}>‹ Wszystkie wyjazdy</a>}</main>
  if (!page || (tripId && !details)) return <main><p className="muted">Wczytywanie…</p></main>
  if (tripId && details)
    return <GuestTripPage details={details} organizer={page.organizer} back={home} backLabel="Wszystkie wyjazdy"
      weather={{ tripId, guestToken: token }} shareUrl={`${guestUrl(token)}/t/${tripId}`} />
  return (
    <main className="panel">
      <header className="hero">
        <Scene theme={page.trips[0]?.theme ?? 'city'} className="hero-scene" />
        <div className="hero-text">
          <h1>Jedź z nami! ✈️</h1>
          <p>Zobacz nasze najbliższe wyjazdy – terminy, hotele, ceny i wolne miejsca.
             Chcesz dołączyć? Napisz do organizatorów – zapisy tylko u nich.</p>
        </div>
      </header>
      {page.trips.length === 0
        ? <p className="card">Na razie nie ma zaplanowanych wyjazdów.</p>
        : <ul className="list">{page.trips.map(t => <GuestTripCard key={t.id} trip={t} organizer={page.organizer} href={`${home}/t/${t.id}`} />)}</ul>}
    </main>
  )
}

/** Konto organizatora: wspólny link dla gości – wyślij na grupę, skopiuj, podgląd, nowy link. */
export function GuestLinkCard() {
  const [copied, setCopied] = useState(false)
  const s = useSubmit()
  const withLink = (f: (url: string) => void | Promise<void>) => s.run(async () => f(guestUrl((await api.guestLink()).token)))
  const message = (url: string) => `Lista naszych wyjazdów – terminy, hotele, ceny i wolne miejsca: ${url}`
  return (
    <section className="card">
      <h2>Link dla gości</h2>
      <p className="hint">
        Jeden link dla wszystkich (np. na grupę WhatsApp). Gość widzi wyjazdy z zaznaczonym „Pokaż gościom”: nazwę, daty, hotele,
        cenę dla gości i liczbę zapisanych – bez imion, lotów i budżetu.
      </p>
      <div className="actions">
        <button type="button" className="small-button" disabled={s.busy}
          onClick={() => withLink(url => { open(`https://wa.me/?text=${encodeURIComponent(message(url))}`, '_blank') })}>📲 Wyślij link</button>
        <button type="button" className="small-button" disabled={s.busy}
          onClick={() => withLink(async url => { await copyText(url); setCopied(true) })}>{copied ? 'Skopiowano ✓' : '🔗 Kopiuj link'}</button>
        <button type="button" className="link-button small" disabled={s.busy} onClick={() => withLink(url => { open(url, '_blank') })}>Podgląd ↗</button>
        <span className="grow" />
        <button type="button" className="link-button small" disabled={s.busy}
          onClick={() => confirm('Wygenerować nowy link dla gości? Stary przestanie działać od razu.') &&
            s.run(async () => { await api.guestLink(true); setCopied(false) })}>Nowy link</button>
      </div>
      <FormError error={s.error} />
    </section>
  )
}
