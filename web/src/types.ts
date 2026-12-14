// Odpowiedzi API – wszystkie liczby są już wyliczone po stronie serwera (Domain).

/** „Sprawdź cenę”: podsumowanie przy innej cenie i liczba osób z kwotą indywidualną. */
export type PricePreview = { summary: Summary; individualCount: number }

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
  /** Koszty opłacone / zostało do opłacenia (zł). */
  costsPaid: number
  costsToPay: number
}

/** pending – zmiana czeka w kolejce na wysłanie (dane z serwera jeszcze jej nie uwzględniają). */
export type Period = { start: string | null; end: string | null; status: 'upcoming' | 'ongoing' | 'past' | 'noDates' }
export type TripListItem = { id: string; name: string; organized: boolean; summary: Summary; period: Period; pending?: boolean
  /** Zapisani (bez organizatorów) i limit miejsc – tylko organizowany. */
  signed?: number | null; maxPeople?: number | null
  /** Najpilniejsze przypomnienie o odprawie (open – odprawa już otwarta). */
  checkIn?: { text: string; open: boolean } | null
  /** Ile dni do wyjazdu (tylko nadchodzące; 0 – dziś). */
  daysUntil?: number | null
  /** Motyw ilustracji (stadium, mountains, beach, city, islands, lake). */
  theme?: string }

/** Odprawa osoby na lot (checklista organizatora). */
export type CheckInPerson = { participantId: string; fullName: string; done: boolean; doneBy: 'organizer' | 'participant' | null
  doneAt: string | null; hasPass: boolean; pending?: boolean }
export type FlightCheckIns = { flightId: string; number: string; routeText: string; timeText: string; opensAt: string
  opensBeforeHours: number; state: 'notYet' | 'open' | 'departed'; statusText: string; pending: number; people: CheckInPerson[] }
export type CheckInReminder = { flightId: string; text: string; open: boolean }

export type Cost = {
  id: string
  categoryId: string
  categoryName: string
  name: string
  amount: number
  /** Kod waluty: PLN, EUR, DKK… */
  currency: string
  perPerson: boolean
  unitPln: number
  multiplier: number
  totalPln: number
  /** Opłacenie – w walucie kosztu (total = kwota × osoby przy „za osobę”). */
  total: number
  paid: number
  remaining: number
  paidPln: number
  remainingPln: number
  payments: Payment[]
  /** Termin zapłaty reszty (przy płatności automatycznej – dzień pobrania z karty). */
  dueDate: string | null
  autoPay: boolean
  /** Koszt z ceny hotelu – kwotę zmienia się w hotelu. */
  hotelId?: string | null
  /** Stan względem terminu (wylicza serwer). */
  payState: PayState
  pending?: boolean
}

export type PayState = 'paid' | 'awaitingConfirmation' | 'overdue' | 'autoScheduled' | 'due' | 'noDate'

/** „Do opłacenia”: nieopłacone koszty w kolejności (grupy, terminy) i sumy w zł – liczy serwer. */
export type ToPay = {
  items: { costId: string; group: 'attention' | 'soon' | 'later' | 'noDate'; groupTitle: string }[]
  autoPln: number
  manualPln: number
  totalPln: number
}

/** amountPln – wpłata na koszt w obcej walucie: ile faktycznie zapłacono w zł. */
export type Payment = { id: string; amount: number; paidOn: string; amountPln?: number | null; pending?: boolean }

