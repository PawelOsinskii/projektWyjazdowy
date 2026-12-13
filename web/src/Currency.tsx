import { formatDate, rate } from './format'
import type { CurrencyInfo, TripDetails } from './types'
import { Field } from './ui'

// Wyjazd dodany bez sieci nie ma jeszcze listy walut z serwera.
const fallback: CurrencyInfo[] = [
  { code: 'PLN', name: 'złoty', symbol: 'zł', popular: true },
  { code: 'EUR', name: 'euro', symbol: '€', popular: true },
]

/** Symbol waluty do etykiet pól („zł”, „€”, „DKK”). */
export function symbolOf(trip: TripDetails, code: string) {
  return (trip.currencies?.length ? trip.currencies : fallback).find(c => c.code === code)?.symbol ?? code
}

/** Lista walut: popularne na górze, reszta tabeli NBP niżej. */
export function CurrencySelect({ trip, value, onChange, error }:
  { trip: TripDetails; value: string; onChange: (v: string) => void; error?: string }) {
  const all = trip.currencies?.length ? trip.currencies : fallback
  const option = (c: CurrencyInfo) => <option key={c.code} value={c.code}>{c.code} – {c.name}</option>
  return (
    <Field label="Waluta" error={error}>
      <select value={value} onChange={e => onChange(e.target.value)}>
        <optgroup label="Najczęstsze">{all.filter(c => c.popular).map(option)}</optgroup>
        {all.some(c => !c.popular) && <optgroup label="Pozostałe (NBP)">{all.filter(c => !c.popular).map(option)}</optgroup>}
      </select>
    </Field>
  )
}

/** Kurs wybranej waluty pod polem kwoty (albo informacja, że pobierze się z NBP). */
export function RateNote({ trip, code }: { trip: TripDetails; code: string }) {
  if (code === 'PLN') return null
  const r = trip.rates?.find(x => x.code === code)
  return (
    <p className="hint">
      {r ? <>Kurs: 1 {r.symbol} = {rate(r.rate)} zł {r.nbpDate ? `(NBP z ${formatDate(r.nbpDate)})` : '(wpisany ręcznie)'} – zmienisz w Ustawieniach.</>
        : <>Kurs {code} pobierze się z NBP przy zapisie (potrzebny internet) albo wpisz go w Ustawieniach.</>}
    </p>
  )
}
