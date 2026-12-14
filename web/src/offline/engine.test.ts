import { beforeEach, describe, expect, it } from 'vitest'
import type { TripDetails } from '../types'
import { RequestError, SyncEngine, type HttpResult } from './engine'
import { applyToTrip, request, type Op, type Request } from './ops'
import { MemoryStore } from './store'

const summary = { payers: 8, people: 10, totalCost: 100, costPerPayer: 12.5, expectedIncome: 0, paid: 0,
  outstanding: 0, profitToday: 0, profitAtFullPayment: 0, suggestedPrice: 0, costsPaid: 0, costsToPay: 0 }

const trip = (patch: Partial<TripDetails> = {}): TripDetails => ({
  id: 't1', name: 'Narty', organized: true, plannedPayers: 8, organizers: 2, pricePerPerson: 700,
  targetProfit: 0, summary, costs: [], participants: [], flights: [], hotels: [],
  guests: { maxPeople: 20, guestPrice: null, showToGuests: true, budgetConfirmed: false, signed: 0, included: '', excluded: '', document: null, signupDeadline: null, deposit: null, depositDue: null },
  theme: { theme: 'city', chosen: null },
  startDate: null, endDate: null, suggestedStart: null, suggestedEnd: null, days: [], planItems: [], toPay: { items: [], autoPln: 0, manualPln: 0, totalPln: 0 }, dayRoutes: [],
  period: { start: null, end: null, status: 'noDates' }, rates: [], missingRates: [], currencies: [], insurance: { company: '', policy: '', phone: '' }, bookings: [], checkIns: [], checkInReminders: [], ...patch,
})

const categories = [{ id: 'c-loty', name: 'Loty', builtIn: true, inUse: false }]

/** Podstawiona sieć: online/offline i odpowiedzi ustawiane w teście; zapisuje wysłane żądania. */
class FakeNet {
  online = true
  sent: Request[] = []
  respond: (req: Request) => HttpResult = req => ({ kind: 'ok', status: 200, data: req.method === 'GET' ? trip() : trip() })
  http = async (req: Request): Promise<HttpResult> => {
    if (!this.online) return { kind: 'network' }
    this.sent.push(req)
    return this.respond(req)
  }
}

const cost = (name: string, id?: string) => ({
  kind: 'saveCost' as const, tripId: 't1', targetId: id ?? name, isNew: !id, label: `Koszt ${name}`,
  body: { categoryId: 'c-loty', name, amount: 100, currency: 'EUR', perPerson: false },
})

