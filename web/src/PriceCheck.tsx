import { useEffect, useState } from 'react'
import { api } from './api'
import { amountText, money, parseAmount } from './format'
import type { PricePreview, TripDetails } from './types'
import { FormError, Signed, amountProps, useSubmit } from './ui'

/**
 * „Sprawdź cenę”: wpisujesz cenę od osoby i od razu widzisz wpływy i zysk (liczy serwer, nic się nie zapisuje),
 * a „Ustaw dla wszystkich” zapisuje ją jako cenę wyjazdu (opcjonalnie także zamiast kwot indywidualnych).
 */
export function PriceCheck({ trip, onTrip }: { trip: TripDetails; onTrip: (t: TripDetails) => void }) {
  const [open, setOpen] = useState(false)
  const [text, setText] = useState(amountText(trip.summary.suggestedPrice || trip.pricePerPerson))
  const [override, setOverride] = useState(false)
  const [preview, setPreview] = useState<PricePreview | null>(null)
  const [error, setError] = useState('')
  const save = useSubmit()
  const price = parseAmount(text)
  const valid = price != null && price >= 0

  useEffect(() => {
    if (!open || !valid) { setPreview(null); return }
    let cancelled = false
    const timer = setTimeout(() => {
      api.pricePreview(trip.id, price!, override)
        .then(p => { if (!cancelled) { setPreview(p); setError('') } })
        .catch(e => { if (!cancelled) { setPreview(null); setError(e.message) } })
    }, 350)
    return () => { cancelled = true; clearTimeout(timer) }
    // trip.summary – po zmianie kosztów przelicz od nowa
  }, [open, valid, price, override, trip.id, trip.summary])

  if (!open)
    return (
      <button className="small-button" onClick={() => setOpen(true)}>💡 Sprawdź / ustal cenę od osoby</button>
    )

  const s = preview?.summary
  const individual = preview?.individualCount ?? 0
  return (
    <div className="price-check">
      <div className="price-check-head">
        <strong>Sprawdź cenę</strong>
        <button className="link-button" onClick={() => setOpen(false)}>zamknij</button>
      </div>
      <label className="price-check-input">
        Cena od osoby (zł)
        <input {...amountProps} value={text} onChange={e => setText(e.target.value)} autoFocus />
      </label>
      <div className="price-check-quick">
        {trip.summary.suggestedPrice > 0 && (
          <button className="small-button" onClick={() => setText(amountText(trip.summary.suggestedPrice))}>
            sugerowana {money(trip.summary.suggestedPrice)}
          </button>
        )}
        {trip.pricePerPerson > 0 && (
          <button className="small-button" onClick={() => setText(amountText(trip.pricePerPerson))}>
            obecna {money(trip.pricePerPerson)}
          </button>
        )}
      </div>
      {individual > 0 && (
        <label className="check">
          <input type="checkbox" checked={override} onChange={e => setOverride(e.target.checked)} />
          Także zamiast kwot indywidualnych ({individual} {individual === 1 ? 'osoba' : individual < 5 ? 'osoby' : 'osób'})
        </label>
      )}
      {!valid && <p className="error">Wpisz cenę, np. 2500 albo 2499,99.</p>}
      {error && <p className="error">{error}</p>}
      {s && (
        <div className="stats">
          <div className="stat"><span className="label">Wpływy po pełnych wpłatach</span><span className="value">{money(s.expectedIncome)}</span></div>
          <div className="stat strong"><span className="label">Zysk po pełnych wpłatach</span><span className="value"><Signed value={s.profitAtFullPayment} /></span></div>
          <div className="stat"><span className="label">Do zapłaty od uczestników</span><span className="value">{money(s.outstanding)}</span></div>
          <div className="stat"><span className="label">Zysk na dziś</span><span className="value"><Signed value={s.profitToday} /></span></div>
        </div>
      )}
      <button className="primary" disabled={!valid || save.busy || (price === trip.pricePerPerson && !override)}
        onClick={() => save.run(async () => { onTrip(await api.setPriceForAll(trip.id, price!, override)); setOpen(false) })}>
        {valid ? `Ustaw ${money(price!)} dla wszystkich` : 'Ustaw dla wszystkich'}
      </button>
      <FormError error={save.error} />
    </div>
  )
}
