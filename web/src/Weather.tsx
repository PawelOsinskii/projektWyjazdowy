import { useEffect, useState } from 'react'
import { api } from './api'
import type { WeatherInfo } from './types'

/**
 * Pogoda pobytu: prognoza na dni (do 15 dni przed wyjazdem) albo typowa pogoda z 10 lat w te same dni.
 * Liczy serwer (Domain + Open-Meteo); bez internetu karta się nie pokazuje.
 */
export function WeatherCard({ tripId, token, guestToken }: { tripId: string; token?: string; guestToken?: string }) {
  const [data, setData] = useState<WeatherInfo | null>(null)
  useEffect(() => {
    let live = true
    setData(null)
    const load = guestToken ? api.guestWeather(guestToken, tripId) : token ? api.panelWeather(token, tripId) : api.tripWeather(tripId)
    load.then(d => { if (live) setData(d) }, () => {})
    return () => { live = false }
  }, [tripId, token, guestToken])
  const places = (data?.places ?? []).filter(p => p.mode !== 'none')
  if (places.length === 0) return null
  const range = (from: string, to: string) =>
    from === to ? from.slice(8, 10) + '.' + from.slice(5, 7) : `${from.slice(8, 10)}.${from.slice(5, 7)}–${to.slice(8, 10)}.${to.slice(5, 7)}`
  return (
    <section className="card weather-card">
      <h3>{places.some(p => p.mode === 'forecast') ? '🌦️ Prognoza pogody' : '🌡️ Jaka zwykle jest pogoda'}</h3>
      {places.map(p => (
        <div key={p.name + p.from} className="weather-place">
          {places.length > 1 && <strong className="small block">{p.name} ({range(p.from, p.to)})</strong>}
          {p.mode === 'climate'
            ? <p className="small">{places.length === 1 && <strong>{p.name}: </strong>}{p.climateText}</p>
            : <ul className="weather-days">
                {p.days.map(d => (
                  <li key={d.date} title={d.text}>
                    <span className="small muted">{d.day}</span>
                    <span className="weather-icon" aria-label={d.text}>{d.icon}</span>
                    <span className="small"><strong>{d.max ?? '–'}°</strong> / {d.min ?? '–'}°</span>
                    {d.rainChance !== null && <span className="small muted">💧 {d.rainChance}%</span>}
                  </li>
                ))}
              </ul>}
        </div>
      ))}
      <p className="small muted">{places.some(p => p.mode === 'forecast') ? 'Prognoza' : 'Średnie z lat ubiegłych'}: Open-Meteo.com</p>
    </section>
  )
}
