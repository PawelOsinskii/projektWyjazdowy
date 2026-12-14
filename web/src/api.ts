import { RequestError, SyncEngine, type NewOp } from './offline/engine'
import { fetchHttp, LazyStore } from './offline/http'
import { problem } from './offline/problem'
import type { Request } from './offline/ops'
import { uuid } from './offline/uuid'
import type { Category, CostInput, FlightFields, HotelFields, Place, PlanItemFields, TripDetails, TripInput, NearbySetup, NearbyResult, ImportDone, ImportPreview, Insurance, BookingInput, Person, PersonInput, PersonSecret, Panel, Organizer, MessageItem, PricePreview, GuestPage, GuestInfoInput, TripImport, ImportChoice, ImportRef, WikiSummary, WeatherInfo, GuestTripDetails } from './types'

/** Błąd do pokazania użytkownikowi: komunikat ogólny + błędy przy konkretnych polach. */
export class ApiError extends Error {
  constructor(message: string, public fields: Record<string, string> = {}) {
    super(message)
  }
}

/** Jedna kolejka zmian i dane offline dla całej aplikacji. */
export const engine = new SyncEngine(new LazyStore(), fetchHttp)

async function mutate(op: NewOp) {
  try {
    await engine.mutate(op)
  } catch (e) {
    if (e instanceof RequestError) throw new ApiError(e.problem.message, e.problem.fields)
    throw e
  }
}

/** Zmiana w wyjeździe; zwraca widok po zmianie (z serwera albo podgląd, gdy zmiana czeka w kolejce). */
async function tripChange(tripId: string, op: Omit<NewOp, 'tripId'>): Promise<TripDetails> {
  await mutate({ ...op, tripId })
  const view = await engine.tripView(tripId)
  if (!view) throw new ApiError('Nie znaleziono wyjazdu – mógł zostać usunięty.')
  return view
}

/** Tylko z siecią (usługi zewnętrzne). */
async function online<T>(req: Request, offline = 'Brak internetu – wpisz dane ręcznie.'): Promise<T> {
  const r = await fetchHttp(req)
  if (r.kind === 'network') throw new ApiError(offline)
  if (r.kind === 'error') { const p = problem(r.status, r.data); throw new ApiError(p.message, p.fields) }
  return r.data as T
}

/** Wgranie pliku (karta pokładowa) – surowa zawartość w treści żądania; tylko z internetem. */
async function upload<T>(url: string, file: File, method: 'PUT' | 'POST' = 'PUT'): Promise<T> {
  if (file.size > 5 * 1024 * 1024) throw new ApiError('Plik jest za duży – najwyżej 5 MB.')
  let r: Response
  try {
    r = await fetch(url, { method, body: file, headers: { 'Content-Type': file.type || 'application/octet-stream' } })
  } catch {
    throw new ApiError('Wgranie pliku wymaga internetu.')
  }
  const data = await r.json().catch(() => null)
  if (!r.ok) { const p = problem(r.status, data); throw new ApiError(p.message, p.fields) }
  return data as T
}

/** Panel po zmianie – zapamiętany jak przy wczytaniu (do otwarcia bez internetu). */
async function panelSaved(token: string, call: Promise<Panel>): Promise<Panel> {
  const data = await call
  localStorage.setItem(`wyjazdy.panel.${token}`, JSON.stringify(data))
  return data
}

const label = (what: string, name?: string | null) => (name?.trim() ? `${what} „${name.trim()}”` : what)

const PEOPLE_KEY = 'wyjazdy.people'
const NO_NET = 'Brak internetu – pokazuję ostatnio pobrane dane.'

