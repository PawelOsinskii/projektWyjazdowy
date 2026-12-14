import { useEffect, useState } from 'react'
import { api } from './api'
import { copyText, formatDate, money } from './format'
import type { GuestPage, GuestTrip, Organizer, Period } from './types'
import { FormError, useSubmit } from './ui'

/** Pełny adres strony gościa. */
export const guestUrl = (token: string) => `${location.origin}${location.pathname}#/g/${token}`

const periodText = (p: Period) =>
  p.start ? (p.end && p.end !== p.start ? `${formatDate(p.start)} – ${formatDate(p.end)}` : formatDate(p.start)) : 'daty wkrótce'
const countdown = (n: number) => (n <= 0 ? 'dziś' : n === 1 ? 'jutro' : `za ${n} dni`)

/**
 * Wyjazd na stronie gościa (i w „Innych wyjazdach” panelu uczestnika): nazwa, daty, miasta i hotele, cena dla gości,
 * „zapisanych 8/20”. Zapisów przez stronę nie ma – „Chcę jechać” otwiera WhatsAppa do organizatora.
 */
export function GuestTripCard({ trip, organizer, notSigned = false }: { trip: GuestTrip; organizer: Organizer; notSigned?: boolean }) {
  const text = `Cześć! Chcę jechać na wyjazd „${trip.name}” (${periodText(trip.period)}). Są jeszcze miejsca?`
  return (
    <li className="card guest-trip">
      <strong className="block">{trip.name}</strong>
      {notSigned && <span className="not-signed block">✗ Nie jesteś zapisany</span>}
      <span className="small block trip-dates">📅 {periodText(trip.period)}
        {trip.period.status === 'ongoing' && <span className="now-tag"> trwa</span>}
        {trip.daysUntil != null && <span className="muted"> · {countdown(trip.daysUntil)}</span>}</span>
      {trip.cities.length > 0 && <span className="small block">📍 {trip.cities.join(', ')}</span>}
      {trip.hotels.length > 0 && <span className="small block">🏨 {trip.hotels.join(', ')}</span>}
      <span className="guest-facts block">
        {trip.guestPrice != null ? <strong>{money(trip.guestPrice)} od osoby</strong> : <span className="muted">cena wkrótce</span>}
        <span className={'signed' + (trip.full ? ' full' : '')}> · 👥 zapisanych {trip.signed}/{trip.maxPeople}{trip.full ? ' – brak miejsc' : ''}</span>
      </span>
      {organizer.whatsApp && !trip.full && (
        <a className="button small-button" href={`https://wa.me/${organizer.whatsApp}?text=${encodeURIComponent(text)}`} target="_blank" rel="noreferrer">
          ✉️ Chcę jechać – napisz do organizatora
        </a>
      )}
    </li>
  )
}

/** Strona gościa (wspólny link, bez logowania): lista wyjazdów, na które można się zapisać u organizatora. */
export function GuestView({ token }: { token: string }) {
  const [page, setPage] = useState<GuestPage | null>(null)
  const [error, setError] = useState('')
  useEffect(() => {
    document.title = 'Wyjazdy'
    api.guestPage(token).then(setPage, e => setError(e.message))
  }, [token])
  if (error) return <main><p className="error card">{error}</p></main>
  if (!page) return <main><p className="muted">Wczytywanie…</p></main>
  return (
    <main className="panel">
      <header className="bar"><h1>Wyjazdy{page.organizer.name && ` – ${page.organizer.name}`}</h1></header>
      <p className="muted small">Chcesz jechać? Napisz do organizatora – zapisy tylko przez niego.</p>
      {page.trips.length === 0
        ? <p className="card">Na razie nie ma zaplanowanych wyjazdów.</p>
        : <ul className="list">{page.trips.map(t => <GuestTripCard key={t.id} trip={t} organizer={page.organizer} />)}</ul>}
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