describe('SyncEngine', () => {
  let store: MemoryStore
  let net: FakeNet
  let engine: SyncEngine

  beforeEach(async () => {
    store = new MemoryStore()
    net = new FakeNet()
    engine = new SyncEngine(store, net.http, () => '2026-12-13T10:00:00Z')
    await store.put('trip:t1', trip(), '2026-12-13T09:00:00Z')
    await store.put('categories', categories, '2026-12-13T09:00:00Z')
    await store.put('trips', [{ id: 't1', name: 'Narty', organized: true, summary }], '2026-12-13T09:00:00Z')
  })

  it('online: wysyła od razu i zapisuje odpowiedź serwera', async () => {
    const fromServer = trip({ costs: [{ id: 'k1', categoryId: 'c-loty', categoryName: 'Loty', name: 'Lot', amount: 100,
      currency: 'EUR', perPerson: false, unitPln: 430, multiplier: 1, totalPln: 430,
      total: 100, paid: 0, remaining: 100, paidPln: 0, remainingPln: 430, payments: [],
      dueDate: null, autoPay: false, payState: 'noDate' }] })
    net.respond = () => ({ kind: 'ok', status: 200, data: fromServer })

    await engine.mutate(cost('Lot', undefined))

    expect(net.sent[0]).toMatchObject({ method: 'POST', url: '/api/trips/t1/costs', body: { name: 'Lot', id: 'Lot' } })
    expect(store.outbox).toHaveLength(0)
    const view = await engine.tripView('t1')
    expect(view?.costs[0].totalPln).toBe(430)
    expect(view?.pendingChanges).toBe(0)
  })

  it('online: błąd walidacji trafia do formularza, nie do kolejki', async () => {
    net.respond = () => ({ kind: 'error', status: 400, data: { title: 'x', errors: { amount: ['Kwota musi być większa od zera.'] } } })
    await expect(engine.mutate(cost('Lot'))).rejects.toBeInstanceOf(RequestError)
    expect(store.outbox).toHaveLength(0)
  })

  it('offline: zmiana czeka w kolejce i od razu widać ją w podglądzie (oznaczoną jako pending)', async () => {
    net.online = false
    await engine.mutate(cost('Bus'))

    expect(engine.status).toMatchObject({ online: false, pending: 1 })
    const view = await engine.tripView('t1')
    expect(view?.costs).toEqual([expect.objectContaining({ id: 'Bus', name: 'Bus', categoryName: 'Loty', pending: true })])
    expect(view?.pendingChanges).toBe(1)
    expect(view?.summary.totalCost).toBe(100) // podsumowania nie przeliczamy – to robi serwer
  })

  it('po powrocie sieci wysyła kolejkę po kolei i zapisuje stan z serwera', async () => {
    net.online = false
    await engine.mutate(cost('A'))
    await engine.mutate({ kind: 'deleteCost', tripId: 't1', targetId: 'A', label: 'Usunięcie A' })
    await engine.mutate(cost('B'))
    net.online = true
    net.respond = () => ({ kind: 'ok', status: 200, data: trip({ name: 'Z serwera' }) })

    await engine.flush()

    expect(net.sent.map(r => `${r.method} ${r.url}`)).toEqual([
      'POST /api/trips/t1/costs', 'DELETE /api/trips/t1/costs/A', 'POST /api/trips/t1/costs',
    ])
    expect(engine.status).toMatchObject({ online: true, pending: 0, syncing: false })
    expect((await engine.tripView('t1'))?.name).toBe('Z serwera')
  })

  it('gdy w kolejce coś czeka, nowa zmiana idzie na koniec kolejki (zachowana kolejność)', async () => {
    net.online = false
    await engine.mutate(cost('A'))
    net.online = true
    let calls = 0
    net.respond = () => { calls++; return { kind: 'ok', status: 200, data: trip() } }

    await engine.mutate(cost('B'))
    await engine.flush()

    expect(net.sent.map(r => (r.body as { name: string }).name)).toEqual(['A', 'B'])
    expect(calls).toBe(2)
  })

  it('zmiana odrzucona przez serwer zostaje jako nieudana, kolejne idą dalej', async () => {
    net.online = false
    await engine.mutate(cost('Zły'))
    await engine.mutate(cost('Dobry'))
    net.online = true
    net.respond = req => (req.body as { name: string }).name === 'Zły'
      ? { kind: 'error', status: 400, data: { errors: { amount: ['Kwota musi być większa od zera.'] } } }
      : { kind: 'ok', status: 200, data: trip() }

    await engine.flush()

    expect(engine.status.pending).toBe(0)
    expect(engine.status.failed).toEqual([expect.objectContaining({ label: 'Koszt Zły', error: 'Kwota musi być większa od zera.' })])
    expect((await engine.tripView('t1'))?.costs.map(c => c.name)).toEqual([]) // nieudana nie jest pokazywana
    await engine.discard(engine.status.failed[0].key!)
    expect(engine.status.failed).toEqual([])
  })

  it('usunięcie czegoś, czego już nie ma (404), uznaje za wykonane', async () => {
    net.online = false
    await engine.mutate({ kind: 'deleteCost', tripId: 't1', targetId: 'x', label: 'Usunięcie' })
    net.online = true
    net.respond = () => ({ kind: 'error', status: 404, data: { title: 'Nie znaleziono: koszt.' } })
    await engine.flush()
    expect(engine.status).toMatchObject({ pending: 0, failed: [] })
  })

  it('błąd serwera (5xx) przerywa wysyłkę – zmiana czeka na kolejną próbę', async () => {
    net.online = false
    await engine.mutate(cost('A'))
    net.online = true
    net.respond = () => ({ kind: 'error', status: 502, data: null })
    await engine.flush()
    expect(engine.status).toMatchObject({ pending: 1, online: false })
    expect(store.outbox[0].error).toContain('ponownie')
  })

  it('wyjazd utworzony offline jest na liście i ma szczegóły, zanim serwer go zapisze', async () => {
    net.online = false
    await engine.mutate({ kind: 'createTrip', tripId: 'n1', targetId: 'n1', label: 'Nowy',
      body: { name: 'Mazury', organized: false, plannedPayers: 4, organizers: 0 } })
    await engine.mutate(cost('Paliwo') && { ...cost('Paliwo'), tripId: 'n1' })

    expect((await engine.listView())?.map(t => [t.name, t.pending ?? false])).toEqual([['Narty', false], ['Mazury', true]])
    const view = await engine.tripView('n1')
    expect(view).toMatchObject({ name: 'Mazury', organized: false, pendingChanges: 2 })
    expect(view?.costs.map(c => c.name)).toEqual(['Paliwo'])
  })

  it('edycja i usunięcie offline zmieniają podgląd', async () => {
    await store.put('trip:t1', trip({ participants: [{ id: 'p1', fullName: 'Jan', amountDue: null, due: 700, paid: 0,
      remaining: 700, payments: [], flightIds: [], insurancePolicy: '', bookingCodes: [], personId: null, checkIn: [], organizer: false }] }), 'x')
    net.online = false
    await engine.mutate({ kind: 'saveParticipant', tripId: 't1', targetId: 'p1', isNew: false, label: 'Jan',
      body: { fullName: 'Jan Kowalski', amountDue: 500 } })
    await engine.mutate({ kind: 'addPayment', tripId: 't1', targetId: 'w1', parentId: 'p1', label: 'Wpłata',
      body: { amount: 200, paidOn: '2026-12-13' } })

    const p = (await engine.tripView('t1'))!.participants[0]
    expect(p).toMatchObject({ fullName: 'Jan Kowalski', amountDue: 500, pending: true })
    expect(p.payments).toEqual([{ id: 'w1', amount: 200, paidOn: '2026-12-13', pending: true }])

    await engine.mutate({ kind: 'deleteParticipant', tripId: 't1', targetId: 'p1', label: 'Usunięcie' })
    expect((await engine.tripView('t1'))!.participants).toEqual([])
    expect(net.sent).toEqual([])
    expect(store.outbox.map(o => o.kind)).toEqual(['saveParticipant', 'addPayment', 'deleteParticipant'])
  })

  it('odczyt bez sieci zostawia zapisane dane, a po powrocie sieci wysyła kolejkę', async () => {
    net.online = false
    expect(await engine.refreshTrip('t1')).toBe(false)
    expect((await engine.tripView('t1'))?.savedAt).toBe('2026-12-13T09:00:00Z')

    await engine.mutate(cost('A'))
    net.online = true
    expect(await engine.refreshTrip('t1')).toBe(true)
    await engine.flush()
    expect(engine.status.pending).toBe(0)
  })
})

