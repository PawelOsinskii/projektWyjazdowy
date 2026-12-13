import { useState } from 'react'
import { formatDate } from './format'
import type { Payment } from './types'
import { FormError, useSubmit } from './ui'

/**
 * Lista wpłat z możliwością zmiany daty (np. „opłacone” zaznaczone z listy dostaje dzisiejszą datę)
 * i usunięcia wpłaty.
 */
export function PaymentList(props: {
  payments: Payment[]
  format: (amount: number) => string
  onDate: (p: Payment, paidOn: string) => Promise<void>
  onDelete: (p: Payment) => Promise<void>
}) {
  const [editing, setEditing] = useState<string | null>(null)
  const [date, setDate] = useState('')
  const s = useSubmit()
  const { format } = props

  return (
    <>
      <ul className="payments">
        {props.payments.map(x => (
          <li key={x.id} className="row">
            {editing === x.id ? (
              <>
                <input type="date" className="grow" value={date} onChange={e => setDate(e.target.value)} aria-label="Data wpłaty" autoFocus />
                <button type="button" className="primary" disabled={s.busy || !date}
                  onClick={() => s.run(async () => { await props.onDate(x, date); setEditing(null) })}>Zapisz</button>
                <button type="button" onClick={() => setEditing(null)}>Anuluj</button>
              </>
            ) : (
              <>
                <button type="button" className="link-button" aria-label={`Zmień datę wpłaty ${format(x.amount)} z ${formatDate(x.paidOn)}`}
                  onClick={() => { setEditing(x.id); setDate(x.paidOn) }}>
                  {formatDate(x.paidOn)} ✎
                </button>
                {x.pending && <span className="pending-tag">czeka</span>}
                <strong className="grow right">{format(x.amount)}</strong>
                <button type="button" className="icon danger" aria-label={`Usuń wpłatę ${format(x.amount)} z ${formatDate(x.paidOn)}`} disabled={s.busy}
                  onClick={() => confirm(`Usunąć wpłatę ${format(x.amount)} z ${formatDate(x.paidOn)}?`) && s.run(() => props.onDelete(x))}>×</button>
              </>
            )}
          </li>
        ))}
      </ul>
      <FormError error={s.error} />
    </>
  )
}
