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
}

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