describe('podgląd planu offline', () => {
  const item = (id: string, date: string | null, order: number) => ({
    id, date, order, time: null, title: id, description: '', kind: 'sightseeing' as const, durationMinutes: null,
    placeName: '', address: '', latitude: null, longitude: null, link: null, mapsLink: null,
  })
  const op = (kind: Op['kind'], targetId: string, body?: unknown): Op =>
    ({ kind, tripId: 't1', targetId, body, isNew: true, label: '', createdAt: '', status: 'pending' })

  it('nowy punkt trafia na koniec dnia, a nowy dzień do listy dni', () => {
    const d = trip({ days: ['2027-02-12'], planItems: [item('A', '2027-02-12', 0)] })
    const b = { ...item('B', '2027-02-13', 0) }
    const r = applyToTrip(d, op('savePlanItem', 'B', b), [])
    expect(r.days).toEqual(['2027-02-12', '2027-02-13'])
    const c = applyToTrip(r, op('savePlanItem', 'C', { ...item('C', '2027-02-12', 0) }), [])
    expect(c.planItems.find(i => i.id === 'C')).toMatchObject({ order: 1, pending: true })
  })

  it('przesunięcie zamienia sąsiadów w dniu', () => {
    const d = trip({ planItems: [item('A', '2027-02-12', 0), item('B', '2027-02-12', 1), item('X', null, 0)] })
    const r = applyToTrip(d, op('movePlanItem', 'B', { delta: -1 }), [])
    const order = r.planItems.filter(i => i.date === '2027-02-12').sort((a, b) => a.order - b.order).map(i => i.id)
    expect(order).toEqual(['B', 'A'])
    expect(applyToTrip(r, op('movePlanItem', 'B', { delta: -1 }), [])).toEqual(r)
  })
})

