import { useEffect, useRef, useState } from 'react'
import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { dayLabel } from './Days'
import { formatDate, timeText } from './format'
import type { TripDetails } from './types'
import { Field } from './ui'

/** Kolory dni (powtarzają się co 12 dni); czytelne w trybie jasnym i ciemnym. */
const COLORS = ['#1f6feb', '#d1242f', '#1a7f37', '#bf8700', '#8250df', '#e16f24', '#0598bc', '#bf3989', '#116329', '#953800', '#0a3069', '#6639ba']
const IDEA = '#6e7781'
const ALL = 'all'
const IDEAS = 'ideas'

type Pin = { lat: number; lon: number; label: string; color: string; title: string; sub: string; link: string | null; hotel?: boolean }

/** Mapa planu: punkty dni (kolor dnia, numer w kolejności), pomysły i hotele; trasa dnia w Mapach Google. */
export default function MapView({ trip }: { trip: TripDetails }) {
  const box = useRef<HTMLDivElement>(null)
  const map = useRef<L.Map | null>(null)
  const layer = useRef<L.LayerGroup | null>(null)
  const [day, setDay] = useState<string>(ALL)

  const pins: Pin[] = []
  trip.days.forEach((d, n) => {
    if (day !== ALL && day !== d) return
    const color = COLORS[n % COLORS.length]
    trip.planItems.filter(i => i.date === d).sort((a, b) => a.order - b.order).forEach((i, k) => {
      if (i.latitude == null || i.longitude == null) return
      pins.push({ lat: i.latitude, lon: i.longitude, label: String(k + 1), color, title: i.title, link: i.mapsLink,
        sub: `Dzień ${n + 1} · ${dayLabel(d)}${i.time ? ' · ' + timeText(i.time) : ''}${i.placeName && i.placeName !== i.title ? ' · ' + i.placeName : ''}` })
    })
  })
  if (day === ALL || day === IDEAS)
    trip.planItems.filter(i => i.date === null && i.latitude != null && i.longitude != null).forEach(i =>
      pins.push({ lat: i.latitude!, lon: i.longitude!, label: '?', color: IDEA, title: i.title, sub: 'Do zaplanowania', link: i.mapsLink }))
  const hotels = trip.hotels.filter(h => h.latitude != null && h.longitude != null &&
    (day === ALL || day === IDEAS || ((h.checkIn ?? '') <= day && day <= (h.checkOut ?? ''))))
  hotels.forEach(h => pins.push({ lat: h.latitude!, lon: h.longitude!, label: '🏨', color: '#24292f', title: h.name, hotel: true,
    sub: [h.checkIn && formatDate(h.checkIn), h.checkOut && formatDate(h.checkOut)].filter(Boolean).join(' – '), link: h.mapsLink }))

  const withoutPin = trip.planItems.filter(i => (day === ALL || (day === IDEAS ? i.date === null : i.date === day)) && i.latitude == null).length
  const route = trip.dayRoutes.find(r => r.date === day)
  const key = JSON.stringify(pins.map(p => [p.lat, p.lon, p.label, p.color, p.title]))

  useEffect(() => {
    if (!box.current || map.current) return
    map.current = L.map(box.current, { zoomControl: true, attributionControl: true })
    L.tileLayer('/api/tiles/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '© <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noreferrer">OpenStreetMap</a> · <a href="https://www.geoapify.com/" target="_blank" rel="noreferrer">Geoapify</a>',
    }).addTo(map.current)
    layer.current = L.layerGroup().addTo(map.current)
    map.current.setView([50, 15], 4)
    const resize = new ResizeObserver(() => map.current?.invalidateSize())
    resize.observe(box.current)
    return () => { resize.disconnect(); map.current?.remove(); map.current = null }
  }, [])

  useEffect(() => {
    const m = map.current, g = layer.current
    if (!m || !g) return
    g.clearLayers()
    for (const p of pins) {
      const icon = L.divIcon({ className: '', iconSize: [30, 30], iconAnchor: [15, 30], popupAnchor: [0, -28],
        html: `<span class="pin${p.hotel ? ' hotel' : ''}" style="--c:${p.color}"><b>${p.label}</b></span>` })
      // Treść dymka budowana z textContent – nazwy pochodzą od użytkownika i z internetu.
      const el = document.createElement('div')
      const t = el.appendChild(document.createElement('strong')); t.textContent = p.title
      const s = el.appendChild(document.createElement('div')); s.textContent = p.sub; s.className = 'muted small'
      if (p.link) { const a = el.appendChild(document.createElement('a')); a.href = p.link; a.target = '_blank'; a.rel = 'noreferrer'; a.textContent = 'Mapy Google ↗' }
      L.marker([p.lat, p.lon], { icon, title: p.title }).bindPopup(el).addTo(g)
    }
    // Jeden dzień: linia w kolejności punktów (orientacyjnie, w linii prostej).
    const dayPins = pins.filter(p => !p.hotel && p.label !== '?')
    if (day !== ALL && day !== IDEAS && dayPins.length > 1)
      L.polyline(dayPins.map(p => [p.lat, p.lon]), { color: dayPins[0].color, weight: 3, opacity: 0.7, dashArray: '6 6' }).addTo(g)
    // Kontener mógł dopiero dostać rozmiar (leniwe ładowanie) – bez tego widok liczy się dla złej wielkości.
    m.invalidateSize()
    if (pins.length > 0) m.fitBounds(L.latLngBounds(pins.map(p => [p.lat, p.lon])), { padding: [40, 40], maxZoom: 15, animate: false })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, day])

  return (
    <section className="map-view">
      <Field label="Pokaż na mapie">
        <select value={day} onChange={e => setDay(e.target.value)}>
          <option value={ALL}>Cały wyjazd</option>
          {trip.days.map((d, n) => <option key={d} value={d}>Dzień {n + 1} · {dayLabel(d)} ({formatDate(d)})</option>)}
          <option value={IDEAS}>Do zaplanowania</option>
        </select>
      </Field>
      {route && (
        <a className="button primary wide" href={route.link} target="_blank" rel="noreferrer">
          🧭 Trasa dnia w Mapach Google ({route.stops} przyst.)
        </a>
      )}
      {route && route.skipped > 0 && (
        <p className="muted small">Mapy Google przyjmą tylko 9 przystanków pośrednich – {route.skipped} ostatnich pominięto.</p>
      )}
      <div ref={box} className="map" role="region" aria-label="Mapa planu" />
      {pins.length === 0 && <p className="empty">Brak punktów z pinezką. Ustaw miejsce w punkcie planu („Miejsce – szukaj”).</p>}
      {withoutPin > 0 && <p className="muted small">{withoutPin} punkt(y) bez pinezki – nie ma ich na mapie.</p>}
      {day === ALL && trip.days.length > 0 && (
        <ul className="legend">
          {trip.days.map((d, n) => (
            <li key={d}><span className="dot" style={{ background: COLORS[n % COLORS.length] }} /> Dzień {n + 1} · {dayLabel(d)}</li>
          ))}
          <li><span className="dot" style={{ background: IDEA }} /> Do zaplanowania</li>
        </ul>
      )}
    </section>
  )
}
