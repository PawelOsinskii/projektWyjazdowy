// Zmiany zapisywane w kolejce (outbox) i ich „podgląd” na danych z serwera, zanim zostaną wysłane.
// Podgląd niczego nie przelicza (kwoty, zysk, bilanse liczy tylko serwer) – nowe pozycje są oznaczone jako `pending`.
import type { Booking, Category, Cost, Flight, Hotel, Participant, Payment, PlanItem, Rate, TripDetails, TripListItem, RoomFields } from '../types'

export type Kind =
  | 'createTrip' | 'updateTrip' | 'deleteTrip'
  | 'saveCost' | 'deleteCost' | 'addCostPayment' | 'payCostRest' | 'deleteCostPayment' | 'setCostPaymentDate'
  | 'saveParticipant' | 'deleteParticipant' | 'addPayment' | 'deletePayment' | 'payParticipantRest' | 'setPaymentDate'
  | 'saveFlight' | 'deleteFlight' | 'assignAllFlights' | 'saveHotel' | 'deleteHotel'
  | 'addCategory' | 'deleteCategory'
  | 'savePlanItem' | 'deletePlanItem' | 'movePlanItem'
  | 'setRate' | 'deleteRate' | 'setInsurance' | 'saveBooking' | 'deleteBooking'
  | 'markCheckIn' | 'undoCheckIn' | 'markAllCheckIns' | 'setPrice' | 'setGuests' | 'setTheme'
  | 'setMeeting' | 'addAnnouncement' | 'deleteAnnouncement' | 'setPacking'

/* eslint-disable @typescript-eslint/no-explicit-any */
export type Op = {
  /** Klucz w kolejce (nadaje magazyn). */
  key?: number
  kind: Kind
  /** null – słownik rodzajów kosztów. */
  tripId: string | null
  /** Id encji (dla nowych nadane w przeglądarce). */
  targetId: string
  /** Uczestnik – dla wpłat. */
  parentId?: string
  /** save*: true – dodanie (POST z Id), false – edycja (PUT). */
  isNew?: boolean
  body?: any
  /** Opis do paska stanu, np. „Koszt „Bus””. */
  label: string
  createdAt: string
  status: 'pending' | 'failed'
  error?: string
}

export type Request = { method: 'GET' | 'POST' | 'PUT' | 'DELETE'; url: string; body?: unknown }

