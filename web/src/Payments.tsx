import { useState } from 'react'
import { amountText, formatDate, money } from './format'
import type { Payment } from './types'
import { FormError, amountProps, readAmount, useSubmit } from './ui'

/**
 * Lista wpłat z możliwością zmiany daty (np. „opłacone” zaznaczone z listy dostaje dzisiejszą datę)
 * i usunięcia wpłaty. withPln – wpłaty na koszt w obcej walucie: pokazuje i pozwala poprawić kwotę zapłaconą w zł.
 */
export function PaymentList(props: {
  payments: Payment[]
  format: (amount: number) => string
  withPln?: boolean
  onDate: (p: Payment, paidOn: string, amountPln?: number) => Promise<void>
  onDelete: (p: Payment) => Promise<void>
}) {
  const [editing, setEditing] = useState<string | null>(null)
  const [date, setDate] = useState('')
  const [pln, setPln] = useState('')
  const s = useSubmit()
  const { format, withPln } = props
  const label = (x: Payment) => format(x.amount) + (withPln && x.amountPln != null ? ` → ${money(x.amountPln)}` : '')

  return (
    <>
      <ul className="payments">
        {props.payments.map(x => (
          <li key={x.id} className="row wrap">
            {editing === x.id ? (
              <>
                <input type="date" className="grow" value={date} onChange={e => setDate(e.target.value)} aria-label="Data wpłaty" autoFocus />
                {withPln && (
                  <input {...amountProps} className="pln-input" value={pln} onChange={e => setPln(e.target.value)}
                    aria-label="Zapłacono w zł" placeholder="zł" />
                )}
                <button type="button" className="primary" disabled={s.busy || !date}
                  onClick={() => s.run(async () => {
                    await props.onDate(x, date, withPln ? readAmount('amountPln', pln, true)! : undefined)
                    setEditing(null)
                  })}>Zapisz</button>
                <button type="button" onClick={() => setEditing(null)}>Anuluj</button>
              </>
            ) : (
              <>
                <button type="button" className="link-button" aria-label={`Zmień wpłatę ${label(x)} z ${formatDate(x.paidOn)}`}
                  onClick={() => { setEditing(x.id); setDate(x.paidOn); setPln(amountText(x.amountPln ?? undefined)) }}>
                  {formatDate(x.paidOn)} ✎
                </button>
                {x.pending && <span className="pending-tag">czeka</span>}
                <strong className="grow right">{label(x)}</strong>
                <button type="button" className="icon danger" aria-label={`Usuń wpłatę ${label(x)} z ${formatDate(x.paidOn)}`} disabled={s.busy}
                  onClick={() => confirm(`Usunąć wpłatę ${label(x)} z ${formatDate(x.paidOn)}?`) && s.run(() => props.onDelete(x))}>×</button>
              </>
            )}
          </li>
        ))}
      </ul>
      <FormError error={s.error} />
    </>
  )
}
