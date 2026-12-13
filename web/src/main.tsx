import { StrictMode, useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { TripList } from './TripList'
import { TripView } from './TripView'
import './styles.css'

/** Prosty routing po #: „#/” – lista, „#/trip/{id}” – szczegóły wyjazdu. */
function useHash() {
  const [hash, setHash] = useState(location.hash)
  useEffect(() => {
    const onChange = () => { setHash(location.hash); window.scrollTo(0, 0) }
    addEventListener('hashchange', onChange)
    return () => removeEventListener('hashchange', onChange)
  }, [])
  return hash
}

function App() {
  const trip = useHash().match(/^#\/trip\/([0-9a-f-]{36})$/i)
  return trip ? <TripView key={trip[1]} id={trip[1]} /> : <TripList />
}

createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>)
