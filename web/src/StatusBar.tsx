import { engine } from './api'
import { useSyncStatus } from './data'

/** Pasek stanu: brak sieci, zmiany czekające na wysłanie, zmiany odrzucone przez serwer. */
export function StatusBar() {
  const s = useSyncStatus()
  if (s.online && s.pending === 0 && s.failed.length === 0) return null

  return (
    <div className="status" role="status">
      {!s.online && <p className="status-line offline">Offline – zmiany zapiszą się w telefonie i wyślą same, gdy wróci internet.</p>}
      {s.pending > 0 && (
        <p className="status-line">
          {s.syncing ? 'Wysyłam zmiany…' : `Czeka na wysłanie: ${s.pending}`}
          {!s.syncing && <button className="link-button" onClick={() => void engine.flush()}>Wyślij teraz</button>}
        </p>
      )}
      {s.failed.map(op => (
        <p key={op.key} className="status-line failed">
          <span className="grow">Nie wysłano: {op.label}. {op.error}</span>
          <button className="link-button" onClick={() => void engine.retry(op.key!)}>Ponów</button>
          <button className="link-button" onClick={() => confirm(`Odrzucić zmianę: ${op.label}?`) && void engine.discard(op.key!)}>Odrzuć</button>
        </p>
      ))}
    </div>
  )
}
