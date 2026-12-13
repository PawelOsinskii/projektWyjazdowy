# Wyjazdy

Wymagane: .NET SDK 10, Node.js 22+, Docker Desktop.

**Szybki start:** dwuklik na `start.cmd` (baza + API + frontend w osobnych oknach, zmiany w kodzie wczytują się same).
Z telefonu w tej samej sieci Wi-Fi: `start.cmd -Telefon`. Zatrzymanie: zamknij okna „Wyjazdy - API” i „Wyjazdy - frontend”.

Ręcznie:

    docker compose up -d
    dotnet tool restore
    dotnet test tests/Tests
    dotnet run --project src/Api --urls http://localhost:5000
    cd web && npm install && npm run dev

Frontend: http://localhost:5173 (proxy `/api` → `http://localhost:5000`, inny adres: zmienna `API_URL`).

API przy starcie samo nakłada brakujące migracje na bazę `wyjazdy`.
Testy integracyjne używają osobnej bazy `wyjazdy_tests` w tym samym kontenerze (kasowanej przy każdym przebiegu);
inny serwer można wskazać zmienną `WYJAZDY_TEST_DB` (pełny connection string).

## Klucze usług zewnętrznych (opcjonalne)

Bez kluczy wszystko działa, tylko loty i hotele wpisuje się ręcznie. Klucze trzymamy w user-secrets (poza repozytorium):

    dotnet user-secrets set "AeroDataBox:ApiKey" "<klucz RapidAPI>" --project src/Api
    dotnet user-secrets set "GooglePlaces:ApiKey" "<klucz Google>" --project src/Api

Po ustawieniu klucza uruchom API ponownie (zamknij okno „Wyjazdy - API” i odpal `start.cmd`).

- **AeroDataBox** (pobieranie lotu po numerze i dacie): konto na rapidapi.com → API „AeroDataBox” → subskrypcja planu Basic
  → skopiuj `X-RapidAPI-Key`. Sprawdź limit i warunki planu (darmowy może być tylko niekomercyjny).
- **Google Places API (New)** (wyszukiwanie hotelu, miniaturka, link do Map): console.cloud.google.com → nowy projekt
  → podpięte rozliczenia (karta) → „APIs & Services” → włącz „Places API (New)” → „Credentials” → „Create API key”
  → ogranicz klucz do „Places API (New)”. Warto ustawić alert budżetu (Billing → Budgets) np. na 5 zł.

## Migracje (EF Core)

Po zmianie modelu w `src/Domain` lub konfiguracji w `src/Api/Data/Db.cs`:

    dotnet ef migrations add NazwaZmiany --project src/Api -o Data/Migrations

Jeśli `dotnet run` trzyma pliki w `bin/Debug`, zatrzymaj API albo dodaj `--configuration Release`.
Wyczyszczenie lokalnej bazy: `dotnet ef database drop --project src/Api` (przy następnym starcie API powstanie od nowa).

Uwaga: brak logowania — nie wystawiaj na serwer publiczny.

Dalej: logowanie i zespoły, loty i hotele, historia zmian, tryb offline (PWA + synchronizacja), testy frontendu.
