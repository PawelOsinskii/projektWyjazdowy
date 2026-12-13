// Tylko formatowanie i odczyt pól – żadnych obliczeń biznesowych (te są w Domain).

const formats = new Map<string, Intl.NumberFormat>()
const format = (currency: string) => {
  let f = formats.get(currency)
  if (!f) formats.set(currency, f = new Intl.NumberFormat('pl-PL', { style: 'currency', currency }))
  return f
}

const rateFormat = new Intl.NumberFormat('pl-PL', { minimumFractionDigits: 2, maximumFractionDigits: 4 })
const rateFormat6 = new Intl.NumberFormat('pl-PL', { minimumFractionDigits: 2, maximumFractionDigits: 6 })
export const rate = (v: number) => (v < 0.1 ? rateFormat6 : rateFormat).format(v)

/** Kwota w walucie (domyślnie złote): „1 234,50 zł”, „953,40 €”, „1 200,00 DKK”. */
export const money = (v: number, currency = 'PLN') => format(currency || 'PLN').format(v)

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

/** „09:40:00” → „09:40” (pole <input type="time">). */
export const timeText = (t: string | null | undefined) => (t ? t.slice(0, 5) : '')
/** „09:40” → „09:40:00”, puste → null (format API). */
export const timeValue = (t: string) => (t ? (t.length === 5 ? t + ':00' : t) : null)
export const dateValue = (d: string) => (d ? d : null)

/** Kopiowanie do schowka; zadziała też na telefonie pod adresem http://192.168…, gdzie schowek API jest zablokowane. */
export async function copyText(text: string) {
  if (navigator.clipboard && window.isSecureContext) {
    await navigator.clipboard.writeText(text)
    return
  }
  const ta = document.createElement('textarea')
  ta.value = text
  ta.setAttribute('readonly', '')
  ta.style.position = 'fixed'
  ta.style.opacity = '0'
  document.body.appendChild(ta)
  ta.select()
  ta.setSelectionRange(0, text.length)
  const ok = document.execCommand('copy')
  ta.remove()
  if (!ok) throw new Error('copy')
}