export type Participant = {
  id: string
  fullName: string
  amountDue: number | null
  due: number
  paid: number
  remaining: number
  payments: Payment[]
  flightIds: string[]
  insurancePolicy: string
  bookingCodes: string[]
  personId: string | null
  /** Uwagi do odprawy (brak dokumentu, dokument nieważny przed powrotem). */
  checkIn: string[]
  /** Organizator / rodzina organizatora – jedzie, nigdy nie płaci. */
  organizer: boolean
  pending?: boolean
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

/** Rezerwacja lotów: numer (PNR), osoby, loty (puste – wszystkie loty wyjazdu). */
export type Booking = { id: string; code: string; note: string; participantIds: string[]; flightIds: string[]; people: string[]; pending?: boolean }
export type BookingInput = { code: string; note: string; participantIds: string[]; flightIds: string[] }

/** „Na lotnisku najpóźniej o…” albo „Przesiadka: …”; names puste – dotyczy wszystkich lecących. */
export type AirportNote = { text: string; isConnection: boolean; beAtDate: string | null; beAt: string | null; names: string[] }
export type Insurance = { company: string; policy: string; phone: string }

export type Flight = FlightFields & {
  id: string
  timeText: string
  routeText: string
  link: string
  passengers: string[]
  bookings: { code: string; people: number }[]
  /** Lecący bez rezerwacji na ten lot (tylko gdy wyjazd ma jakieś rezerwacje). */
  withoutBooking: string[]
  airport: AirportNote[]
  pending?: boolean
}

export type HotelFields = {
  name: string
  address: string
  city: string
  checkIn: string | null
  checkOut: string | null
  latitude: number | null
  longitude: number | null
  mapsUrl: string | null
  /** Cena ręczna (gdy brak pokoi); przy pokojach cena = suma pokoi. */
  price: number | null
  currency: string
  rooms: RoomFields[]
}

export type RoomFields = { id: string; name: string; beds: number; description: string; price: number | null; participantIds: string[] }
export type Room = RoomFields & { people: string[] }

export type Hotel = Omit<HotelFields, 'rooms'> & {
  id: string; fullAddress: string; mapsLink: string; pending?: boolean
  rooms: Room[]
  /** Cena całkowita (ręczna albo suma pokoi) – wylicza serwer. */
  total: number | null
  roomIssues: string[]
  withoutRoom: string[]
  costId: string | null
}

export type PlanItemKind = 'sightseeing' | 'food' | 'activity' | 'transport' | 'other'

export type PlanItemFields = {
  /** null – „Do zaplanowania”. */
  date: string | null
  time: string | null
  title: string
  description: string
  kind: PlanItemKind
  durationMinutes: number | null
  placeName: string
  address: string
  latitude: number | null
  longitude: number | null
  link: string | null
}

export type PlanItem = PlanItemFields & { id: string; order: number; mapsLink: string | null; pending?: boolean }

export type Place = { name: string; address: string; city: string; latitude: number; longitude: number; mapsLink: string }

export type NearbyOrigin = { label: string; latitude: number; longitude: number; source: 'hotel' | 'plan' }
export type NearbySetup = { origins: NearbyOrigin[]; kinds: { key: string; label: string }[]; radiusesKm: number[] }
export type ForecastDay = { date: string; day: string; icon: string; text: string; max: number | null; min: number | null; rainChance: number | null }
export type WeatherPlace = { name: string; from: string; to: string; mode: 'forecast' | 'climate' | 'none'; climateText: string | null; days: ForecastDay[] }
export type WeatherInfo = { places: WeatherPlace[] }

export type Meeting = { place: string; date: string | null; time: string | null; note: string; text: string | null; mapsLink: string | null }
export type Announcement = { id: string; text: string; createdAt: string; whatsApp: string; pending?: boolean }

export type WikiSummary = { title: string; extract: string; imageUrl: string | null; url: string }

export type NearbyResult = {
  name: string; address: string; latitude: number; longitude: number
  kind: string; kindLabel: string; planKind: PlanItemKind
  distanceKm: number; distanceText: string; inPlan: boolean
  website: string | null; openingHours: string | null; mapsLink: string
  /** Krótki opis z Wikidanych (np. „amfiteatr rzymski w Weronie”) i artykuł w Wikipedii (pl, en albo w języku miejsca). */
  description?: string | null; wikiLang?: string | null; wikiTitle?: string | null
}

export type TripDetails = {
  id: string
  name: string
  organized: boolean
  plannedPayers: number
  organizers: number
  /** Kursy walut wyjazdu (zł za 1 jednostkę); nbpDate null – wpisany ręcznie. */
  rates: Rate[]
  /** Waluty użyte w kosztach bez kursu (liczą się jako 0 zł). */
  missingRates: string[]
  currencies: CurrencyInfo[]
  insurance: Insurance
  bookings: Booking[]
  pricePerPerson: number
  targetProfit: number
  summary: Summary
  costs: Cost[]
  participants: Participant[]
  flights: Flight[]
  hotels: Hotel[]
  startDate: string | null
  endDate: string | null
  /** Daty z lotów i hoteli – podpowiedź, gdy wyjazd nie ma dat. */
  suggestedStart: string | null
  suggestedEnd: string | null
  /** Dni planu (wylicza serwer). */
  days: string[]
  planItems: PlanItem[]
  toPay: ToPay
  period: Period
  /** Trasa dnia w Mapach Google (tylko dni z miejscami). */
  dayRoutes: DayRoute[]
  /** Checklista odpraw (każdy lot z lecącymi) i przypomnienia. */
  checkIns: FlightCheckIns[]
  checkInReminders: CheckInReminder[]
  /** Udostępnianie: strona gościa i „Budżet potwierdzony” w panelu. */
  guests: GuestInfo
  /** Motyw ilustracji: theme – używany, chosen – wybrany ręcznie (null – dobierany sam). */
  theme: { theme: string; chosen: string | null }
  /** Zbiórka i ogłoszenia dla uczestników (panel). */
  meeting?: Meeting | null
  announcements?: Announcement[]
  /** „Co zabrać” – jedna pozycja w linii; podpowiedzi do motywu (bez tego, co już jest). */
  packing?: string
  packingSuggestions?: string[]
  tickets?: { id: string; title: string; participantId: string | null; participantName: string | null; contentType: string; size: number; uploadedAt: string }[]
  /** Liczba zmian w kolejce – podsumowanie jest wtedy nieaktualne. */
  pendingChanges?: number
  /** Kiedy pobrano dane z serwera. */
  savedAt?: string | null
}

export type Category = { id: string; name: string; builtIn: boolean; inUse: boolean; pending?: boolean }

export type TripInput = {
  name: string
  organized: boolean
  plannedPayers: number
  organizers: number
  pricePerPerson?: number
  targetProfit?: number
  startDate?: string | null
  endDate?: string | null
}

export type CostInput = {
  categoryId: string; name: string; amount: number; currency: string; perPerson: boolean
  dueDate: string | null; autoPay: boolean
}

export type Rate = { code: string; name: string; symbol: string; rate: number; nbpDate: string | null; inUse: boolean; pending?: boolean }
export type CurrencyInfo = { code: string; name: string; symbol: string; popular: boolean }

export type ImportedItem = {
  date: string | null; time: string | null; title: string; kind: PlanItemKind; durationMinutes: number | null
  placeName: string; address: string; description: string; link: string | null
}
export type ImportPreview = { items: ImportedItem[]; warnings: string[] }
/** Import lotów, uczestników, hoteli i kosztów z Claude (podgląd z serwera). Ref: istniejący (existingId) albo z importu (index). */
export type ImportRef = { existingId: string | null; index: number | null }
export type ImportPayment = { amount: number; paidOn: string | null; amountPln: number | null }
export type ImportFlight = FlightFields & { exists: boolean }
export type ImportParticipant = {
  fullName: string; organizer: boolean; amountDue: number | null; bookingCode: string | null; flights: ImportRef[]
  payments: ImportPayment[]; existingParticipantId: string | null; personId: string | null
}
export type ImportRoom = { name: string; beds: number; description: string; price: number | null; people: ImportRef[]; peopleNames: string[] }
export type ImportHotel = {
  name: string; address: string; city: string; checkIn: string | null; checkOut: string | null; price: number | null; currency: string
  rooms: ImportRoom[]; exists: boolean
}
export type ImportCost = {
  categoryId: string; categoryName: string; name: string; amount: number; currency: string; perPerson: boolean
  dueDate: string | null; payments: ImportPayment[]; exists: boolean
}
export type TripImport = { flights: ImportFlight[]; participants: ImportParticipant[]; hotels: ImportHotel[]; costs: ImportCost[]; warnings: string[] }
/** Co zaznaczono do importu – indeksy w sekcjach. */
export type ImportChoice = { flights: number[]; participants: number[]; hotels: number[]; costs: number[] }

export type ImportDone = { trip: TripDetails; added: number; pinned: number; warnings: string[] }

// --- Baza osób (bez PESEL-u i numerów dokumentów – te tylko przez „Pokaż”) ---
export type DocumentKind = 'idCard' | 'passport'
export type PersonDocument = { id: string; kind: DocumentKind; expiresOn: string | null; hasNumber: boolean }
export type Person = {
  id: string; firstName: string; lastName: string; fullName: string; birthDate: string | null; phone: string; note: string
  hasPesel: boolean; documents: PersonDocument[]; trips: { id: string; name: string; period: Period }[]
}
/** pesel / number: null – bez zmian (nie odsłonięte), '' – usuń. */
export type PersonInput = {
  firstName: string; lastName: string; birthDate: string | null; pesel: string | null; phone: string; note: string
  documents: { id: string | null; kind: DocumentKind; number: string | null; expiresOn: string | null }[]
}
export type PersonSecret = { pesel: string; documents: { id: string; number: string }[] }

// --- Panel uczestnika (osobisty link): bez kwot, PESEL-u, numerów dokumentów i cudzych rezerwacji ---
export type Organizer = { name: string; phone: string; whatsApp: string }
export type PanelFlight = Omit<Flight, 'passengers' | 'bookings' | 'withoutBooking' | 'airport' | 'pending'> & {
  airport: AirportNote | null; bookingCodes: string[]; checkInUrl: string; checkInOpensAt: string; checkInOpen: boolean
  checkInOpensBeforeHours: number; checkInDone: boolean; hasPass: boolean; canUploadPass: boolean
}
export type PanelHotel = {
  id: string; name: string; fullAddress: string; checkIn: string | null; checkOut: string | null
  latitude: number | null; longitude: number | null; mapsLink: string
  myRoom: { name: string; beds: number; description: string; roommates: string[] } | null
}
export type PanelTrip = {
  id: string; name: string; period: Period; flights: PanelFlight[]; hotels: PanelHotel[]; companions: string[]
  insurance: Insurance | null; ownPolicy: string; days: string[]; planItems: PlanItem[]; dayRoutes: DayRoute[]
  daysUntil: number | null; nextDepartureId: string | null
  /** Własna dopłata: confirmed=false – „do potwierdzenia”; null – organizator. */
  toPay: { confirmed: boolean; remaining: number | null; paid: number | null } | null
  theme: string
  /** „Zaliczka 500 zł do 20.03.2027” (organizator – brak). */
  depositText?: string | null
  meeting?: Meeting | null
  announcements?: { id: string; text: string; createdAt: string }[]
  packing?: string[]
  tickets?: { id: string; title: string; shared: boolean; contentType: string }[]
}
export type Panel = {
  firstName: string; fullName: string; organizer: Organizer
  documents: { kind: DocumentKind; expiresOn: string | null; warning: string | null }[]
  nearest: PanelTrip | null; upcoming: PanelTrip[]; history: PanelTrip[]
  /** Wyjazdy, na które osoba nie jest zapisana (to samo, co widzi gość). */
  otherTrips: GuestTrip[]
}

/** Udostępnianie wyjazdu; signed – zapisani bez organizatorów. */
export type GuestInfo = { maxPeople: number; guestPrice: number | null; showToGuests: boolean; budgetConfirmed: boolean; signed: number
  included: string; excluded: string; document: 'idCard' | 'passport' | null; signupDeadline: string | null
  deposit: number | null; depositDue: string | null }
export type GuestInfoInput = Omit<GuestInfo, 'signed'>
/** Wyjazd na stronie gościa – bez imion, lotów i kosztów. */
export type GuestTrip = { id: string; name: string; period: Period; daysUntil: number | null; cities: string[]; hotels: string[]
  guestPrice: number | null; signed: number; maxPeople: number; full: boolean; theme: string
  /** „Zostały 2 miejsca”, „Brak miejsc – lista rezerwowa”, „Zapisy zakończone” (urgent – na czerwono). */
  availability?: string | null; urgent?: boolean; deadlineText?: string | null; depositText?: string | null }
export type GuestTripDetails = { trip: GuestTrip; included: string[]; excluded: string[]; document: string | null
  program: { date: string; items: string[] }[] }
export type GuestPage = { organizer: Organizer; trips: GuestTrip[] }
export type MessageItem = { id: string; personId: string; personName: string; tripId: string | null; tripName: string | null
  text: string; createdAt: string; read: boolean }

export type DayRoute = { date: string; link: string; stops: number; skipped: number }
