import { StrictMode, useEffect, useRef, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { TripList } from './TripList'
import { TripView } from './TripView'
import './styles.css'

/** Prosty routing po #: „#/” – lista, „#/trip/{id}[/zakładka]” – szczegóły wyjazdu. */
function useHash() {
  const [hash, setHash] = useState(location.hash)
  const hashRef = useRef(location.hash)
  useEffect(() => {
    const onChange = () => {
      // Przewijamy na górę tylko przy zmianie widoku (lista ↔ wyjazd), nie przy zmianie zakładki.
      const view = (h: string) => h.split('/').slice(0, 3).join('/')
      if (view(location.hash) !== view(hashRef.current)) window.scrollTo(0, 0)
      hashRef.current = location.hash
      setHash(location.hash)
    }
    addEventListener('hashchange', onChange)
    return () => removeEventListener('hashchange', onChange)
  }, [])
  return hash
}

function App() {
  const trip = useHash().match(/^#\/trip\/([0-9a-f-]{36})(?:\/(\w+))?$/i)
  return trip ? <TripView key={trip[1]} id={trip[1]} tab={trip[2]} /> : <TripList />
}

createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>)
