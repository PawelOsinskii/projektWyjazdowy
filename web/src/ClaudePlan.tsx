import { useState } from 'react'
import { api } from './api'
import { dayLabel, durationText, kinds } from './Days'
import { copyText, timeText } from './format'
import type { ImportDone, ImportedItem, ImportPreview, TripDetails } from './types'
import { Field, FormError, Segmented, useSubmit } from './ui'

const kindIcon = (k: string) => kinds.find(x => x[0] === k)?.[2] ?? '📌'

/**
 * Plan od Claude bez płatnego API: 1) prompt z danymi wyjazdu do skopiowania do aplikacji Claude,
 * 2) wklejenie odpowiedzi, 3) podgląd i import (z pinezkami). Wymaga internetu.
 */
export function ClaudePlan({ trip, onTrip, onShowMap, onClose }:
  { trip: TripDetails; onTrip: (t: TripDetails) => void; onShowMap: () => void; onClose: () => void }) {
  const [wishes, setWishes] = useState('')
  const [promptText, setPromptText] = useState<string | null>(null)
  const [copied, setCopied] = useState(false)
  const [answer, setAnswer] = useState('')
  const [preview, setPreview] = useState<ImportPreview | null>(null)
  const [replace, setReplace] = useState(false)
  const [pins, setPins] = useState(true)
  const [done, setDone] = useState<ImportDone | null>(null)
  const s = useSubmit()

  if (done)
    return (
      <div className="card">
        <h2>Plan zaimportowany ✓</h2>
        <p>Dodano {done.added} {done.added === 1 ? 'punkt' : 'punktów'}{pins ? `, pinezki: ${done.pinned}` : ''}.</p>
        <Warnings list={done.warnings} />
        <div className="actions">
          {done.pinned > 0 && <button className="primary" onClick={() => { onShowMap(); onClose() }}>Zobacz na mapie</button>}
          <span className="grow" />
          <button onClick={onClose}>Zamknij</button>
        </div>
      </div>
    )

  if (preview) {
    const groups = new Map<string, ImportedItem[]>()
    for (const i of preview.items) groups.set(i.date ?? '', [...(groups.get(i.date ?? '') ?? []), i])
    const order = [...groups.keys()].sort((a, b) => (a === '' ? 1 : b === '' ? -1 : a.localeCompare(b)))
    return (
      <div className="card form">
        <h2>Podgląd planu od Claude</h2>
        <Warnings list={preview.warnings} />
        {preview.items.length === 0 ? <p className="muted">Nie ma czego zaimportować.</p> : order.map(d => (
          <div key={d} className="import-day">
            <h3>{d ? `Dzień ${trip.days.indexOf(d) + 1} · ${dayLabel(d)}` : 'Do zaplanowania'}</h3>
            <ul className="import-list">
              {groups.get(d)!.map((i, n) => (
                <li key={n}>
                  <span className="import-time">{timeText(i.time) || '•'}</span>
                  <span>{kindIcon(i.kind)} <strong>{i.title}</strong>
                    {i.durationMinutes !== null && <span className="muted"> · {durationText(i.durationMinutes)}</span>}
                    {(i.placeName || i.address) && <span className="block small muted">📍 {[i.placeName, i.address].filter(Boolean).join(', ')}</span>}
                  </span>
                </li>
              ))}
            </ul>
          </div>
        ))}
        {preview.items.length > 0 && <>
          <Segmented label="Co z obecnym planem" value={replace} onChange={setReplace}
            options={[[false, 'Dodaj do planu'], [true, 'Zastąp plan']]} />
          {replace && <p className="error small">Obecne punkty planu ({trip.planItems.length}), także pomysły, zostaną usunięte.</p>}
          <label className="check"><input type="checkbox" checked={pins} onChange={e => setPins(e.target.checked)} />
            Ustaw pinezki (wyszukiwanie miejsc może potrwać kilkanaście sekund)</label>
          {trip.pendingChanges ? <p className="pending-note">Najpierw poczekaj na wysłanie zmian ({trip.pendingChanges}).</p> : null}
        </>}
        <FormError error={s.error} />
        <div className="actions">
          <button onClick={() => setPreview(null)}>Wstecz</button>
          <span className="grow" />
          {preview.items.length > 0 && (
            <button className="primary" disabled={s.busy || !!trip.pendingChanges}
              onClick={() => {
                if (replace && !confirm(`Usunąć obecny plan (${trip.planItems.length} punktów) i wstawić plan od Claude?`)) return
                void s.run(async () => {
                  const r = await api.importPlan(trip.id, answer, replace, pins)
                  onTrip(r.trip); setDone(r)
                })
              }}>
              {s.busy ? (pins ? 'Importuję i szukam pinezek…' : 'Importuję…') : `Importuj ${preview.items.length} pkt`}
            </button>
          )}
        </div>
      </div>
    )
  }

  return (
    <div className="card form">
      <h2>🤖 Plan od Claude</h2>
      <p className="small"><strong>1.</strong> Napisz, czego chcesz, i skopiuj prompt. Zawiera daty, loty, noclegi i obecny plan
        – bez imion, kosztów i wpłat.</p>
      <Field label="Twoje życzenia (opcjonalnie)">
        <textarea rows={3} value={wishes} maxLength={2000} onChange={e => setWishes(e.target.value)}
          placeholder="np. z dzieckiem 5 lat, bez muzeów w niedzielę, wieczorem tapas" />
      </Field>
      <div className="actions">
        <button className="primary" disabled={s.busy} onClick={() => s.run(async () => {
          const p = await api.planPrompt(trip.id, wishes)
          setPromptText(p.text)
          try { await copyText(p.text); setCopied(true) } catch { setCopied(false) }
        })}>{copied ? 'Skopiowano ✓' : 'Kopiuj prompt'}</button>
        <a className="button" href="https://claude.ai/new" target="_blank" rel="noreferrer">Otwórz Claude ↗</a>
      </div>
      {promptText && !copied && (
        <><p className="hint">Nie udało się skopiować automatycznie – zaznacz tekst i skopiuj ręcznie.</p>
          <textarea readOnly rows={6} value={promptText} onFocus={e => e.target.select()} /></>
      )}
      <p className="small"><strong>2.</strong> Wklej prompt w aplikacji Claude, a całą odpowiedź wklej tutaj.</p>
      <Field label="Odpowiedź Claude">
        <textarea rows={5} value={answer} onChange={e => setAnswer(e.target.value)} placeholder="Wklej całą odpowiedź (z blokiem JSON)" />
      </Field>
      <FormError error={s.error} />
      <div className="actions">
        <button onClick={onClose}>Anuluj</button>
        <span className="grow" />
        <button className="primary" disabled={s.busy || !answer.trim()}
          onClick={() => s.run(async () => setPreview(await api.importPreview(trip.id, answer)))}>
          {s.busy ? 'Sprawdzam…' : 'Pokaż podgląd'}
        </button>
      </div>
    </div>
  )
}

export function Warnings({ list }: { list: string[] }) {
  if (list.length === 0) return null
  return <ul className="import-warnings">{list.map((w, n) => <li key={n}>{w}</li>)}</ul>
}
