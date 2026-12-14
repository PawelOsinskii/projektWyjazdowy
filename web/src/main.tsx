import { StrictMode, useEffect, useRef, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { engine } from './api'
import { StatusBar } from './StatusBar'
import { TripList } from './TripList'
import { PrintView } from './Print'
import { PeopleView } from './PeopleView'
import { MessagesView } from './MessagesView'
import { ParticipantPanel } from './ParticipantPanel'
import { GuestView } from './GuestView'
import { AccountView } from './AccountView'
import { Login } from './Login'
import { checkAuth, useAuth } from './auth'
import { TripView } from './TripView'
import './styles.css'

/** Prosty routing po #: „#/” – lista, „#/trip/{id}[/zakładka]” – szczegóły wyjazdu. */
function useHash() {
  const [hash, setHash] = useState(location.hash)
  const hashRef = useRef(location.hash)
  useEffect(() => {
    const onChange = () => {
      // Przewijamy na górę tylko przy zmianie widoku (lista ↔ wyjazd), nie przy zmianie zakładki.
      const view = (h: string) => (h.startsWith('#/u/') ? h : h.split('/').slice(0, 3).join('/'))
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
  const hash = useHash()
  const trip = hash.match(/^#\/trip\/([0-9a-f-]{36})(?:\/(\w+))?$/i)
  // Panel uczestnika: osobny widok bez kolejki zmian organizatora.
  const panel = hash.match(/^#\/u\/([A-Za-z0-9_-]{20,64})(?:\/(t|o)\/([0-9a-f-]{36}))?$/i)
  if (panel) return <ParticipantPanel token={panel[1]} tripId={panel[2] === 't' ? panel[3] : undefined} otherId={panel[2] === 'o' ? panel[3] : undefined} />
  // Strona gościa: wspólny link z listą wyjazdów (bez logowania).
  const guest = hash.match(/^#\/g\/([A-Za-z0-9_-]{20,64})(?:\/t\/([0-9a-f-]{36}))?$/i)
  if (guest) return <GuestView token={guest[1]} tripId={guest[2]} />
  return <Organizer hash={hash} trip={trip} />
}

/** Część organizatora – tylko po zalogowaniu (bez sieci działa na danych zapisanych w telefonie). */
function Organizer({ hash, trip }: { hash: string; trip: RegExpMatchArray | null }) {
  const { state } = useAuth()
  useEffect(() => { void checkAuth() }, [])
  if (state === 'out' || state === 'setup') return <Login setup={state === 'setup'} />
  return <>
    <StatusBar />
    {trip && trip[2] === 'print' ? <PrintView key={trip[1]} id={trip[1]} />
      : trip ? <TripView key={trip[1]} id={trip[1]} tab={trip[2]} />
      : hash === '#/people' ? <PeopleView /> : hash === '#/messages' ? <MessagesView />
      : hash === '#/account' ? <AccountView /> : <TripList />}
  </>
}

// Wysyłanie kolejki zmian: po odzyskaniu sieci, po powrocie do aplikacji i co 30 s, gdy coś czeka.
void engine.init().then(() => engine.flush())
addEventListener('online', () => void engine.flush())
document.addEventListener('visibilitychange', () => { if (!document.hidden) void engine.flush() })
setInterval(() => { if (engine.status.pending > 0) void engine.flush() }, 30_000)

createRoot(document.getElementById('root')!).render(<StrictMode><App /></StrictMode>)
