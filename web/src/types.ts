// Odpowiedzi API – wszystkie liczby są już wyliczone po stronie serwera (Domain).

export type Summary = {
  payers: number
  people: number
  totalCost: number
  costPerPayer: number
  expectedIncome: number
  paid: number
  outstanding: number
  profitToday: number
  profitAtFullPayment: number
  suggestedPrice: number
}

export type TripListItem = { id: string; name: string; organized: boolean; summary: Summary }

export type Cost = {
  id: string
  categoryId: string
  categoryName: string
  name: string
  amount: number
  inEur: boolean
  perPerson: boolean
  unitPln: number
  multiplier: number
  totalPln: number
}

export type Payment = { id: string; amount: number; paidOn: string }

export type Participant = {
  id: string
  fullName: string
  amountDue: number | null
  due: number
  paid: number
  remaining: number
  payments: Payment[]
  flightIds: string[]
}

/** Daty jako „2027-02-12”, godziny jako „09:40:00”. */
export type FlightFields = {
  number: string
  airline: string
  fromCode: string
  fromCity: string
  toCode: string
  toCity: string
  departureDate: string
  departureTime: string | null
  arrivalDate: string | null
  arrivalTime: string | null
}

export type Flight = FlightFields & {
  id: string
  timeText: string
  routeText: string
  link: string
  passengers: string[]
}

export type HotelFields = {
  name: string
  address: string
  city: string
  checkIn: string | null
  checkOut: string | null
  googlePlaceId: string | null
  mapsUrl: string | null
}

export type Hotel = HotelFields & { id: string; fullAddress: string; mapsLink: string; photoUrl: string | null }

export type Place = { placeId: string; name: string; address: string; city: string; mapsUrl: string | null; photoUrl: string | null }

export type TripDetails = {
  id: string
  name: string
  organized: boolean
  plannedPayers: number
  organizers: number
  eurRate: number
  pricePerPerson: number
  targetProfit: number
  summary: Summary
  costs: Cost[]
  participants: Participant[]
  flights: Flight[]
  hotels: Hotel[]
}

export type Category = { id: string; name: string; builtIn: boolean; inUse: boolean }

export type TripInput = {
  name: string
  organized: boolean
  plannedPayers: number
  organizers: number
  eurRate?: number
  pricePerPerson?: number
  targetProfit?: number
}

export type CostInput = { categoryId: string; name: string; amount: number; inEur: boolean; perPerson: boolean }
