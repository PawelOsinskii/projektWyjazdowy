import { useState } from 'react'
import { api } from './api'
import { copyText } from './format'
import { FormError, useSubmit } from './ui'

/** Pełny adres panelu uczestnika dla kodu z linku. */
export const panelUrl = (token: string) => `${location.origin}${location.pathname}#/u/${token}`

/** Numer do wa.me (same cyfry; 9 cyfr bez kierunkowego = Polska). */
const waNumber = (phone: string) => {
  const digits = phone.replace(/\D/g, '')
  const intl = /^\s*(\+|00)/.test(phone)
  const d = phone.trim().startsWith('00') ? digits.slice(2) : digits
  return !intl && d.length === 9 ? '48' + d : d
}

/** Osobisty link do panelu: wyślij na WhatsAppa, skopiuj, otwórz, wygeneruj nowy (stary przestaje działać). */
export function PersonLink({ personId, firstName, phone }: { personId: string; firstName: string; phone: string }) {
  const [copied, setCopied] = useState(false)
  const s = useSubmit()
  const withLink = (f: (url: string) => void | Promise<void>) => s.run(async () => f(panelUrl((await api.personLink(personId)).token)))
  const message = (url: string) =>
    `Cześć ${firstName}! Tu masz wszystko o naszym wyjeździe – loty, o której być na lotnisku, hotel i plan: ${url}\n` +
    'Najlepiej dodaj tę stronę do ekranu głównego telefonu.'

  return (
    <div className="person-link">
      <div className="actions">
        <button type="button" className="small-button" disabled={s.busy}
          onClick={() => withLink(url => { open(`https://wa.me/${phone ? waNumber(phone) : ''}?text=${encodeURIComponent(message(url))}`, '_blank') })}>
          📲 Wyślij link
        </button>
        <button type="button" className="small-button" disabled={s.busy}
          onClick={() => withLink(async url => { await copyText(url); setCopied(true) })}>
          {copied ? 'Skopiowano ✓' : '🔗 Kopiuj link'}
        </button>
        <button type="button" className="link-button small" disabled={s.busy} onClick={() => withLink(url => { open(url, '_blank') })}>
          Podgląd ↗
        </button>
        <span className="grow" />
        <button type="button" className="link-button small" disabled={s.busy}
          onClick={() => confirm('Wygenerować nowy link? Stary przestanie działać od razu.') &&
            s.run(async () => { await api.renewPersonLink(personId); setCopied(false) })}>
          Nowy link
        </button>
      </div>
      <FormError error={s.error} />
    </div>
  )
}