export function request(op: Op): Request {
  const t = `/api/trips/${op.tripId}`
  const withId = { ...op.body, id: op.targetId }
  const save = (path: string): Request =>
    op.isNew ? { method: 'POST', url: `${t}/${path}`, body: withId } : { method: 'PUT', url: `${t}/${path}/${op.targetId}`, body: op.body }
  switch (op.kind) {
    case 'createTrip': return { method: 'POST', url: '/api/trips', body: withId }
    case 'updateTrip': return { method: 'PUT', url: t, body: op.body }
    case 'deleteTrip': return { method: 'DELETE', url: t }
    case 'saveCost': return save('costs')
    case 'deleteCost': return { method: 'DELETE', url: `${t}/costs/${op.targetId}` }
    case 'addCostPayment': return { method: 'POST', url: `${t}/costs/${op.parentId}/payments`, body: withId }
    case 'payCostRest': return { method: 'POST', url: `${t}/costs/${op.parentId}/payments/rest`, body: withId }
    case 'deleteCostPayment': return { method: 'DELETE', url: `${t}/costs/${op.parentId}/payments/${op.targetId}` }
    case 'setCostPaymentDate': return { method: 'PUT', url: `${t}/costs/${op.parentId}/payments/${op.targetId}`, body: op.body }
    case 'saveParticipant': return save('participants')
    case 'deleteParticipant': return { method: 'DELETE', url: `${t}/participants/${op.targetId}` }
    case 'addPayment': return { method: 'POST', url: `${t}/participants/${op.parentId}/payments`, body: withId }
    case 'deletePayment': return { method: 'DELETE', url: `${t}/participants/${op.parentId}/payments/${op.targetId}` }
    case 'payParticipantRest': return { method: 'POST', url: `${t}/participants/${op.parentId}/payments/rest`, body: withId }
    case 'setPaymentDate': return { method: 'PUT', url: `${t}/participants/${op.parentId}/payments/${op.targetId}`, body: op.body }
    case 'saveFlight': return save('flights')
    case 'deleteFlight': return { method: 'DELETE', url: `${t}/flights/${op.targetId}` }
    case 'assignAllFlights': return { method: 'POST', url: `${t}/flights/assign-all` }
    case 'saveHotel': return save('hotels')
    case 'deleteHotel': return { method: 'DELETE', url: `${t}/hotels/${op.targetId}` }
    case 'savePlanItem': return save('plan')
    case 'deletePlanItem': return { method: 'DELETE', url: `${t}/plan/${op.targetId}` }
    case 'movePlanItem': return { method: 'POST', url: `${t}/plan/${op.targetId}/move`, body: op.body }
    case 'setInsurance': return { method: 'PUT', url: `${t}/insurance`, body: op.body }
    case 'saveBooking': return save('bookings')
    case 'deleteBooking': return { method: 'DELETE', url: `${t}/bookings/${op.targetId}` }
    case 'setRate': return { method: 'PUT', url: `${t}/rates/${op.targetId}`, body: op.body }
    case 'deleteRate': return { method: 'DELETE', url: `${t}/rates/${op.targetId}` }
    // Odprawy: targetId – lot, parentId – uczestnik.
    case 'markCheckIn': return { method: 'POST', url: `${t}/flights/${op.targetId}/check-ins/${op.parentId}` }
    case 'undoCheckIn': return { method: 'DELETE', url: `${t}/flights/${op.targetId}/check-ins/${op.parentId}` }
    case 'markAllCheckIns': return { method: 'POST', url: `${t}/flights/${op.targetId}/check-ins` }
    case 'setPrice': return { method: 'POST', url: `${t}/price`, body: op.body }
    case 'setGuests': return { method: 'PUT', url: `${t}/guests`, body: op.body }
    case 'setTheme': return { method: 'PUT', url: `${t}/theme`, body: op.body }
    case 'setMeeting': return { method: 'PUT', url: `${t}/meeting`, body: op.body }
    case 'setPacking': return { method: 'PUT', url: `${t}/packing`, body: op.body }
    case 'addAnnouncement': return { method: 'POST', url: `${t}/announcements`, body: withId }
    case 'deleteAnnouncement': return { method: 'DELETE', url: `${t}/announcements/${op.targetId}` }
    case 'addCategory': return { method: 'POST', url: '/api/cost-categories', body: withId }
    case 'deleteCategory': return { method: 'DELETE', url: `/api/cost-categories/${op.targetId}` }
  }
}

const emptySummary = {
  payers: 0, people: 0, totalCost: 0, costPerPayer: 0, expectedIncome: 0, paid: 0,
  outstanding: 0, profitToday: 0, profitAtFullPayment: 0, suggestedPrice: 0, costsPaid: 0, costsToPay: 0,
}

/** Wyjazd utworzony bez sieci – zanim serwer go zapisze i przeliczy. */
const noPeriod = { start: null, end: null, status: 'noDates' as const }

export function tripFromCreate(op: Op): TripDetails {
  const b = op.body
  return {
    id: op.targetId, name: b.name, organized: b.organized, plannedPayers: b.plannedPayers, organizers: b.organizers ?? 0,
    pricePerPerson: b.pricePerPerson ?? 0, targetProfit: b.targetProfit ?? 0, rates: [], missingRates: [], currencies: [], insurance: { company: '', policy: '', phone: '' }, bookings: [],
    summary: emptySummary, costs: [], participants: [], flights: [], hotels: [],
    startDate: b.startDate ?? null, endDate: b.endDate ?? null, suggestedStart: null, suggestedEnd: null, days: [], planItems: [], toPay: { items: [], autoPln: 0, manualPln: 0, totalPln: 0 }, dayRoutes: [], period: noPeriod, checkIns: [], checkInReminders: [],
    guests: { maxPeople: 20, guestPrice: null, showToGuests: !!b.organized, budgetConfirmed: false, signed: 0, included: '', excluded: '', document: null, signupDeadline: null, deposit: null, depositDue: null },
    theme: { theme: 'city', chosen: null },
  }
}

