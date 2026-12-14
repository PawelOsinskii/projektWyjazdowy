import { describe, expect, it } from 'vitest'
import { applyToTrip, request, type Op } from './ops'
import type { TripDetails } from '../types'

const trip = { id: 't1', pricePerPerson: 700, participants: [
  { id: 'a', organizer: false, amountDue: 500 }, { id: 'b', organizer: true, amountDue: null }, { id: 'c', organizer: false, amountDue: null },
] } as unknown as TripDetails
const op = (overrideIndividual: boolean): Op =>
  ({ kind: 'setPrice', tripId: 't1', targetId: 't1', body: { price: 900, overrideIndividual }, label: '', createdAt: '', status: 'pending' })

describe('cena dla wszystkich w kolejce offline', () => {
  it('adres żądania', () => {
    expect(request(op(true))).toEqual({ method: 'POST', url: '/api/trips/t1/price', body: { price: 900, overrideIndividual: true } })
  })

  it('podgląd: nowa cena, kwoty indywidualne zostają albo znikają', () => {
    const keep = applyToTrip(trip, op(false), [])
    expect(keep.pricePerPerson).toBe(900)
    expect(keep.participants.map(p => p.amountDue)).toEqual([500, null, null])
    const all = applyToTrip(trip, op(true), [])
    expect(all.participants.map(p => p.amountDue)).toEqual([null, null, null])
  })
})
