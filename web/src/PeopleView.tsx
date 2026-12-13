import { useEffect, useState } from 'react'
import { api } from './api'
import { dateValue, formatDate, today } from './format'
import type { DocumentKind, Person, PersonInput } from './types'
import { Field, FormError, useSubmit } from './ui'
import { PersonLink } from './PersonLink'

const kindName: Record<DocumentKind, string> = { idCard: 'Dowód osobisty', passport: 'Paszport' }

/** Ważność dokumentu: wygasł / wygasa w ciągu 6 miesięcy / ok. */
function expiryClass(d: string | null) {
  if (!d) return ''
  const t = today()
  const soon = new Date(); soon.setMonth(soon.getMonth() + 6)
  return d < t ? 'error' : d < soon.toISOString().slice(0, 10) ? 'warn' : ''
}

/** Ekran „Osoby”: baza uczestników organizatora (dane do odprawy). */
export function PeopleView() {
  const [people, setPeople] = useState<Person[]>(api.cachedPeople())
  const [query, setQuery] = useState('')
  const [editing, setEditing] = useState<string | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)

  useEffect(() => {
    api.people().then(setPeople, e => setLoadError(e instanceof Error ? e.message : 'Nie udało się wczytać osób.'))
  }, [])

  const q = query.trim().toLowerCase()
  const shown = q ? people.filter(p => p.fullName.toLowerCase().includes(q)) : people

  return (
    <main>
      <header className="bar">
        <h1>Osoby</h1>
        {editing !== 'new' && <button className="primary" onClick={() => setEditing('new')}>+ Nowa osoba</button>}
      </header>
      <MainNav current="people" />
      {loadError && <p className="error small">{loadError}{people.length > 0 && ' Pokazuję ostatnio pobraną listę.'}</p>}
      {editing === 'new' && <PersonForm onSaved={l => { setPeople(l); setEditing(null) }} onClose={() => setEditing(null)} />}

      {people.length > 5 && (
        <input className="search" type="search" placeholder="Szukaj osoby…" value={query} onChange={e => setQuery(e.target.value)} />
      )}
      {people.length === 0 && !loadError && <p className="empty">Brak osób. Dodaj pierwszą albo dodaj uczestnika do wyjazdu – trafi tu sam.</p>}
      <ul className="list">
        {shown.map(p => (
          <li key={p.id}>
            {editing === p.id
              ? <PersonForm person={p} onSaved={l => { setPeople(l); setEditing(null) }} onClose={() => setEditing(null)} />
              : (
                <div className="card"><button className="item plain person-row" onClick={() => setEditing(p.id)} aria-label={`Edytuj: ${p.fullName}`}>
                  <strong>{p.fullName}</strong>
                  <span className="muted small block">
                    {[p.birthDate && `ur. ${formatDate(p.birthDate)}`, p.phone, p.hasPesel && 'PESEL ✓'].filter(Boolean).join(' · ') || 'brak danych do odprawy'}
                  </span>
                  {p.documents.map(d => (
                    <span key={d.id} className={`small block ${expiryClass(d.expiresOn)}`}>
                      📄 {kindName[d.kind]}{d.expiresOn ? ` – ważny do ${formatDate(d.expiresOn)}` : ''}{!d.hasNumber && ' (bez numeru)'}
                    </span>
                  ))}
                  {p.trips.length > 0 && <span className="muted small block">✈ {p.trips.map(t => t.name).join(', ')}</span>}
                </button></div>
              )}
          </li>
        ))}
      </ul>
    </main>
  )
}

/** Przełącznik „Wyjazdy / Osoby” na ekranach głównych. */
export function MainNav({ current }: { current: 'trips' | 'people' | 'messages' | 'account' }) {
  const [unread, setUnread] = useState(0)
  useEffect(() => { api.messages().then(l => setUnread(l.filter(m => !m.read).length), () => {}) }, [])
  return (
    <nav className="segmented main-nav" aria-label="Widok">
      <a href="#/" className={current === 'trips' ? 'active' : ''}>Wyjazdy</a>
      <a href="#/people" className={current === 'people' ? 'active' : ''}>Osoby</a>
      <a href="#/messages" className={current === 'messages' ? 'active' : ''}>
        Wiadomości{unread > 0 && <span className="count-badge">{unread}</span>}
      </a>
      <a href="#/account" className={'nav-icon' + (current === 'account' ? ' active' : '')} aria-label="Konto" title="Konto">⚙️</a>
    </nav>
  )
}

type DocRow = { id: string | null; kind: DocumentKind; number: string; expiresOn: string; saved: boolean; hasNumber: boolean }

