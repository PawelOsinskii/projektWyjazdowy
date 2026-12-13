import { useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'

type Trip = { id: string; name: string; summary: { totalCost: number; costPerPayer: number } }

function App() {
  const [trips, setTrips] = useState<Trip[]>([])
  const [name, setName] = useState('')
  const [error, setError] = useState('')

  async function call(url: string, body?: object) {
    const r = await fetch(url, body && { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
    if (!r.ok) throw new Error()
    return r.json()
  }
  const run = (job: () => Promise<unknown>) =>
    job().then(() => call('/api/trips')).then(t => { setTrips(t); setError('') })
      .catch(() => setError('Brak połączenia z serwerem lub błędne dane.'))

  useEffect(() => { run(async () => {}) }, [])

  return <main>
    <h1>Wyjazdy</h1>
    <input value={name} onChange={e => setName(e.target.value)} placeholder="Nazwa wyjazdu" />
    <button onClick={() => run(async () => { await call('/api/trips', { name, organized: true, payers: 8, organizers: 2 }); setName('') })}>Dodaj</button>
    <p role="alert">{error}</p>
    {trips.map(t => <section key={t.id}>
      <h2>{t.name}</h2>
      <p>Koszty: {t.summary.totalCost} zł, na płacącego: {t.summary.costPerPayer} zł</p>
      <form onSubmit={e => {
        e.preventDefault()
        const f = e.currentTarget, d = new FormData(f)
        run(async () => { await call(`/api/trips/${t.id}/costs`, { name: d.get('n'), amount: Number(d.get('a')) }); f.reset() })
      }}>
        <input name="n" placeholder="Koszt" required /> <input name="a" type="number" step="0.01" min="0.01" placeholder="Kwota" required /> <button>Dodaj koszt</button>
      </form>
    </section>)}
  </main>
}

createRoot(document.getElementById('root')!).render(<App />)
