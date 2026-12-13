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

## Offline (PWA)

Aplikację można zainstalować na telefonie („Dodaj do ekranu głównego”). Bez internetu pokazuje ostatnio pobrane dane,
a zmiany (koszty, uczestnicy, wpłaty, loty, hotele, ustawienia) zapisuje w telefonie i wysyła sama po powrocie sieci.
Podsumowanie przelicza tylko serwer – do czasu wysłania zmian jest oznaczone jako nieaktualne.

- Testy kolejki offline: `cd web && npm test` (vitest).
- Service worker działa tylko w wersji zbudowanej i tylko na `localhost` albo `https`:
  `cd web && npm run build && npx vite preview` → http://localhost:4173.
  Na telefonie pod `http://192.168…` dane i kolejka działają, ale instalacja i otwieranie bez sieci wymagają https.

## Klucz szyfrowania danych osób (wymagany)

PESEL i numery dokumentów są w bazie zaszyfrowane (AES-256-GCM). Bez klucza API nie wystartuje.
Jednorazowo na każdym komputerze / serwerze (32 losowe bajty w base64):

    dotnet user-secrets set "Encryption:Key" "<32 bajty w base64>" --project src/Api

Na serwerze – zmienna środowiskowa `Encryption__Key`. **Zrób kopię klucza** (np. w menedżerze haseł):
bez niego zaszyfrowanych PESEL-i i numerów dokumentów nie da się odczytać. Kopia bazy bez klucza ich nie zawiera w jawnej postaci.

## Klucze usług zewnętrznych (opcjonalne)

Bez kluczy wszystko działa, tylko loty i hotele wpisuje się ręcznie. Klucze trzymamy w user-secrets (poza repozytorium):

    dotnet user-secrets set "AeroDataBox:ApiKey" "<klucz RapidAPI>" --project src/Api
    dotnet user-secrets set "Geoapify:ApiKey" "<klucz Geoapify>" --project src/Api

Po ustawieniu klucza uruchom API ponownie (zamknij okno „Wyjazdy - API” i odpal `start.cmd`).

- **AeroDataBox** (pobieranie lotu po numerze i dacie): konto na rapidapi.com → API „AeroDataBox” → subskrypcja planu Basic
  → skopiuj `X-RapidAPI-Key`. Sprawdź limit i warunki planu (darmowy może być tylko niekomercyjny).
- **Geoapify** (wyszukiwanie adresu hotelu i dokładna pinezka, darmowe do 3000 zapytań dziennie, bez karty):
  konto na myprojects.geoapify.com → „Create a project” → skopiuj klucz API.

## Migracje (EF Core)

Po zmianie modelu w `src/Domain` lub konfiguracji w `src/Api/Data/Db.cs`:

    dotnet ef migrations add NazwaZmiany --project src/Api -o Data/Migrations

Jeśli `dotnet run` trzyma pliki w `bin/Debug`, zatrzymaj API albo dodaj `--configuration Release`.
Wyczyszczenie lokalnej bazy: `dotnet ef database drop --project src/Api` (przy następnym starcie API powstanie od nowa).

Uwaga: brak logowania — nie wystawiaj na serwer publiczny.

Dalej: logowanie i zespoły, loty i hotele, historia zmian, tryb offline (PWA + synchronizacja), testy frontendu.
