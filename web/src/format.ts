// Tylko formatowanie i odczyt pól – żadnych obliczeń biznesowych (te są w Domain).

const pln = new Intl.NumberFormat('pl-PL', { style: 'currency', currency: 'PLN' })
const eur = new Intl.NumberFormat('pl-PL', { style: 'currency', currency: 'EUR' })

const rateFormat = new Intl.NumberFormat('pl-PL', { minimumFractionDigits: 2, maximumFractionDigits: 4 })
export const rate = (v: number) => rateFormat.format(v)

export const money = (v: number, inEur = false) => (inEur ? eur : pln).format(v)

/** Kwota w polu tekstowym: akceptuje przecinek i spacje. Puste → null, niepoprawne → NaN. */
export function parseAmount(text: string): number | null {
  const t = text.replace(/\s/g, '').replace(',', '.')
  if (t === '') return null
  return /^-?\d*\.?\d*$/.test(t) ? Number(t) : NaN
}

/** Liczba do wyświetlenia w polu formularza (z przecinkiem). */
export const amountText = (v: number | null | undefined) => (v == null ? '' : String(v).replace('.', ','))

export const formatDate = (iso: string) => new Date(iso + 'T00:00:00').toLocaleDateString('pl-PL')

export function today() {
  const d = new Date()
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}

export const people = (n: number) =>
  n === 1 ? '1 osoba' : [2, 3, 4].includes(n % 10) && ![12, 13, 14].includes(n % 100) ? `${n} osoby` : `${n} osób`
