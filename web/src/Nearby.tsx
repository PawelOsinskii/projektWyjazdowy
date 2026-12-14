import { useEffect, useState } from 'react'
import { api } from './api'
import { dayOption } from './Days'
import type { NearbyResult, NearbySetup, Place, TripDetails, WikiSummary } from './types'
import { Field, FormError, Segmented, useSubmit } from './ui'

const PREFS = 'wyjazdy.nearby'
type Prefs = { kinds: string[]; radiusKm: number }
const loadPrefs = (): Prefs => {
  try { return { kinds: ['sights', 'museums', 'viewpoints'], radiusKm: 5, ...JSON.parse(localStorage.getItem(PREFS) ?? '{}') } }
  catch { return { kinds: ['sights', 'museums', 'viewpoints'], radiusKm: 5 } }
}
const CUSTOM = -1
/** Ile pozycji grupy pokazać przed „Pokaż więcej”. */
const SHOWN = 8

/**
 * Atrakcje w pobliżu hotelu, punktu planu albo wpisanego miejsca (Geoapify / OpenStreetMap).
 * Wyniki (odległość, „w planie”) liczy serwer; „+ Do planu” dodaje punkt z pinezką przez zwykłą kolejkę zmian.
 */
export function NearbyPanel({ trip, day, onTrip, onClose }: {
  trip: TripDetails; day: string | null; onTrip: (t: TripDetails) => void; onClose: () => void
}) {
  const [setup, setSetup] = useState<NearbySetup | null>(null)
  const [origin, setOrigin] = useState(0)
  const [custom, setCustom] = useState<Place | null>(null)
  const [query, setQuery] = useState('')
  const [places, setPlaces] = useState<Place[] | null>(null)
  const [prefs, setPrefsState] = useState(loadPrefs)
  const [results, setResults] = useState<NearbyResult[] | null>(null)
  const [target, setTarget] = useState<string>(day ?? '')
  const [added, setAdded] = useState<Set<string>>(new Set())
  const [expanded, setExpanded] = useState<Set<string>>(new Set())
  const load = useSubmit()
  const find = useSubmit()
  const place = useSubmit()
  const add = useSubmit()

  useEffect(() => {
    load.run(async () => {
      const s = await api.nearbySetup(trip.id, day)
      setSetup(s)
      if (s.origins.length === 0) setOrigin(CUSTOM)
    })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [trip.id, day])

  const setPrefs = (p: Prefs) => { setPrefsState(p); localStorage.setItem(PREFS, JSON.stringify(p)) }
  const toggle = (k: string) =>
    setPrefs({ ...prefs, kinds: prefs.kinds.includes(k) ? prefs.kinds.filter(x => x !== k) : [...prefs.kinds, k] })

  const from = origin === CUSTOM
    ? (custom ? { label: custom.name || custom.address, latitude: custom.latitude, longitude: custom.longitude } : null)
    : setup?.origins[origin] ?? null

  const search = () => find.run(async () => {
    if (!from) return
    setExpanded(new Set())
    setResults(await api.nearby(trip.id, { latitude: from.latitude, longitude: from.longitude, radiusKm: prefs.radiusKm, kinds: prefs.kinds }))
  })

  const key = (r: NearbyResult) => `${r.name}|${r.latitude}|${r.longitude}`
  const [wiki, setWiki] = useState<Record<string, WikiSummary | 'none' | 'loading'>>({})
  const loadWiki = async (r: NearbyResult) => {
    if (!r.wikiLang || !r.wikiTitle) return
    setWiki(w => ({ ...w, [key(r)]: 'loading' }))
    try { const s = await api.wikiSummary(r.wikiLang, r.wikiTitle); setWiki(w => ({ ...w, [key(r)]: s })) }
    catch { setWiki(w => ({ ...w, [key(r)]: 'none' })) }
  }
  const wikiUrl = (r: NearbyResult) => (r.wikiLang && r.wikiTitle ? `https://${r.wikiLang}.wikipedia.org/wiki/${encodeURIComponent(r.wikiTitle.replace(/ /g, '_'))}` : null)
  const addToPlan = (r: NearbyResult) => add.run(async () => {
    const w = wiki[key(r)]
    const about = typeof w === 'object' ? w.extract : r.description ?? ''
    onTrip(await api.savePlanItem(trip.id, undefined, {
      date: target || null, time: null, title: r.name,
      description: [about, r.openingHours ? `Godziny otwarcia: ${r.openingHours}` : ''].filter(Boolean).join('\n\n'),
      kind: r.planKind, durationMinutes: null, placeName: r.name, address: r.address,
      latitude: r.latitude, longitude: r.longitude, link: r.website ?? wikiUrl(r),
    }))
    setAdded(new Set(added).add(key(r)))
  })

  return (
    <div className="card form nearby">
      <div className="row">
        <h2>Atrakcje w pobliżu</h2>
        <button type="button" onClick={onClose}>Zamknij</button>
      </div>
      {load.busy && <p className="muted small">Wczytywanie…</p>}
      <FormError error={load.error} />

      {setup && (
        <>
          <Field label="Szukaj w pobliżu">
            <select value={origin} onChange={e => { setOrigin(Number(e.target.value)); setResults(null) }}>
              {setup.origins.map((o, n) => (
                <option key={n} value={n}>{o.source === 'hotel' ? '🏨' : '📍'} {o.label}</option>
              ))}
              <option value={CUSTOM}>Inne miejsce…</option>
            </select>
          </Field>
          {setup.origins.length === 0 && (
            <p className="muted small">Hotele i punkty planu nie mają jeszcze pinezek – wpisz miejsce poniżej.</p>
          )}

          {origin === CUSTOM && (
            <div className="inline-add">
              <Field label="Miejsce" error={place.field('query')}>
                <input value={query} onChange={e => setQuery(e.target.value)} placeholder="np. Trydent albo Arena di Verona"
                  onKeyDown={e => { if (e.key === 'Enter') { e.preventDefault(); place.run(async () => setPlaces(await api.searchPlaces(query))) } }} />
              </Field>
              <button type="button" disabled={place.busy || !query.trim()}
                onClick={() => place.run(async () => setPlaces(await api.searchPlaces(query)))}>
                {place.busy ? 'Szukam…' : 'Znajdź miejsce'}
              </button>
              {!place.field('query') && <FormError error={place.error} />}
              {places?.length === 0 && <p className="muted small">Nic nie znaleziono.</p>}
              {places && places.length > 0 && (
                <ul className="list">
                  {places.map((p, n) => (
                    <li key={n}>
                      <button type="button" className="card item" onClick={() => { setCustom(p); setPlaces(null); setResults(null) }}>
                        {p.name && <strong className="block">{p.name}</strong>}
                        <span className="small">{p.address}</span>
                      </button>
                    </li>
                  ))}
                </ul>
              )}
              {custom && !places && <p className="small"><span className="positive">✓</span> {custom.name || custom.address}</p>}
            </div>
          )}

          <fieldset className="chips">
            <legend>Co szukać</legend>
            {setup.kinds.map(k => (
              <button key={k.key} type="button" aria-pressed={prefs.kinds.includes(k.key)} onClick={() => toggle(k.key)}>{k.label}</button>
            ))}
          </fieldset>

          <Segmented label="Odległość" value={String(prefs.radiusKm)} onChange={v => setPrefs({ ...prefs, radiusKm: Number(v) })}
            options={setup.radiusesKm.map(r => [String(r), r === 1 ? '1 km pieszo' : `${r} km`] as [string, string])} />

          <FormError error={find.error} />
          <button type="button" className="primary wide" disabled={find.busy || !from || prefs.kinds.length === 0} onClick={search}>
            {find.busy ? 'Szukam…' : from ? `Szukaj w pobliżu: ${from.label}` : 'Wybierz miejsce'}
          </button>
        </>
      )}

      {results && (
        <>
          <Field label="Dodawaj do">
            <select value={target} onChange={e => setTarget(e.target.value)}>
              <option value="">Do zaplanowania (bez dnia)</option>
              {trip.days.map((d, n) => <option key={d} value={d}>{dayOption(d, n)}</option>)}
            </select>
          </Field>
          <FormError error={add.error} />
          {results.length === 0 && <p className="muted small">Nic nie znaleziono – zwiększ odległość albo zaznacz inne rodzaje.</p>}
          {setup?.kinds.filter(k => results.some(r => r.kind === k.key)).map(k => (
          <div key={k.key} className="group">
          <h3>{k.label} ({results.filter(r => r.kind === k.key).length})</h3>
          <ul className="list">
            {results.filter(r => r.kind === k.key).slice(0, expanded.has(k.key) ? undefined : SHOWN).map(r => {
              const inPlan = r.inPlan || added.has(key(r))
              return (
                <li key={key(r)} className="card nearby-result">
                  <div className="row">
                    <span className="grow">
                      <strong className="block">{r.name}</strong>
                      <span className="muted small block">{r.distanceText}</span>
                    </span>
                    {inPlan
                      ? <span className="positive small nowrap">w planie ✓</span>
                      : <button type="button" className="small-button" disabled={add.busy} onClick={() => addToPlan(r)}>+ Do planu</button>}
                  </div>
                  {r.description && <span className="wiki-short block">ℹ️ {r.description}</span>}
                  {r.address && <span className="small block muted">{r.address}</span>}
                  {r.openingHours && <span className="muted small block">🕒 {r.openingHours}</span>}
                  <WikiBox state={wiki[key(r)]} />
                  <span className="small links">
                    {r.wikiTitle && wiki[key(r)] === undefined &&
                      <button type="button" className="link-button" onClick={() => void loadWiki(r)}>📖 Co to jest?</button>}
                    <a href={r.mapsLink} target="_blank" rel="noreferrer">Mapy Google (opinie) ↗</a>
                    {r.website && <a href={r.website} target="_blank" rel="noreferrer">Strona ↗</a>}
                  </span>
                </li>
              )
            })}
          </ul>
          {!expanded.has(k.key) && results.filter(r => r.kind === k.key).length > SHOWN && (
            <button type="button" className="wide" onClick={() => setExpanded(new Set(expanded).add(k.key))}>
              Pokaż więcej ({results.filter(r => r.kind === k.key).length - SHOWN})
            </button>
          )}
          </div>
          ))}
          <p className="muted small">Dane: OpenStreetMap (Geoapify), opisy: Wikipedia (CC BY-SA). Opinie zobaczysz w Mapach Google.</p>
        </>
      )}
    </div>
  )
}

/** Opis z Wikipedii po kliknięciu „Co to jest?”: zdjęcie, wstęp artykułu i link. */
function WikiBox({ state }: { state: WikiSummary | 'none' | 'loading' | undefined }) {
  if (state === undefined) return null
  if (state === 'loading') return <p className="muted small">Wczytywanie opisu…</p>
  if (state === 'none') return <p className="muted small">Wikipedia nie ma opisu tego miejsca.</p>
  return (
    <div className="wiki-box">
      {state.imageUrl && <img src={state.imageUrl} alt="" loading="lazy" referrerPolicy="no-referrer" />}
      <p className="small">{state.extract}</p>
      <a className="small" href={state.url} target="_blank" rel="noreferrer">Czytaj w Wikipedii ↗</a>
    </div>
  )
}