describe('podgląd wpłat na koszt offline', () => {
  const cost = { id: 'k1', categoryId: 'c', categoryName: 'Nocleg', name: 'Hotel', amount: 1362, currency: 'EUR', perPerson: false,
    unitPln: 5788.5, multiplier: 1, totalPln: 5788.5, total: 1362, paid: 408.6, remaining: 953.4, paidPln: 1736.55, remainingPln: 4051.95,
    payments: [{ id: 'p1', amount: 408.6, paidOn: '2026-12-01' }], dueDate: '2027-01-15', autoPay: true, payState: 'autoScheduled' as const }
  const op = (kind: Op['kind'], targetId: string, body?: unknown): Op =>
    ({ kind, tripId: 't1', targetId, parentId: 'k1', body, label: '', createdAt: '', status: 'pending' })

  it('„opłacone w całości” dodaje wpłatę na resztę podaną przez serwer', () => {
    const r = applyToTrip(trip({ costs: [cost] }), op('payCostRest', 'p2', { paidOn: '2027-01-20', amountPln: 4100 }), [])
    expect(r.costs[0].payments.at(-1)).toEqual({ id: 'p2', amount: 953.4, paidOn: '2027-01-20', amountPln: 4100, pending: true })
    expect(r.costs[0].pending).toBe(true)
  })

  it('edycja offline zachowuje termin i płatność automatyczną', () => {
    const r = applyToTrip(trip({ costs: [cost] }), { ...op('saveCost', 'k1', { categoryId: 'c', name: 'Hotel', amount: 1362, currency: 'EUR',
      perPerson: false, dueDate: '2027-02-15', autoPay: true }), parentId: undefined }, [])
    expect(r.costs[0]).toMatchObject({ dueDate: '2027-02-15', autoPay: true, pending: true, payments: cost.payments })
  })

  it('zmiana daty wpłaty na koszt', () => {
    const r = applyToTrip(trip({ costs: [cost] }), op('setCostPaymentDate', 'p1', { paidOn: '2026-12-05' }), [])
    expect(r.costs[0].payments).toEqual([{ id: 'p1', amount: 408.6, paidOn: '2026-12-05', pending: true }])
    expect(request(op('setCostPaymentDate', 'p1', { paidOn: '2026-12-05' }))).toEqual(
      { method: 'PUT', url: '/api/trips/t1/costs/k1/payments/p1', body: { paidOn: '2026-12-05' } })
  })

  it('uczestnik „opłacone w całości” z listy dostaje wpłatę na resztę', () => {
    const jan = { id: 'k1', fullName: 'Jan', amountDue: null, insurancePolicy: '', bookingCodes: [], personId: null, checkIn: [], organizer: false, due: 700, paid: 200, remaining: 500,
      payments: [{ id: 'p1', amount: 200, paidOn: '2026-11-01' }], flightIds: [] }
    const r = applyToTrip(trip({ participants: [jan] }), op('payParticipantRest', 'p2', { paidOn: '2026-12-13' }), [])
    expect(r.participants[0].payments.at(-1)).toEqual({ id: 'p2', amount: 500, paidOn: '2026-12-13', pending: true })
    const moved = applyToTrip(r, op('setPaymentDate', 'p2', { paidOn: '2026-12-01' }), [])
    expect(moved.participants[0].payments.at(-1)?.paidOn).toBe('2026-12-01')
    expect(request(op('payParticipantRest', 'p2', { paidOn: '2026-12-13' }))).toEqual(
      { method: 'POST', url: '/api/trips/t1/participants/k1/payments/rest', body: { paidOn: '2026-12-13', id: 'p2' } })
  })

  it('usunięcie wpłaty znika z podglądu', () => {
    const r = applyToTrip(trip({ costs: [cost] }), op('deleteCostPayment', 'p1'), [])
    expect(r.costs[0].payments).toEqual([])
  })

  it('wysyła wpłatę pod adres kosztu', () => {
    expect(request(op('addCostPayment', 'p3', { amount: 10, paidOn: '2027-01-01' }))).toEqual(
      { method: 'POST', url: '/api/trips/t1/costs/k1/payments', body: { amount: 10, paidOn: '2027-01-01', id: 'p3' } })
    expect(request(op('payCostRest', 'p4', { paidOn: '2027-01-01' })).url).toBe('/api/trips/t1/costs/k1/payments/rest')
  })
})

