# Trip Organizer

**A mobile-first web app for people who organize trips for others: sports trips, group getaways and family holidays.**
It covers the whole trip in one place, from the budget and the participants' payments to flights, hotels, a day-by-day plan with a map,
and a personal page for every traveller.

> 🇵🇱 Aplikacja dla organizatora wyjazdów (głównie sportowych) i wyjazdów rodzinnych: koszty, wpłaty uczestników, zysk, loty, hotele,
> plan dnia z mapą oraz osobisty panel dla każdego uczestnika. Interfejs aplikacji jest po polsku.

<p align="center">
  <img src="docs/screenshots/trips.png" width="24%" alt="Trip list" />
  <img src="docs/screenshots/summary.png" width="24%" alt="Trip budget and profit" />
  <img src="docs/screenshots/map.png" width="24%" alt="Plan on a map" />
  <img src="docs/screenshots/panel.png" width="24%" alt="Participant panel (dark mode)" />
</p>

## Why it exists

I organize trips, mostly to football matches abroad, for groups of friends and acquaintances. Before this app, the trip lived in a spreadsheet
(who paid, what the flights cost, what it costs per person), in WhatsApp threads ("what time do we have to be at the airport?")
and in my head. Trip Organizer replaces all three:

- **for the organizer:** the budget and the profit, always up to date, also offline on a phone at the airport;
- **for the travellers:** one personal link with everything they need: flights, check-in, hotel and room, the plan, the meeting point and documents;
- **for people thinking about joining:** a public page with upcoming trips, prices, free places and what is included.

## Features

### Organizer
- **Two kinds of trips.** *Organized* trips have participants, payments and profit. *Family* trips only show total cost and cost per person.
- **Costs and money:**
  - costs per group or per person, in PLN or any currency from the Polish National Bank (NBP) table;
  - exchange rates fetched and refreshed daily;
  - several payments per cost, with the amount actually charged to the card in PLN.
- **Payment schedule:**
  - due dates and automatic card payments, with a "to pay" view: overdue, next 30 days, later;
  - CSV export.
- **Participants:**
  - individual prices, multiple payments, "paid in full" with one tap;
  - organizers who travel but never pay.
- **Pricing:** live summary of payments, profit today and profit after all payments, a suggested price, and "what if" pricing that
  shows the effect of a different price without saving anything.
- **People database:**
  - PESEL and document numbers encrypted with AES-256-GCM;
  - document expiry warnings before the trip.
- **Flights and bookings:**
  - flights with booking codes (PNR) shared by any group of people;
  - "be at the airport by" time and connection detection;
  - check-in checklist per person and per flight, with reminders.
- **Hotels and rooms:** hotels with exact pins (Geoapify geocoding) and rooms with beds, prices and who sleeps where.
- **Day-by-day plan:**
  - nearby attractions with Wikipedia descriptions;
  - Leaflet map with pins coloured by day and the day's route in Google Maps;
  - weather: a forecast, or typical weather from 10 years of history for trips further ahead.
- **Sharing:**
  - WhatsApp message (plan, flights with travellers, hotels; never money);
  - print / PDF view;
  - `.ics` calendar;
  - a prompt for Claude with an import of its JSON answer (plan, flights, participants, hotels, costs) and a preview before saving.

### Traveller (personal link, no password)
- Home page with the next trip, a countdown, departure time and **"be at the airport by 05:45"**.
- Own flights and booking codes, airline-specific online check-in window (Ryanair 72 h, Wizz Air 24 h, others 36 h),
  "check-in done" and own boarding pass upload.
- Hotel and room-mates, the plan with a map, weather, insurance, document expiry dates.
- Meeting point, organizer announcements (new ones highlighted), packing list ticked off locally, tickets and vouchers.
- Calendar subscription (iPhone / Google Calendar) and what is left to pay, once the organizer confirms the budget.
- Never sees costs, profit, other people's amounts, PESEL or document numbers. Integration tests check this.

### Guest page (one shared link)
- Upcoming trips with dates, cities, hotels, the guest price and "8/12 signed up".
- A page for each trip: what is included, required document, signup deadline, deposit, typical weather and program.
- "Only 2 places left", "Waiting list" and "Signups closed" are computed on the server. "I want to go" opens WhatsApp to the organizers.

<p align="center">
  <img src="docs/screenshots/costs.png" width="24%" alt="Costs in dark mode" />
  <img src="docs/screenshots/participants.png" width="24%" alt="Participants and payments" />
  <img src="docs/screenshots/guest.png" width="24%" alt="Guest trip page" />