function PersonForm({ person, onSaved, onClose }: { person?: Person; onSaved: (l: Person[]) => void; onClose: () => void }) {
  const [first, setFirst] = useState(person?.firstName ?? '')
  const [last, setLast] = useState(person?.lastName ?? '')
  const [birth, setBirth] = useState(person?.birthDate ?? '')
  const [phone, setPhone] = useState(person?.phone ?? '')
  const [note, setNote] = useState(person?.note ?? '')
  const [pesel, setPesel] = useState('')
  // Dane wrażliwe istniejącej osoby są ukryte, dopóki ich nie odsłonisz („Pokaż”); nowa osoba – od razu do wpisania.
  const [revealed, setRevealed] = useState(!person)
  const [docs, setDocs] = useState<DocRow[]>((person?.documents ?? []).map(d =>
    ({ id: d.id, kind: d.kind, number: '', expiresOn: d.expiresOn ?? '', saved: true, hasNumber: d.hasNumber })))
  const s = useSubmit()
  const reveal = useSubmit()
  const del = useSubmit()
  const setDoc = (i: number, patch: Partial<DocRow>) => setDocs(ds => ds.map((d, j) => (j === i ? { ...d, ...patch } : d)))

  const show = () => reveal.run(async () => {
    const secret = await api.personSecret(person!.id)
    setPesel(secret.pesel)
    setDocs(ds => ds.map(d => ({ ...d, number: secret.documents.find(x => x.id === d.id)?.number ?? d.number })))
    setRevealed(true)
  })

  const input = (): PersonInput => ({
    firstName: first, lastName: last, birthDate: dateValue(birth), phone, note,
    pesel: revealed ? pesel : null,
    documents: docs.map(d => ({ id: d.id, kind: d.kind, expiresOn: dateValue(d.expiresOn),
      number: revealed || !d.saved ? d.number : null })),
  })

  return (
    <form className="card form" onSubmit={e => { e.preventDefault(); s.run(async () => onSaved(await api.savePerson(person?.id, input()))) }}>
      <h2>{person ? 'Edycja osoby' : 'Nowa osoba'}</h2>
      <div className="grid2">
        <Field label="Imię" error={s.field('firstName')}>
          <input value={first} onChange={e => setFirst(e.target.value)} required autoFocus={!person} autoComplete="off" />
        </Field>
        <Field label="Nazwisko" error={s.field('lastName')}>
          <input value={last} onChange={e => setLast(e.target.value)} autoComplete="off" />
        </Field>
      </div>
      <div className="grid2">
        <Field label="Data urodzenia" error={s.field('birthDate')} hint="uzupełni się z PESEL-u">
          <input type="date" value={birth} onChange={e => setBirth(e.target.value)} />
        </Field>
        <Field label="Telefon" error={s.field('phone')}>
          <input type="tel" value={phone} onChange={e => setPhone(e.target.value)} placeholder="+48 …" maxLength={30} />
        </Field>
      </div>

      <fieldset className="field sensitive">
        <legend className="label">Dane do odprawy 🔒</legend>
        {!revealed && (
          <button type="button" className="small-button" disabled={reveal.busy} onClick={show}>
            {reveal.busy ? 'Wczytywanie…' : '👁 Pokaż PESEL i numery dokumentów'}
          </button>
        )}
        <FormError error={reveal.error} />
        <Field label="PESEL" error={s.field('pesel')}>
          {revealed
            ? <input inputMode="numeric" value={pesel} onChange={e => setPesel(e.target.value.replace(/\D/g, ''))} maxLength={11} autoComplete="off" />
            : <input disabled value={person?.hasPesel ? '•••••••••••' : ''} placeholder="brak" />}
        </Field>
        {docs.map((d, i) => (
          <div key={d.id ?? i} className="doc-row">
            <select value={d.kind} onChange={e => setDoc(i, { kind: e.target.value as DocumentKind })} aria-label="Rodzaj dokumentu">
              <option value="idCard">Dowód osobisty</option>
              <option value="passport">Paszport</option>
            </select>
            {revealed || !d.saved
              ? <input value={d.number} onChange={e => setDoc(i, { number: e.target.value.toUpperCase() })} placeholder="Numer" maxLength={30} aria-label="Numer dokumentu" autoComplete="off" />
              : <input disabled value={d.hasNumber ? '•••••••••' : ''} placeholder="bez numeru" aria-label="Numer dokumentu" />}
            <input type="date" value={d.expiresOn} onChange={e => setDoc(i, { expiresOn: e.target.value })} aria-label="Ważny do" title="Ważny do" />
            <button type="button" className="icon danger" aria-label="Usuń dokument" onClick={() => setDocs(ds => ds.filter((_, j) => j !== i))}>×</button>
          </div>
        ))}
        {s.field('documents') && <span className="field-error">{s.field('documents')}</span>}
        <button type="button" className="link-button small" onClick={() =>
          setDocs(ds => [...ds, { id: null, kind: ds.some(x => x.kind === 'idCard') ? 'passport' : 'idCard', number: '', expiresOn: '', saved: false, hasNumber: false }])}>
          + Dodaj dokument
        </button>
        <p className="hint">PESEL i numery są szyfrowane i nigdy nie trafiają na WhatsAppa, do wydruku ani do panelu uczestnika.</p>
      </fieldset>

      <Field label="Notatka" error={s.field('note')}>
        <input value={note} onChange={e => setNote(e.target.value)} maxLength={500} />
      </Field>
      {person && person.trips.length > 0 && (
        <p className="muted small">Wyjazdy: {person.trips.map(t => t.name).join(', ')}</p>
      )}
      {person && <>
        <span className="label">Panel uczestnika (osobisty link)</span>
        <PersonLink personId={person.id} firstName={person.firstName} phone={person.phone} />
      </>}
      <FormError error={s.error ?? del.error} />
      <div className="actions">
        {person && (
          <button type="button" className="danger" disabled={del.busy}
            onClick={() => confirm(`Usunąć ${person.fullName} z bazy razem z danymi do odprawy? Tego nie da się cofnąć.`) &&
              del.run(async () => onSaved(await api.deletePerson(person.id)))}>Usuń</button>
        )}
        <span className="grow" />
        <button type="button" onClick={onClose}>Anuluj</button>
        <button className="primary" disabled={s.busy}>{s.busy ? 'Zapisywanie…' : 'Zapisz'}</button>
      </div>
    </form>
  )
}
