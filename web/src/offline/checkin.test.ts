import { describe, expect, it } from 'vitest'
import { applyToTrip, request, type Op } from './ops'
import type { TripDetails } from '../types'

const person = (id: string, done = false, hasPass = false) =>
  ({ participantId: id, fullName: id, done, doneBy: done ? 'organizer' as const : null, doneAt: null, hasPass })
const trip = { id: 't1', checkIns: [{ flightId: 'f1', number: 'FR 1', routeText: '', timeText: '', opensAt: '', opensBeforeHours: 72,
  state: 'open', statusText: '', pending: 2, people: [person('a'), person('b', true, true)] }], checkInReminders: [] } as unknown as TripDetails
const op = (kind: Op['kind'], parentId?: string): Op =>
  ({ kind, tripId: 't1', targetId: 'f1', parentId, label: '', createdAt: '', status: 'pending' })

describe('odprawy w kolejce offline', () => {
  it('adresy żądań', () => {
    expect(request(op('markCheckIn', 'a'))).toEqual({ method: 'POST', url: '/api/trips/t1/flights/f1/check-ins/a' })
    expect(request(op('undoCheckIn', 'a'))).toEqual({ method: 'DELETE', url: '/api/trips/t1/flights/f1/check-ins/a' })
    expect(request(op('markAllCheckIns'))).toEqual({ method: 'POST', url: '/api/trips/t1/flights/f1/check-ins' })
  })

  it('podgląd: zaznaczenie, cofnięcie (bez karty) i „wszyscy odprawieni”', () => {
    const marked = applyToTrip(trip, op('markCheckIn', 'a'), [])
    expect(marked.checkIns[0].people.map(p => [p.done, p.pending])).toEqual([[true, true], [true, undefined]])
    const undone = applyToTrip(trip, op('undoCheckIn', 'b'), [])
    expect(undone.checkIns[0].people[1]).toMatchObject({ done: false, hasPass: false, pending: true })
    const all = applyToTrip(trip, op('markAllCheckIns'), [])
    expect(all.checkIns[0].people.every(p => p.done)).toBe(true)
    expect(all.checkIns[0].people[1].hasPass).toBe(true)
  })
})
