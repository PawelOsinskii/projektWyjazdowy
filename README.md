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



Dalej: logowanie i zespoły, loty i hotele, historia zmian, tryb offline (PWA + synchronizacja), testy frontendu.

## Logowanie organizatora
Pierwsze uruchomienie pokazuje „Załóż konto organizatora” (e-mail + hasło min. 10 znaków). Konto da się założyć tylko
na komputerze z aplikacją (localhost) albo z kodem `Auth:SetupCode` ustawionym na serwerze – i tylko gdy żadnego konta jeszcze nie ma.
Bez logowania działa wyłącznie panel uczestnika (`#/u/{kod}`) i mapa. Zmiana hasła: ⚙️ Konto (wylogowuje inne urządzenia).

## Wdrożenie: Google Cloud Run + baza Neon
Obraz: `Dockerfile` (API + frontend). Sekrety tylko w Google Secret Manager, nigdy w repozytorium.

1. **Baza (Neon, darmowa):** neon.com → projekt w regionie *AWS Europe Central 1 (Frankfurt)* (u nas Postgres 18; skrypty kopii używają narzędzi 18 w osobnym kontenerze).
   Skopiuj dane: załóż konto organizatora lokalnie, potem `.\deploy\copy-db.ps1` (wkleja się adres `postgresql://…?sslmode=require`).
2. **Projekt Google Cloud** z kontem rozliczeniowym, region `europe-west3` (Frankfurt). W Cloud Shell albo z `gcloud`:
   ```
   gcloud services enable run.googleapis.com cloudbuild.googleapis.com artifactregistry.googleapis.com secretmanager.googleapis.com
   ```
3. **Sekrety** (wartości wpisujesz sam; klucz szyfrowania MUSI być ten sam co lokalnie – `dotnet user-secrets list --project src/Api`):
   ```
   gcloud secrets create db-connection --data-file=-          # Host=…;Database=…;Username=…;Password=…;SSL Mode=Require
   gcloud secrets create encryption-key --data-file=-
   gcloud secrets create geoapify-key --data-file=-
   ```
   Kontu usługi Cloud Run (`PROJECT_NUMBER-compute@developer.gserviceaccount.com`) nadaj rolę *Secret Manager Secret Accessor*.
4. **Uruchomienie** (z folderu projektu; buduje obraz w chmurze):
   ```
   gcloud run deploy wyjazdy --source . --region europe-west3 --allow-unauthenticated \
     --cpu 1 --memory 512Mi --min-instances 0 --max-instances 1 \
     --set-secrets ConnectionStrings__Db=db-connection:latest,Encryption__Key=encryption-key:latest,Geoapify__ApiKey=geoapify-key:latest
   ```
   Adres aplikacji: `https://wyjazdy-….run.app` (dopiero od tego momentu linki uczestników działają z każdego telefonu).
5. **Bezpiecznik kosztów (5 zł):** budżet sam niczego nie blokuje – tylko powiadamia. Funkcja `deploy/billing-guard` po przekroczeniu
   budżetu odłącza płatności od projektu (aplikacja staje; dane są bezpieczne w Neon):
   ```
   gcloud pubsub topics create budget-alerts
   gcloud functions deploy billing-guard --gen2 --region europe-west3 --runtime python312 --source deploy/billing-guard \
     --entry-point stop_billing --trigger-topic budget-alerts --set-env-vars SIMULATE=true
   gcloud billing budgets create --billing-account=KONTO --display-name="Wyjazdy 5 zł" --budget-amount=5PLN \
     --threshold-rule=percent=0.5 --threshold-rule=percent=1.0 --filter-projects=projects/PROJEKT \
     --notifications-rule-pubsub-topic=projects/PROJEKT/topics/budget-alerts
   ```
   Kontu usługi funkcji nadaj rolę *Billing Account Administrator* na koncie rozliczeniowym. Po sprawdzeniu w logach,
   że symulacja działa, ustaw `SIMULATE=false`. Dane o kosztach docierają z opóźnieniem – rachunek może przekroczyć 5 zł o kilka złotych.