describe('kursy walut offline', () => {
  const op = (kind: Op['kind'], targetId: string, body?: unknown): Op =>
    ({ kind, tripId: 't1', targetId, body, label: '', createdAt: '', status: 'pending' })
  it('kurs wpisany ręcznie idzie do kolejki jako PUT i od razu widać go w podglądzie', () => {
    const o = op('setRate', 'DKK', { rate: 0.6 })
    expect(request({ ...o, tripId: 't1' })).toEqual({ method: 'PUT', url: '/api/trips/t1/rates/DKK', body: { rate: 0.6 } })
    const d = applyToTrip(trip({ currencies: [{ code: 'DKK', name: 'korona duńska', symbol: 'DKK', popular: true }] }), o, [])
    expect(d.rates).toEqual([{ code: 'DKK', name: 'korona duńska', symbol: 'DKK', inUse: false, rate: 0.6, nbpDate: null, pending: true }])
  })
})

describe('rezerwacje offline', () => {
  const op = (kind: Op['kind'], targetId: string, body?: unknown, isNew = true): Op =>
    ({ kind, tripId: 't1', targetId, isNew, body, label: '', createdAt: '', status: 'pending' })

  it('nowa rezerwacja idzie jako POST z Id i od razu widać ją z osobami', () => {
    const o = op('saveBooking', 'b1', { code: ' xnd qfy ', note: '', participantIds: ['k1'], flightIds: [] })
    expect(request(o)).toEqual({ method: 'POST', url: '/api/trips/t1/bookings', body: { ...o.body, id: 'b1' } })
    const jan = { id: 'k1', fullName: 'Jan', amountDue: null, insurancePolicy: '', bookingCodes: [], personId: null, checkIn: [], organizer: false, due: 0, paid: 0, remaining: 0, payments: [], flightIds: [] }
    const d = applyToTrip(trip({ participants: [jan] }), o, [])
    expect(d.bookings).toEqual([{ id: 'b1', code: 'XNDQFY', note: '', participantIds: ['k1'], flightIds: [], people: ['Jan'], pending: true }])
    expect(applyToTrip(d, op('deleteBooking', 'b1'), []).bookings).toEqual([])
  })
})
