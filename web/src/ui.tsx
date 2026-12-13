import { useState, type ReactNode } from 'react'
import { ApiError } from './api'
import { money, parseAmount } from './format'

/** Wysyłanie formularza: blokada podwójnego kliknięcia + błędy z API. */
export function useSubmit() {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)
  async function run(job: () => Promise<void>) {
    if (busy) return
    setBusy(true)
    setError(null)
    try {
      await job()
    } catch (e) {
      setError(e instanceof ApiError ? e : new ApiError('Nieoczekiwany błąd. Spróbuj ponownie.'))
    } finally {
      setBusy(false)
    }
  }
  return { busy, error, run, setError, field: (name: string) => error?.fields[name] }
}

/** Odczyt kwoty z pola; przy złym formacie rzuca błąd przypięty do pola. */
export function readAmount(field: string, text: string, required: boolean): number | null {
  const v = parseAmount(text)
  if (v === null && required) throw new ApiError('Popraw zaznaczone pola.', { [field]: 'Podaj kwotę.' })
  if (Number.isNaN(v)) throw new ApiError('Popraw zaznaczone pola.', { [field]: 'Wpisz liczbę, np. 1250,50.' })
  return v
}

export function readCount(field: string, text: string): number {
  const v = Number(text)
  if (text.trim() === '' || !Number.isInteger(v))
    throw new ApiError('Popraw zaznaczone pola.', { [field]: 'Wpisz liczbę całkowitą.' })
  return v
}

export function Field(props: { label: string; error?: string; hint?: string; children: ReactNode }) {
  return (
    <label className={'field' + (props.error ? ' invalid' : '')}>
      <span className="label">{props.label}</span>
      {props.children}
      {props.error ? <span className="field-error">{props.error}</span> : props.hint && <span className="hint">{props.hint}</span>}
    </label>
  )
}

export function Segmented<T extends string | boolean>(props: {
  label: string
  value: T
  options: [T, string][]
  onChange: (v: T) => void
}) {
  return (
    <fieldset className="field">
      <legend className="label">{props.label}</legend>
      <div className="segmented">
        {props.options.map(([v, text]) => (
          <button type="button" key={String(v)} aria-pressed={props.value === v} onClick={() => props.onChange(v)}>
            {text}
          </button>
        ))}
      </div>
    </fieldset>
  )
}

export function FormError({ error }: { error: ApiError | null }) {
  return error ? <p className="error" role="alert">{error.message}</p> : null
}

/** Kwota ze znakiem i kolorem (zysk/strata). */
export function Signed({ value }: { value: number }) {
  return <span className={value < 0 ? 'negative' : value > 0 ? 'positive' : ''}>{money(value)}</span>
}

export const amountProps = { inputMode: 'decimal' as const, autoComplete: 'off', placeholder: '0,00' }
