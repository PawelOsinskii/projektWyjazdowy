// Zmiany zapisywane w kolejce (outbox) i ich „podgląd” na danych z serwera, zanim zostaną wysłane.
// Podgląd niczego nie przelicza (kwoty, zysk, bilanse liczy tylko serwer) – nowe pozycje są oznaczone jako `pending`.
import type { Category, Cost, Flight, Hotel, Participant, Payment, TripDetails, TripListItem } from '../types'

export type Kind =
  | 'createTrip' | 'updateTrip' | 'deleteTrip'
  | 'saveCost' | 'deleteCost'
  | 'saveParticipant' | 'deleteParticipant' | 'addPayment' | 'deletePayment'
  | 'saveFlight' | 'deleteFlight' | 'saveHotel' | 'deleteHotel'
  | 'addCategory' | 'deleteCategory'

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
    case 'saveParticipant': return save('participants')
    case 'deleteParticipant': return { method: 'DELETE', url: `${t}/participants/${op.targetId}` }
    case 'addPayment': return { method: 'POST', url: `${t}/participants/${op.parentId}/payments`, body: withId }
    case 'deletePayment': return { method: 'DELETE', url: `${t}/participants/${op.parentId}/payments/${op.targetId}` }
    case 'saveFlight': return save('flights')
    case 'deleteFlight': return { method: 'DELETE', url: `${t}/flights/${op.targetId}` }
    case 'saveHotel': return save('hotels')
    case 'deleteHotel': return { method: 'DELETE', url: `${t}/hotels/${op.targetId}` }
    case 'addCategory': return { method: 'POST', url: '/api/cost-categories', body: withId }
    case 'deleteCategory': return { method: 'DELETE', url: `/api/cost-categories/${op.targetId}` }
  }
}

const emptySummary = {
  payers: 0, people: 0, totalCost: 0, costPerPayer: 0, expectedIncome: 0, paid: 0,
  outstanding: 0, profitToday: 0, profitAtFullPayment: 0, suggestedPrice: 0,
}

/** Wyjazd utworzony bez sieci – zanim serwer go zapisze i przeliczy. */
export function tripFromCreate(op: Op): TripDetails {
  const b = op.body
  return {
    id: op.targetId, name: b.name, organized: b.organized, plannedPayers: b.plannedPayers, organizers: b.organizers ?? 0,
    eurRate: b.eurRate ?? 4.3, pricePerPerson: b.pricePerPerson ?? 0, targetProfit: b.targetProfit ?? 0,
    summary: emptySummary, costs: [], participants: [], flights: [], hotels: [],
  }
}

const upsert = <T extends { id: string }>(list: T[], id: string, make: (old?: T) => T) =>
  list.some(x => x.id === id) ? list.map(x => (x.id === id ? make(x) : x)) : [...list, make()]

export function applyToTrip(d: TripDetails, op: Op, categories: Category[]): TripDetails {
  const b = op.body
  switch (op.kind) {
    case 'updateTrip':
      return { ...d, name: b.name, plannedPayers: b.plannedPayers, organizers: b.organizers,
        eurRate: b.eurRate ?? d.eurRate, pricePerPerson: b.pricePerPerson ?? d.pricePerPerson, targetProfit: b.targetProfit ?? d.targetProfit }
    case 'saveCost': {
      const categoryName = categories.find(c => c.id === b.categoryId)?.name ?? ''
      const make = (old?: Cost): Cost => ({
        ...(old ?? { unitPln: 0, multiplier: 0, totalPln: 0 }), id: op.targetId, categoryId: b.categoryId, categoryName,
        name: b.name?.trim() || categoryName, amount: b.amount, inEur: b.inEur, perPerson: b.perPerson, pending: true,
      })
      return { ...d, costs: upsert(d.costs, op.targetId, make) }
    }
    case 'deleteCost': return { ...d, costs: d.costs.filter(c => c.id !== op.targetId) }
    case 'saveParticipant': {
      const make = (old?: Participant): Participant => ({
        ...(old ?? { due: 0, paid: 0, remaining: 0, payments: [], flightIds: [] }), id: op.targetId,
        fullName: b.fullName.trim(), amountDue: b.amountDue, flightIds: b.flightIds ?? old?.flightIds ?? [], pending: true,
      })
      return { ...d, participants: upsert(d.participants, op.targetId, make) }
    }
    case 'deleteParticipant': return { ...d, participants: d.participants.filter(p => p.id !== op.targetId) }
    case 'addPayment': {
      const payment: Payment = { id: op.targetId, amount: b.amount, paidOn: b.paidOn, pending: true }
      return { ...d, participants: d.participants.map(p => p.id === op.parentId
        ? { ...p, pending: true, payments: [...p.payments.filter(x => x.id !== op.targetId), payment] } : p) }
    }
    case 'deletePayment':
      return { ...d, participants: d.participants.map(p => p.id === op.parentId
        ? { ...p, pending: true, payments: p.payments.filter(x => x.id !== op.targetId) } : p) }
    case 'saveFlight': {
      const make = (old?: Flight): Flight => ({
        ...(old ?? { passengers: [], link: '' }), ...b, id: op.targetId, pending: true,
        timeText: [b.departureDate, b.departureTime?.slice(0, 5)].filter(Boolean).join(' '),
        routeText: `${b.fromCity || b.fromCode} → ${b.toCity || b.toCode}`,
      })
      return { ...d, flights: upsert(d.flights, op.targetId, make) }
    }
    case 'deleteFlight':
      return { ...d, flights: d.flights.filter(f => f.id !== op.targetId),
        participants: d.participants.map(p => ({ ...p, flightIds: p.flightIds.filter(id => id !== op.targetId) })) }
    case 'saveHotel': {
      const make = (old?: Hotel): Hotel => ({
        ...(old ?? {}), ...b, id: op.targetId, pending: true, mapsLink: '',
        fullAddress: [b.address, b.city].filter((x: string) => x?.trim()).join(', '),
      })
      return { ...d, hotels: upsert(d.hotels, op.targetId, make) }
    }
    case 'deleteHotel': return { ...d, hotels: d.hotels.filter(h => h.id !== op.targetId) }
    default: return d
  }
}

export function applyToList(list: TripListItem[], op: Op): TripListItem[] {
  switch (op.kind) {
    case 'createTrip':
      return list.some(t => t.id === op.targetId) ? list
        : [...list, { id: op.targetId, name: op.body.name, organized: op.body.organized, summary: emptySummary, pending: true }]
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