const upsert = <T extends { id: string }>(list: T[], id: string, make: (old?: T) => T) =>
  list.some(x => x.id === id) ? list.map(x => (x.id === id ? make(x) : x)) : [...list, make()]

export function applyToTrip(d: TripDetails, op: Op, categories: Category[]): TripDetails {
  const b = op.body
  switch (op.kind) {
    case 'updateTrip':
      return { ...d, name: b.name, plannedPayers: b.plannedPayers, organizers: b.organizers,
        pricePerPerson: b.pricePerPerson ?? d.pricePerPerson, targetProfit: b.targetProfit ?? d.targetProfit,
        startDate: b.startDate ?? null, endDate: b.endDate ?? null }
    case 'saveCost': {
      const categoryName = categories.find(c => c.id === b.categoryId)?.name ?? ''
      const make = (old?: Cost): Cost => ({
        ...(old ?? { unitPln: 0, multiplier: 0, totalPln: 0, total: 0, paid: 0, remaining: 0, paidPln: 0, remainingPln: 0, payments: [], payState: 'noDate' as const }), id: op.targetId, categoryId: b.categoryId, categoryName,
        name: b.name?.trim() || categoryName, amount: b.amount, currency: b.currency ?? (b.inEur ? 'EUR' : 'PLN'), perPerson: b.perPerson,
        dueDate: b.dueDate ?? null, autoPay: !!b.autoPay, pending: true,
      })
      return { ...d, costs: upsert(d.costs, op.targetId, make) }
    }
    case 'deleteCost': return { ...d, costs: d.costs.filter(c => c.id !== op.targetId) }
    case 'setRate': {
      const known = d.currencies.find(c => c.code === op.targetId)
      const make = (old?: Rate): Rate => ({ ...(old ?? { code: op.targetId, name: known?.name ?? op.targetId, symbol: known?.symbol ?? op.targetId, inUse: false }),
        rate: b.rate, nbpDate: null, pending: true })
      const rates = d.rates.some(r => r.code === op.targetId) ? d.rates.map(r => (r.code === op.targetId ? make(r) : r)) : [...d.rates, make()]
      return { ...d, rates }
    }
    case 'deleteRate': return { ...d, rates: d.rates.filter(r => r.code !== op.targetId) }
    case 'setInsurance': return { ...d, insurance: { company: b.company ?? '', policy: b.policy ?? '', phone: b.phone ?? '' } }
    case 'saveBooking': {
      const code = String(b.code ?? '').replace(/\s/g, '').toUpperCase()
      const people = d.participants.filter(p => b.participantIds?.includes(p.id)).map(p => p.fullName)
      const make = (): Booking => ({ id: op.targetId, code, note: b.note ?? '', participantIds: b.participantIds ?? [],
        flightIds: b.flightIds ?? [], people, pending: true })
      return { ...d, bookings: upsert(d.bookings ?? [], op.targetId, make) }
    }
    case 'deleteBooking': return { ...d, bookings: (d.bookings ?? []).filter(x => x.id !== op.targetId) }
    case 'addCostPayment':
    case 'payCostRest':
      return { ...d, costs: d.costs.map(c => {
        if (c.id !== op.parentId) return c
        // „Opłacone w całości”: kwota reszty taka, jak ją ostatnio podał serwer.
        const payment: Payment = { id: op.targetId, amount: op.kind === 'payCostRest' ? c.remaining : b.amount, paidOn: b.paidOn, amountPln: b.amountPln ?? null, pending: true }
        return { ...c, pending: true, payments: [...c.payments.filter(x => x.id !== op.targetId), payment] }
      }) }
    case 'deleteCostPayment':
      return { ...d, costs: d.costs.map(c => c.id === op.parentId
        ? { ...c, pending: true, payments: c.payments.filter(x => x.id !== op.targetId) } : c) }
    case 'setCostPaymentDate':
      return { ...d, costs: d.costs.map(c => c.id === op.parentId
        ? { ...c, payments: c.payments.map(x => x.id === op.targetId ? { ...x, paidOn: b.paidOn, amountPln: b.amountPln ?? x.amountPln, pending: true } : x) } : c) }
    case 'saveParticipant': {
      const make = (old?: Participant): Participant => ({
        ...(old ?? { due: 0, paid: 0, remaining: 0, payments: [], flightIds: [], insurancePolicy: '', bookingCodes: [], personId: null, checkIn: [], organizer: false }), id: op.targetId,
        fullName: (b.fullName ?? '').trim(), personId: b.personId ?? old?.personId ?? null, organizer: b.organizer ?? old?.organizer ?? false, amountDue: b.organizer ? null : b.amountDue, flightIds: b.flightIds ?? old?.flightIds ?? [],
        insurancePolicy: b.insurancePolicy ?? old?.insurancePolicy ?? '', pending: true,
        bookingCodes: b.bookingCode == null ? old?.bookingCodes ?? [] : b.bookingCode.trim() ? [b.bookingCode.replace(/\s/g, '').toUpperCase()] : [],
      })
      return { ...d, participants: upsert(d.participants, op.targetId, make) }
    }
    case 'markCheckIn':
    case 'undoCheckIn':
    case 'markAllCheckIns': {
      // Podgląd: znacznik przy osobie (liczniki i przypomnienia przeliczy serwer).
      const done = op.kind !== 'undoCheckIn'
      const checkIns = (d.checkIns ?? []).map(l => l.flightId !== op.targetId ? l : {
        ...l, people: l.people.map(p => op.kind === 'markAllCheckIns' || p.participantId === op.parentId
          ? { ...p, done: op.kind === 'markAllCheckIns' ? true : done, hasPass: done && p.hasPass, pending: true } : p),
      })
      return { ...d, checkIns }
    }
    case 'setTheme': return { ...d, theme: { theme: op.body.theme ?? d.theme.theme, chosen: op.body.theme } }
    case 'setPacking': return { ...d, packing: op.body.text }
    case 'setMeeting': return { ...d, meeting: { ...op.body, text: d.meeting?.text ?? null, mapsLink: d.meeting?.mapsLink ?? null } }
    case 'addAnnouncement':
      return { ...d, announcements: [{ id: op.targetId, text: op.body.text, createdAt: op.createdAt, whatsApp: op.body.text, pending: true },
        ...(d.announcements ?? []).filter(a => a.id !== op.targetId)] }
    case 'deleteAnnouncement': return { ...d, announcements: (d.announcements ?? []).filter(a => a.id !== op.targetId) }
    case 'setGuests': return { ...d, guests: { ...d.guests, ...op.body, guestPrice: op.body.guestPrice > 0 ? op.body.guestPrice : null } }
    case 'setPrice':
      // Podgląd: nowa cena i (opcjonalnie) bez kwot indywidualnych – bilanse przeliczy serwer.
      return {
        ...d, pricePerPerson: op.body.price,
        participants: op.body.overrideIndividual ? d.participants.map(p => (p.organizer ? p : { ...p, amountDue: null })) : d.participants,
      }
    case 'assignAllFlights':
      return { ...d, participants: d.participants.map(p => ({ ...p, flightIds: d.flights.map(f => f.id) })) }
    case 'deleteParticipant': return { ...d, participants: d.participants.filter(p => p.id !== op.targetId) }
    case 'addPayment':
    case 'payParticipantRest': {
      // „Opłacone w całości”: kwota reszty taka, jak ją ostatnio podał serwer.
      const rest = d.participants.find(p => p.id === op.parentId)?.remaining ?? 0
      const payment: Payment = { id: op.targetId, amount: op.kind === 'payParticipantRest' ? rest : b.amount, paidOn: b.paidOn, pending: true }
      return { ...d, participants: d.participants.map(p => p.id === op.parentId
        ? { ...p, pending: true, payments: [...p.payments.filter(x => x.id !== op.targetId), payment] } : p) }
    }
    case 'deletePayment':
      return { ...d, participants: d.participants.map(p => p.id === op.parentId
        ? { ...p, pending: true, payments: p.payments.filter(x => x.id !== op.targetId) } : p) }
    case 'setPaymentDate':
      return { ...d, participants: d.participants.map(p => p.id === op.parentId
        ? { ...p, payments: p.payments.map(x => x.id === op.targetId ? { ...x, paidOn: b.paidOn, pending: true } : x) } : p) }
    case 'saveFlight': {
      const make = (old?: Flight): Flight => ({
        // Godziny „na lotnisku” przeliczy serwer – do wysłania zmiany bez nich.
        ...(old ?? { passengers: [], link: '', bookings: [], withoutBooking: [] }), ...b, airport: [], id: op.targetId, pending: true,
        timeText: [b.departureDate, b.departureTime?.slice(0, 5)].filter(Boolean).join(' '),
        routeText: `${b.fromCity || b.fromCode} → ${b.toCity || b.toCode}`,
      })
      return { ...d, flights: upsert(d.flights, op.targetId, make) }
    }
    case 'deleteFlight':
      return { ...d, flights: d.flights.filter(f => f.id !== op.targetId),
        participants: d.participants.map(p => ({ ...p, flightIds: p.flightIds.filter(id => id !== op.targetId) })) }
    case 'saveHotel': {
      const name = (id: string) => d.participants.find(p => p.id === id)?.fullName ?? ''
      const make = (old?: Hotel): Hotel => ({
        roomIssues: [], withoutRoom: [], costId: null, total: null,
        ...(old ?? {}), ...b, id: op.targetId, pending: true, mapsLink: '',
        fullAddress: [b.address, b.city].filter((x: string) => x?.trim()).join(', '),
        rooms: ((b.rooms ?? []) as RoomFields[]).map(r => ({ ...r, people: r.participantIds.map(name) })),
      })
      return { ...d, hotels: upsert(d.hotels, op.targetId, make) }
    }
    case 'deleteHotel': return { ...d, hotels: d.hotels.filter(h => h.id !== op.targetId) }
    case 'savePlanItem': {
      // Podgląd: punkt na końcu swojego dnia (serwer ustawi go wg godziny po wysłaniu).
      const old = d.planItems.find(i => i.id === op.targetId)
      const sameDay = old && old.date === b.date && old.time === b.time
      const last = Math.max(-1, ...d.planItems.filter(i => i.date === b.date && i.id !== op.targetId).map(i => i.order))
      const item: PlanItem = { ...b, id: op.targetId, order: sameDay ? old.order : last + 1, mapsLink: old?.mapsLink ?? null, pending: true }
      const days = b.date && !d.days.includes(b.date) ? [...d.days, b.date].sort() : d.days
      return { ...d, days, planItems: upsert(d.planItems, op.targetId, () => item) }
    }
    case 'deletePlanItem': return { ...d, planItems: d.planItems.filter(i => i.id !== op.targetId) }
    case 'movePlanItem': {
      const item = d.planItems.find(i => i.id === op.targetId)
      if (!item) return d
      const day = d.planItems.filter(i => i.date === item.date).sort((a, b) => a.order - b.order)
      const from = day.indexOf(item), to = from + Math.sign(b.delta)
      if (to < 0 || to >= day.length) return d
      const other = day[to]
      return { ...d, planItems: d.planItems.map(i =>
        i.id === item.id ? { ...i, order: other.order, pending: true } : i.id === other.id ? { ...i, order: item.order } : i) }
    }
    default: return d
  }
}

export function applyToList(list: TripListItem[], op: Op): TripListItem[] {
  switch (op.kind) {
    case 'createTrip':
      return list.some(t => t.id === op.targetId) ? list
        : [...list, { id: op.targetId, name: op.body.name, organized: op.body.organized, summary: emptySummary, period: noPeriod, pending: true }]
    case 'updateTrip': return list.map(t => (t.id === op.tripId ? { ...t, name: op.body.name, pending: true } : t))
    case 'deleteTrip': return list.filter(t => t.id !== op.tripId)
    default: return list.map(t => (t.id === op.tripId ? { ...t, pending: true } : t))
  }
}

export function applyToCategories(list: Category[], op: Op): Category[] {
  switch (op.kind) {
    case 'addCategory':
      return list.some(c => c.id === op.targetId) ? list
        : [...list, { id: op.targetId, name: op.body.name.trim(), builtIn: false, inUse: false, pending: true }]
    case 'deleteCategory': return list.filter(c => c.id !== op.targetId)
    default: return list
  }
}