</p>
<p align="center"><img src="docs/screenshots/desktop.png" width="80%" alt="Desktop view" /></p>

<sub>Screenshots use made-up demo data.</sub>

## Tech stack

| Layer | Technology |
|---|---|
| Domain | C# / .NET 10: pure calculation model, no database or HTTP dependencies |
| API | ASP.NET Core minimal API, EF Core, PostgreSQL, migrations |
| Frontend | React, TypeScript, Vite, PWA (service worker, IndexedDB), Leaflet (lazy-loaded) |
| Tests | xUnit (unit and integration with `WebApplicationFactory`), Vitest |
| Infrastructure | Docker, Google Cloud Run, Neon Postgres, Secret Manager, budget kill-switch (Cloud Function) |
| External services | NBP exchange rates, Geoapify (geocoding, places, map tiles), Wikipedia/Wikidata, Open-Meteo |

```mermaid
flowchart LR
  subgraph Browser["Phone / browser (PWA)"]
    UI[React UI] --> Q[Offline queue<br/>IndexedDB]
  end
  Q -->|sync when online| API
  subgraph Server["Cloud Run container"]
    API[ASP.NET Core API] --> D[Domain<br/>all calculations]
    API --> DB[(PostgreSQL)]
    API --> EXT[NBP · Geoapify · Wikipedia · Open-Meteo]
  end
```

## Engineering highlights

- **All business logic in one place.** Budget, profit, suggested price, payment status, check-in windows, which flights and rooms a person sees,
  free places, weather and the theme of the trip illustration are computed in `src/Domain`. They are covered by unit tests and not
  duplicated in the API or the UI. The domain is ready to be reused by a future native app.
- **Offline-first.** The app is used at airports with poor signal. Changes go to an outbox in IndexedDB and are sent in order when the
  connection returns. POST requests carry client-generated IDs, so a retry never creates duplicates. Until the server recalculates, the UI
  marks totals as outdated and does not try to compute money itself.
- **Money done carefully.** `decimal` everywhere and `numeric(12,2)` in the database. Foreign-currency payments keep the real PLN amount
  charged to the card, so later exchange rate changes only affect the unpaid part.
- **Privacy by design:**
  - participant and guest pages use separate, reduced DTOs, with tests asserting that no costs, prices, PESEL or other people's bookings leak;
  - access links are 24 random bytes, stored as a SHA-256 hash plus an encrypted copy, and can be revoked;
  - boarding passes and tickets are validated by content (magic bytes, max 5 MB) and deleted 36 hours after the return.
- **Time zones.** Flight times are local airport time. About 250 airports are mapped to IANA zones, so check-in opening times and
  calendar events are correct across countries.
- **Cost control.** Cloud Run scales to zero. A budget alert is wired to a Cloud Function that detaches billing above a fixed limit,
  and external API results are cached to stay within free tiers.
- **400+ automated tests.** Domain rules, API integration tests on a real PostgreSQL database, and the offline queue in Vitest.

## Project structure

```
src/Domain      calculation model and rules (pure C#)
src/Api         minimal API, EF Core, migrations, external clients, background jobs
web             React + TypeScript PWA (organizer app, participant panel, guest page)
tests/Tests     xUnit: domain unit tests and API integration tests
deploy          database copy/backup scripts, Cloud Run notes, billing kill-switch
docs            setup and deployment guide (Polish), screenshots
```

## Running locally

Requirements: .NET SDK 10, Node.js 22+, Docker Desktop.

```bash
docker compose up -d                                   # PostgreSQL
dotnet user-secrets set "Encryption:Key" "<32 random bytes in base64>" --project src/Api
dotnet run --project src/Api --urls http://localhost:5000
cd web && npm install && npm run dev                   # http://localhost:5173
```

```bash
dotnet test tests/Tests      # unit + integration tests (uses a separate wyjazdy_tests database)
cd web && npm test           # offline queue tests
```

On Windows, `start.cmd` starts the database, the API and the frontend in one go. Optional API keys, migrations and the Google Cloud
deployment are described in [docs/setup.md](docs/setup.md) (in Polish).

## About

Designed and built by Paweł Osiński as a real tool for the trips I organize. It was developed with
[Claude Code](https://claude.com/claude-code) as an AI pair programmer: I made the product decisions, reviewed the changes
and use the app to plan real trips.

Licensed under the [MIT License](LICENSE).
