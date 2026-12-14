import { describe, expect, it } from 'vitest'
import { applyToTrip, request, type Op } from './ops'
import type { TripDetails } from '../types'

const trip = { id: 't1', guests: { maxPeople: 20, guestPrice: null, showToGuests: true, budgetConfirmed: false, signed: 5 } } as unknown as TripDetails
const op = (body: object): Op => ({ kind: 'setGuests', tripId: 't1', targetId: 't1', body, label: '', createdAt: '', status: 'pending' })

describe('udostępnianie w kolejce offline', () => {
  it('adres żądania i podgląd (zapisani bez zmian, 0 = bez ceny)', () => {
    const body = { maxPeople: 12, guestPrice: 0, showToGuests: false, budgetConfirmed: true }
    expect(request(op(body))).toEqual({ method: 'PUT', url: '/api/trips/t1/guests', body })
    expect(applyToTrip(trip, op(body), []).guests).toEqual({ maxPeople: 12, guestPrice: null, showToGuests: false, budgetConfirmed: true, signed: 5 })
    expect(applyToTrip(trip, op({ ...body, guestPrice: 2499 }), []).guests.guestPrice).toBe(2499)
  })
})
