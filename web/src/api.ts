import type { Category, CostInput, FlightFields, HotelFields, Place, TripDetails, TripInput, TripListItem } from './types'

/** Błąd do pokazania użytkownikowi: komunikat ogólny + błędy przy konkretnych polach. */
export class ApiError extends Error {
  constructor(message: string, public fields: Record<string, string> = {}) {
    super(message)
  }
}

const englishDefaults = new Set(['Bad Request', 'Not Found', 'One or more validation errors occurred.'])

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  let r: Response
  try {
    r = await fetch(url, {
      method,
      headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch {
    throw new ApiError('Brak połączenia z serwerem. Sprawdź internet i spróbuj ponownie.')
  }
  if (r.status === 204) return undefined as T
  const data = await r.json().catch(() => null)
  if (!r.ok) {
    const fields: Record<string, string> = {}
    for (const [k, v] of Object.entries<string[]>(data?.errors ?? {}))
      fields[k.charAt(0).toLowerCase() + k.slice(1)] = v[0]
    const title: string | undefined = data?.title
    const message =
      Object.keys(fields).length > 0 ? 'Popraw zaznaczone pola.'
      : r.status < 500 && title && !englishDefaults.has(title) ? title
      : r.status === 404 ? 'Nie znaleziono – mogło zostać usunięte.'
      : r.status < 500 ? 'Błędne dane.'
      : 'Błąd serwera. Spróbuj ponownie za chwilę.'
    throw new ApiError(message, fields)
  }
  return data as T
}

const trip = (id: string) => `/api/trips/${id}`

export const api = {
  trips: () => request<TripListItem[]>('GET', '/api/trips'),
  trip: (id: string) => request<TripDetails>('GET', trip(id)),
  createTrip: (b: TripInput) => request<TripDetails>('POST', '/api/trips', b),
  updateTrip: (id: string, b: TripInput) => request<TripDetails>('PUT', trip(id), b),
  deleteTrip: (id: string) => request<void>('DELETE', trip(id)),

  categories: () => request<Category[]>('GET', '/api/cost-categories'),
  addCategory: (name: string) => request<Category[]>('POST', '/api/cost-categories', { name }),
  deleteCategory: (id: string) => request<Category[]>('DELETE', `/api/cost-categories/${id}`),

  saveCost: (tripId: string, costId: string | undefined, b: CostInput) =>
    costId
      ? request<TripDetails>('PUT', `${trip(tripId)}/costs/${costId}`, b)
      : request<TripDetails>('POST', `${trip(tripId)}/costs`, b),
  deleteCost: (tripId: string, costId: string) => request<TripDetails>('DELETE', `${trip(tripId)}/costs/${costId}`),

  saveParticipant: (tripId: string, id: string | undefined, b: { fullName: string; amountDue: number | null; flightIds?: string[] }) =>
    id
      ? request<TripDetails>('PUT', `${trip(tripId)}/participants/${id}`, b)
      : request<TripDetails>('POST', `${trip(tripId)}/participants`, b),
  deleteParticipant: (tripId: string, id: string) => request<TripDetails>('DELETE', `${trip(tripId)}/participants/${id}`),
  addPayment: (tripId: string, id: string, b: { amount: number; paidOn: string }) =>
    request<TripDetails>('POST', `${trip(tripId)}/participants/${id}/payments`, b),
  deletePayment: (tripId: string, id: string, paymentId: string) =>
    request<TripDetails>('DELETE', `${trip(tripId)}/participants/${id}/payments/${paymentId}`),

  saveFlight: (tripId: string, id: string | undefined, b: FlightFields) =>
    id ? request<TripDetails>('PUT', `${trip(tripId)}/flights/${id}`, b) : request<TripDetails>('POST', `${trip(tripId)}/flights`, b),
  deleteFlight: (tripId: string, id: string) => request<TripDetails>('DELETE', `${trip(tripId)}/flights/${id}`),
  lookupFlight: (number: string, date: string | null) => request<FlightFields[]>('POST', '/api/flights/lookup', { number, date }),

  saveHotel: (tripId: string, id: string | undefined, b: HotelFields) =>
    id ? request<TripDetails>('PUT', `${trip(tripId)}/hotels/${id}`, b) : request<TripDetails>('POST', `${trip(tripId)}/hotels`, b),
  deleteHotel: (tripId: string, id: string) => request<TripDetails>('DELETE', `${trip(tripId)}/hotels/${id}`),
  searchPlaces: (query: string) => request<Place[]>('POST', '/api/places/search', { query }),

  message: (tripId: string) => request<{ text: string }>('GET', `${trip(tripId)}/message`),
}

/** Dane wyjazdu w formie do PUT (np. żeby zmienić tylko cenę). */
export const tripInput = (t: TripDetails): TripInput => ({
  name: t.name, organized: t.organized, plannedPayers: t.plannedPayers, organizers: t.organizers,
  eurRate: t.eurRate, pricePerPerson: t.pricePerPerson, targetProfit: t.targetProfit,
})