export const api = {
  createTrip: async (b: TripInput) => {
    const id = uuid()
    await mutate({ kind: 'createTrip', tripId: id, targetId: id, body: b, label: label('Nowy wyjazd', b.name) })
    return (await engine.tripView(id))!
  },
  /** „Sprawdź cenę” – przelicza serwer, niczego nie zapisuje. */
  pricePreview: (tripId: string, price: number, overrideIndividual: boolean) =>
    online<PricePreview>({ method: 'POST', url: `/api/trips/${tripId}/price/preview`, body: { price, overrideIndividual } },
      'Sprawdzanie ceny wymaga internetu.'),
  setPriceForAll: (tripId: string, price: number, overrideIndividual: boolean) =>
    tripChange(tripId, { kind: 'setPrice', targetId: tripId, body: { price, overrideIndividual }, label: 'Cena dla wszystkich' }),
  updateTrip: (id: string, b: TripInput) =>
    tripChange(id, { kind: 'updateTrip', targetId: id, body: b, label: label('Ustawienia wyjazdu', b.name) }),
  deleteTrip: (id: string) => mutate({ kind: 'deleteTrip', tripId: id, targetId: id, label: 'Usunięcie wyjazdu' }),

  addCategory: async (name: string): Promise<Category[]> => {
    await mutate({ kind: 'addCategory', tripId: null, targetId: uuid(), body: { name }, label: label('Rodzaj kosztu', name) })
    return engine.categoriesView()
  },
  deleteCategory: async (id: string): Promise<Category[]> => {
    await mutate({ kind: 'deleteCategory', tripId: null, targetId: id, label: 'Usunięcie rodzaju kosztu' })
    return engine.categoriesView()
  },

  saveCost: (tripId: string, costId: string | undefined, b: CostInput) =>
    tripChange(tripId, { kind: 'saveCost', targetId: costId ?? uuid(), isNew: !costId, body: b, label: label('Koszt', b.name) }),
  deleteCost: (tripId: string, costId: string) =>
    tripChange(tripId, { kind: 'deleteCost', targetId: costId, label: 'Usunięcie kosztu' }),
  /** amountPln – wymagane przy koszcie w obcej walucie (ile pobrało z karty). */
  addCostPayment: (tripId: string, costId: string, b: { amount: number; paidOn: string; amountPln?: number }) =>
    tripChange(tripId, { kind: 'addCostPayment', targetId: uuid(), parentId: costId, body: b, label: 'Wpłata na koszt' }),
  payCostRest: (tripId: string, costId: string, paidOn: string, amountPln?: number) =>
    tripChange(tripId, { kind: 'payCostRest', targetId: uuid(), parentId: costId, body: { paidOn, amountPln }, label: 'Opłacenie kosztu w całości' }),
  setCostPaymentDate: (tripId: string, costId: string, paymentId: string, paidOn: string, amountPln?: number) =>
    tripChange(tripId, { kind: 'setCostPaymentDate', targetId: paymentId, parentId: costId, body: { paidOn, amountPln }, label: 'Zmiana wpłaty na koszt' }),
  deleteCostPayment: (tripId: string, costId: string, paymentId: string) =>
    tripChange(tripId, { kind: 'deleteCostPayment', targetId: paymentId, parentId: costId, label: 'Usunięcie wpłaty na koszt' }),

  saveParticipant: (tripId: string, id: string | undefined,
    b: { fullName: string; amountDue: number | null; flightIds?: string[]; insurancePolicy?: string; personId?: string | null; organizer?: boolean; bookingCode?: string | null }) =>
    tripChange(tripId, { kind: 'saveParticipant', targetId: id ?? uuid(), isNew: !id, body: b, label: label('Uczestnik', b.fullName) }),
  deleteParticipant: (tripId: string, id: string) =>
    tripChange(tripId, { kind: 'deleteParticipant', targetId: id, label: 'Usunięcie uczestnika' }),
  addPayment: (tripId: string, id: string, b: { amount: number; paidOn: string }) =>
    tripChange(tripId, { kind: 'addPayment', targetId: uuid(), parentId: id, body: b, label: 'Wpłata' }),
  payParticipantRest: (tripId: string, id: string, paidOn: string) =>
    tripChange(tripId, { kind: 'payParticipantRest', targetId: uuid(), parentId: id, body: { paidOn }, label: 'Opłacenie w całości' }),
  setPaymentDate: (tripId: string, id: string, paymentId: string, paidOn: string) =>
    tripChange(tripId, { kind: 'setPaymentDate', targetId: paymentId, parentId: id, body: { paidOn }, label: 'Data wpłaty' }),
  deletePayment: (tripId: string, id: string, paymentId: string) =>
    tripChange(tripId, { kind: 'deletePayment', targetId: paymentId, parentId: id, label: 'Usunięcie wpłaty' }),

  saveBooking: (tripId: string, id: string | undefined, b: BookingInput) =>
    tripChange(tripId, { kind: 'saveBooking', targetId: id ?? uuid(), isNew: !id, body: b, label: label('Rezerwacja', b.code) }),
  deleteBooking: (tripId: string, id: string) =>
    tripChange(tripId, { kind: 'deleteBooking', targetId: id, label: 'Usunięcie rezerwacji' }),
  setInsurance: (tripId: string, b: Insurance) =>
    tripChange(tripId, { kind: 'setInsurance', targetId: tripId, body: b, label: 'Ubezpieczenie' }),
  saveFlight: (tripId: string, id: string | undefined, b: FlightFields) =>
    tripChange(tripId, { kind: 'saveFlight', targetId: id ?? uuid(), isNew: !id, body: b, label: label('Lot', b.number) }),
  assignAllFlights: (tripId: string) =>
    tripChange(tripId, { kind: 'assignAllFlights', targetId: tripId, label: 'Wszyscy na wszystkich lotach' }),
  deleteFlight: (tripId: string, id: string) =>
    tripChange(tripId, { kind: 'deleteFlight', targetId: id, label: 'Usunięcie lotu' }),
  lookupFlight: (number: string, date: string | null) =>
    online<FlightFields[]>({ method: 'POST', url: '/api/flights/lookup', body: { number, date } }),

  saveHotel: (tripId: string, id: string | undefined, b: HotelFields) =>
    tripChange(tripId, { kind: 'saveHotel', targetId: id ?? uuid(), isNew: !id, body: b, label: label('Hotel', b.name) }),
  deleteHotel: (tripId: string, id: string) =>
    tripChange(tripId, { kind: 'deleteHotel', targetId: id, label: 'Usunięcie hotelu' }),
  savePlanItem: (tripId: string, id: string | undefined, b: PlanItemFields) =>
    tripChange(tripId, { kind: 'savePlanItem', targetId: id ?? uuid(), isNew: !id, body: b, label: label('Punkt planu', b.title) }),
  deletePlanItem: (tripId: string, id: string) =>
    tripChange(tripId, { kind: 'deletePlanItem', targetId: id, label: 'Usunięcie punktu planu' }),
  movePlanItem: (tripId: string, id: string, delta: -1 | 1) =>
    tripChange(tripId, { kind: 'movePlanItem', targetId: id, body: { delta }, label: 'Kolejność planu' }),

  nearbySetup: (tripId: string, day: string | null) =>
    online<NearbySetup>({ method: 'GET', url: `/api/trips/${tripId}/nearby${day ? `?day=${day}` : ''}` }, 'Wyszukiwanie atrakcji wymaga internetu.'),
  nearby: (tripId: string, b: { latitude: number; longitude: number; radiusKm: number; kinds: string[] }) =>
    online<NearbyResult[]>({ method: 'POST', url: `/api/trips/${tripId}/nearby`, body: b }, 'Wyszukiwanie atrakcji wymaga internetu.'),

  tripImportPrompt: (tripId: string) =>
    online<{ text: string }>({ method: 'POST', url: `/api/trips/${tripId}/import/prompt` }, 'Przygotowanie promptu wymaga internetu.'),
  tripImportPreview: (tripId: string, text: string) =>
    online<TripImport>({ method: 'POST', url: `/api/trips/${tripId}/import/preview`, body: { text } }, 'Podgląd importu wymaga internetu.'),
  /**
   * Zapis zaznaczonych pozycji zwykłymi zmianami z kolejki (po kolei: loty, uczestnicy z wpłatami, hotele z pokojami,
   * koszty z wpłatami) – Id nadaje przeglądarka, więc uczestnicy i pokoje wskazują na loty i osoby z tego samego importu.
   */
  applyTripImport: async (tripId: string, data: TripImport, choice: ImportChoice, paidOn: string) => {
    const flightIds = new Map<number, string>()
    const participantIds = new Map<number, string>()
    const resolve = (refs: ImportRef[], ids: Map<number, string>) =>
      refs.map(r => r.existingId ?? (r.index !== null ? ids.get(r.index) : undefined)).filter((x): x is string => !!x)
    for (const i of choice.flights) {
      const { exists: _, ...f } = data.flights[i]
      const id = uuid(); flightIds.set(i, id)
      await mutate({ kind: 'saveFlight', tripId, targetId: id, isNew: true, body: f, label: label('Lot', f.number) })
    }
    for (const i of choice.participants) {
      const p = data.participants[i]
      const id = uuid(); participantIds.set(i, id)
      await mutate({ kind: 'saveParticipant', tripId, targetId: id, isNew: true, label: label('Uczestnik', p.fullName),
        body: { fullName: p.fullName, amountDue: p.organizer ? null : p.amountDue, flightIds: resolve(p.flights, flightIds),
          personId: p.personId, organizer: p.organizer, bookingCode: p.bookingCode } })
      for (const pay of p.payments)
        await mutate({ kind: 'addPayment', tripId, targetId: uuid(), parentId: id, body: { amount: pay.amount, paidOn: pay.paidOn ?? paidOn }, label: 'Wpłata' })
    }
    for (const i of choice.hotels) {
      const h = data.hotels[i]
      const body: HotelFields = { name: h.name, address: h.address, city: h.city, checkIn: h.checkIn, checkOut: h.checkOut,
        latitude: null, longitude: null, mapsUrl: null, price: h.rooms.length ? null : h.price, currency: h.currency,
        rooms: h.rooms.map(r => ({ id: uuid(), name: r.name, beds: r.beds, description: r.description, price: r.price,
          participantIds: resolve(r.people, participantIds) })) }
      await mutate({ kind: 'saveHotel', tripId, targetId: uuid(), isNew: true, body, label: label('Hotel', h.name) })
    }
    for (const i of choice.costs) {
      const c = data.costs[i]
      const id = uuid()
      await mutate({ kind: 'saveCost', tripId, targetId: id, isNew: true, label: label('Koszt', c.name),
        body: { categoryId: c.categoryId, name: c.name, amount: c.amount, currency: c.currency, perPerson: c.perPerson, dueDate: c.dueDate, autoPay: false } })
      for (const pay of c.payments)
        await mutate({ kind: 'addCostPayment', tripId, targetId: uuid(), parentId: id, label: 'Wpłata na koszt',
          body: { amount: pay.amount, paidOn: pay.paidOn ?? paidOn, ...(pay.amountPln !== null ? { amountPln: pay.amountPln } : {}) } })
    }
    const view = await engine.tripView(tripId)
    if (!view) throw new ApiError('Nie znaleziono wyjazdu – mógł zostać usunięty.')
    return view
  },

  wikiSummary: (lang: string, title: string) =>
    online<WikiSummary>({ method: 'GET', url: `/api/wiki/summary?lang=${encodeURIComponent(lang)}&title=${encodeURIComponent(title)}` },
      'Opis z Wikipedii wymaga internetu.'),
  planPrompt: (tripId: string, wishes: string) =>
    online<{ text: string }>({ method: 'POST', url: `/api/trips/${tripId}/plan/prompt`, body: { wishes } }, 'Przygotowanie promptu wymaga internetu.'),
  importPreview: (tripId: string, text: string) =>
    online<ImportPreview>({ method: 'POST', url: `/api/trips/${tripId}/plan/import/preview`, body: { text } }, 'Import planu wymaga internetu.'),
  /** Po imporcie odświeża wyjazd w pamięci offline (inaczej widok wróciłby do starej wersji). */
  // --- Odprawy i karty pokładowe (organizator) ---
  markCheckIn: (tripId: string, flightId: string, participantId: string) =>
    tripChange(tripId, { kind: 'markCheckIn', targetId: flightId, parentId: participantId, label: 'Odprawa zrobiona' }),
  undoCheckIn: (tripId: string, flightId: string, participantId: string) =>
    tripChange(tripId, { kind: 'undoCheckIn', targetId: flightId, parentId: participantId, label: 'Cofnięcie odprawy' }),
  markAllCheckIns: (tripId: string, flightId: string) =>
    tripChange(tripId, { kind: 'markAllCheckIns', targetId: flightId, label: 'Wszyscy odprawieni' }),
  ticketUrl: (tripId: string, id: string) => `/api/trips/${tripId}/tickets/${id}`,
  panelTicketUrl: (token: string, tripId: string, id: string) => `/api/panel/${token}/trips/${tripId}/tickets/${id}`,
  addTicket: async (tripId: string, title: string, participantId: string | null, file: File) => {
    const q = new URLSearchParams({ title, ...(participantId ? { participantId } : {}) })
    await upload(`/api/trips/${tripId}/tickets?${q}`, file, 'POST')
    await engine.refreshTrip(tripId)
    return (await engine.tripView(tripId))!
  },
  deleteTicket: async (tripId: string, id: string) => {
    await online<TripDetails>({ method: 'DELETE', url: api.ticketUrl(tripId, id) }, 'Usunięcie biletu wymaga internetu.')
    await engine.refreshTrip(tripId)
    return (await engine.tripView(tripId))!
  },
  passUrl: (tripId: string, flightId: string, participantId: string) =>
    `/api/trips/${tripId}/flights/${flightId}/check-ins/${participantId}/pass`,
  uploadPass: async (tripId: string, flightId: string, participantId: string, file: File) => {
    await upload(api.passUrl(tripId, flightId, participantId), file)
    await engine.refreshTrip(tripId)
    return (await engine.tripView(tripId))!
  },
  deletePass: async (tripId: string, flightId: string, participantId: string) => {
    await online<TripDetails>({ method: 'DELETE', url: api.passUrl(tripId, flightId, participantId) }, 'Usunięcie karty wymaga internetu.')
    await engine.refreshTrip(tripId)
    return (await engine.tripView(tripId))!
  },

  importPlan: async (tripId: string, text: string, replace: boolean, pins: boolean) => {
    const done = await online<ImportDone>({ method: 'POST', url: `/api/trips/${tripId}/plan/import`, body: { text, replace, pins } },
      'Import planu wymaga internetu.')
    await engine.refreshTrip(tripId)
    return done
  },

  /** Kurs wpisany ręcznie – działa też bez sieci (kolejka). */
  setRate: (tripId: string, code: string, rate: number) =>
    tripChange(tripId, { kind: 'setRate', targetId: code, body: { rate }, label: `Kurs ${code}` }),
  deleteRate: (tripId: string, code: string) =>
    tripChange(tripId, { kind: 'deleteRate', targetId: code, label: `Usunięcie kursu ${code}` }),
  /** Kursy z NBP (codes puste – wszystkie użyte); wymaga internetu. */
  nbpRates: async (tripId: string, codes: string[] = []) => {
    await online<TripDetails>({ method: 'POST', url: `/api/trips/${tripId}/rates/nbp`, body: { codes } }, 'Pobranie kursów z NBP wymaga internetu.')
    await engine.refreshTrip(tripId)
    return (await engine.tripView(tripId))!
  },

  // --- Baza osób: tylko z internetem; lista (bez danych wrażliwych) zapamiętana do podpowiedzi offline ---
  people: async () => {
    const list = await online<Person[]>({ method: 'GET', url: '/api/people' }, 'Baza osób wymaga internetu.')
    localStorage.setItem(PEOPLE_KEY, JSON.stringify(list))
    return list
  },
  cachedPeople: (): Person[] => { try { return JSON.parse(localStorage.getItem(PEOPLE_KEY) ?? '[]') } catch { return [] } },
  savePerson: async (id: string | undefined, b: PersonInput) => {
    const list = await online<Person[]>(id ? { method: 'PUT', url: `/api/people/${id}`, body: b }
      : { method: 'POST', url: '/api/people', body: { ...b, id: uuid() } }, 'Zapis osoby wymaga internetu.')
    localStorage.setItem(PEOPLE_KEY, JSON.stringify(list))
    return list
  },
  deletePerson: async (id: string) => {
    const list = await online<Person[]>({ method: 'DELETE', url: `/api/people/${id}` }, 'Usunięcie osoby wymaga internetu.')
    localStorage.setItem(PEOPLE_KEY, JSON.stringify(list))
    return list
  },
  /** PESEL i numery dokumentów – tylko na żądanie, nigdzie nie zapisywane w przeglądarce. */
  personSecret: (id: string) => online<PersonSecret>({ method: 'GET', url: `/api/people/${id}/secret` }, 'Pokazanie danych wymaga internetu.'),

  // --- Osobisty link i panel uczestnika ---
  personLink: (id: string) => online<{ token: string }>({ method: 'GET', url: `/api/people/${id}/link` }, 'Link wymaga internetu.'),
  renewPersonLink: (id: string) => online<{ token: string }>({ method: 'POST', url: `/api/people/${id}/link` }, 'Nowy link wymaga internetu.'),
  /** Panel uczestnika – ostatnio pobrany zapamiętany w przeglądarce (do otwarcia bez internetu). */
  panel: async (token: string): Promise<{ data: Panel; offline: boolean }> => {
    const key = `wyjazdy.panel.${token}`
    try {
      const data = await online<Panel>({ method: 'GET', url: `/api/panel/${token}` }, NO_NET)
      localStorage.setItem(key, JSON.stringify(data))
      return { data, offline: false }
    } catch (e) {
      const noNet = e instanceof ApiError && e.message === NO_NET
      const cached = localStorage.getItem(key)
      if (noNet && cached) return { data: JSON.parse(cached), offline: true }
      if (!noNet) localStorage.removeItem(key)              // link nieaktywny – nie pokazujemy starych danych
      throw e
    }
  },
  // Odprawa i karta pokładowa w panelu uczestnika (tylko z internetem); odpowiedź – świeży panel.
  panelPassUrl: (token: string, tripId: string, flightId: string) => `/api/panel/${token}/trips/${tripId}/flights/${flightId}/pass`,
  panelCheckIn: (token: string, tripId: string, flightId: string, done: boolean) =>
    panelSaved(token, online<Panel>({ method: done ? 'POST' : 'DELETE', url: `/api/panel/${token}/trips/${tripId}/flights/${flightId}/check-in` },
      'Zapis odprawy wymaga internetu.')),
  panelUploadPass: (token: string, tripId: string, flightId: string, file: File) =>
    panelSaved(token, upload<Panel>(api.panelPassUrl(token, tripId, flightId), file)),
  panelDeletePass: (token: string, tripId: string, flightId: string) =>
    panelSaved(token, online<Panel>({ method: 'DELETE', url: api.panelPassUrl(token, tripId, flightId) }, 'Usunięcie karty wymaga internetu.')),
  sendPanelMessage: (token: string, text: string, tripId: string | null) =>
    online<void>({ method: 'POST', url: `/api/panel/${token}/messages`, body: { text, tripId } }, 'Wysłanie wiadomości wymaga internetu.'),
  organizer: () => online<Organizer>({ method: 'GET', url: '/api/organizer' }),
  guestLink: (renew = false) =>
    online<{ token: string }>({ method: renew ? 'POST' : 'GET', url: '/api/guest-link' }, 'Link gościa wymaga internetu.'),
  guestPage: (token: string) => online<GuestPage>({ method: 'GET', url: `/api/guest/${token}` }, 'Brak internetu – spróbuj za chwilę.'),
  guestTrip: (token: string, tripId: string) =>
    online<GuestTripDetails>({ method: 'GET', url: `/api/guest/${token}/trips/${tripId}` }, 'Brak internetu – spróbuj za chwilę.'),
  guestWeather: (token: string, tripId: string) =>
    online<WeatherInfo>({ method: 'GET', url: `/api/guest/${token}/trips/${tripId}/weather` }, 'Pogoda wymaga internetu.'),
  panelOtherTrip: (token: string, tripId: string) =>
    online<GuestTripDetails>({ method: 'GET', url: `/api/panel/${token}/other/${tripId}` }, 'Brak internetu – spróbuj za chwilę.'),
  setTheme: (tripId: string, theme: string | null) =>
    tripChange(tripId, { kind: 'setTheme', targetId: tripId, body: { theme }, label: 'Motyw wyjazdu' }),
  setMeeting: (tripId: string, b: { place: string; date: string | null; time: string | null; note: string }) =>
    tripChange(tripId, { kind: 'setMeeting', targetId: tripId, body: b, label: 'Zbiórka' }),
  setPacking: (tripId: string, text: string) =>
    tripChange(tripId, { kind: 'setPacking', targetId: tripId, body: { text }, label: 'Co zabrać' }),
  addAnnouncement: (tripId: string, text: string) =>
    tripChange(tripId, { kind: 'addAnnouncement', targetId: uuid(), body: { text }, label: 'Ogłoszenie' }),
  deleteAnnouncement: (tripId: string, id: string) =>
    tripChange(tripId, { kind: 'deleteAnnouncement', targetId: id, label: 'Usunięcie ogłoszenia' }),
  setGuestInfo: (tripId: string, b: GuestInfoInput) =>
    tripChange(tripId, { kind: 'setGuests', targetId: tripId, body: b, label: 'Udostępnianie' }),
  saveOrganizer: (b: { name: string; phone: string }) =>
    online<Organizer>({ method: 'PUT', url: '/api/organizer', body: b }, 'Zapis wymaga internetu.'),
  messages: () => online<MessageItem[]>({ method: 'GET', url: '/api/messages' }, 'Wiadomości wymagają internetu.'),
  readMessage: (id: string) => online<MessageItem[]>({ method: 'POST', url: `/api/messages/${id}/read` }, 'Wymaga internetu.'),
  deleteMessage: (id: string) => online<MessageItem[]>({ method: 'DELETE', url: `/api/messages/${id}` }, 'Wymaga internetu.'),

  searchPlaces: (query: string) => online<Place[]>({ method: 'POST', url: '/api/places/search', body: { query } }),

  /** Lista „do opłacenia” do skopiowania (tylko z internetem – terminy liczy serwer na dziś). */
  toPayText: (tripId: string) => online<{ text: string }>({ method: 'GET', url: `/api/trips/${tripId}/to-pay/text` }),
  toPayCsvUrl: (tripId: string) => `/api/trips/${tripId}/to-pay.csv`,
  tripWeather: (tripId: string) => online<WeatherInfo>({ method: 'GET', url: `/api/trips/${tripId}/weather` }, 'Pogoda wymaga internetu.'),
  panelWeather: (token: string, tripId: string) =>
    online<WeatherInfo>({ method: 'GET', url: `/api/panel/${encodeURIComponent(token)}/trips/${tripId}/weather` }, 'Pogoda wymaga internetu.'),
  tripCalendarUrl: (tripId: string) => `/api/trips/${tripId}/calendar.ics`,
  panelCalendarUrl: (token: string) => `/api/panel/${encodeURIComponent(token)}/calendar.ics`,

  /** scope: all – cały wyjazd, day – jeden dzień, travel – loty i noclegi; links – link do mapy przy każdym punkcie. */
  message: async (tripId: string, o: { scope: 'all' | 'day' | 'travel'; day?: string | null; links?: boolean } = { scope: 'travel' }) => {
    try {
      const q = new URLSearchParams({ scope: o.scope })
      if (o.scope === 'day' && o.day) q.set('day', o.day)
      if (o.links) q.set('links', 'true')
      const m = await engine.message(tripId, q.toString())
      if (!m) throw new ApiError('Brak internetu, a planu tego wyjazdu jeszcze nie pobrano.')
      return m
    } catch (e) {
      if (e instanceof RequestError) throw new ApiError(e.problem.message)
      throw e
    }
  },
}

/** Dane wyjazdu w formie do PUT (np. żeby zmienić tylko cenę). */
export const tripInput = (t: TripDetails): TripInput => ({
  name: t.name, organized: t.organized, plannedPayers: t.plannedPayers, organizers: t.organizers,
  pricePerPerson: t.pricePerPerson, targetProfit: t.targetProfit,
  startDate: t.startDate, endDate: t.endDate,
})
