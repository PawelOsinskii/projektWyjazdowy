# Wyjazdy – aplikacja do kosztów i organizacji wyjazdów

Aplikacja webowa dla organizatora wyjazdów (głównie sportowych) i wyjazdów rodzinnych.
Używana na komputerze i w przeglądarce telefonu, często w podróży przy słabym internecie.

## Stack
- `src/Domain` – model i obliczenia (czysty C#, bez zależności od bazy i HTTP)
- `src/Api` – ASP.NET Core minimal API + EF Core + PostgreSQL (Docker, `docker-compose.yml`)
- `web` – React + TypeScript + Vite (proxy `/api` → `http://localhost:5000`)
- `tests/Tests` – xUnit
- Środowisko: Windows, bez Maca. Uruchamianie opisane w `README.md` i `docs/setup.md`.

## Zasady pracy
- Najpierw pokaż plan, potem zmieniaj kod. Małe kroki, po każdym `dotnet test` i `npm run build`.
- Logika i obliczenia tylko w `Domain` (później posłuży też aplikacji mobilnej). API i frontend bez wyliczeń.
- Każda reguła obliczeń ma test jednostkowy. Nowe endpointy – testy integracyjne (WebApplicationFactory).
- Pieniądze zawsze `decimal` (w bazie `numeric(12,2)`), nigdy `double`/`float`.
- Zmiany schematu bazy tylko przez migracje EF Core.
- Walidacja danych w API (kwoty > 0, wymagane nazwy), czytelne błędy.
- Interfejs po polsku, mobile-first, działa w trybie jasnym i ciemnym.
- Bez sekretów w repozytorium (hasła i klucze w user-secrets lub zmiennych środowiskowych).
- Nie dodawaj dużych bibliotek bez pytania.

## Dwa rodzaje wyjazdu
**Organizowany** – organizator zbiera pieniądze od uczestników i chce widzieć, ile zarobił.
**Rodzinny** – tylko suma kosztów i koszt na osobę, bez wpłat i zysku.

## Reguły obliczeń
- Płacący = max(planowana liczba płacących, liczba uczestników na liście).
- Organizatorzy jadą, ale nie płacą. Przykład: 8 płacących + 2 organizatorów = 10 osób, koszty dzielą się na 8.
- Koszt „za osobę” mnoży się przez wszystkie osoby (płacący + organizatorzy). Koszt „za grupę” liczy się raz.
- Koszt w dowolnej walucie z tabeli A NBP przeliczany po kursie wyjazdu (jeden kurs na walutę na wyjazd, zaokrąglenie do grosza).
  Kurs pobiera się sam z NBP przy pierwszym koszcie w walucie; można go odświeżyć z NBP albo wpisać ręcznie. Waluta bez kursu = 0 zł + ostrzeżenie.
  Codziennie od 12:00 serwer odświeża kursy z NBP w wyjazdach, które się nie skończyły (kursów wpisanych ręcznie nie rusza).
- Uczestnik ma indywidualną kwotę do zapłaty; jeśli jej nie ma, obowiązuje cena od osoby wyjazdu.
- Uczestnik może być organizatorem / rodziną organizatora: jedzie, nigdy nie płaci (do zapłaty 0), nie liczy się do płacących.
  Organizatorzy = max(liczba z ustawień, organizatorzy na liście).
- Hotel: cena całkowita wpisana ręcznie albo – gdy ma pokoje – suma cen pokoi (wtedy bez ceny ręcznej). Cena tworzy koszt
  „Nocleg” za grupę (kwotę, walutę i nazwę zmienia się tylko w hotelu; koszt z wpłatami blokuje usunięcie ceny / hotelu i zmianę waluty).
  Pokój: nazwa, liczba miejsc, opis (łóżko), cena, dowolne osoby (nie każdy musi mieć pokój); ostrzeżenia: za dużo osób, osoba w dwóch pokojach.
  Pokoje z imionami (bez cen) na WhatsAppie i w wydruku.
- Wpłaty to osobne rekordy (kwota, data), nie jedna suma.
- „Opłacone” z listy (koszt, uczestnik) = wpłata na całą resztę z dzisiejszą datą; datę wpłaty można potem zmienić.
- Do zapłaty = max(0, kwota do zapłaty − suma wpłat).
- Zysk na dziś = suma wpłat − koszty. Zysk po pełnych wpłatach = suma kwot do zapłaty − koszty.
- Sugerowana cena = (koszty + zakładany zysk) / płacący, zaokrąglona w górę do 10 zł.
- „Sprawdź cenę”: podsumowanie przy innej cenie od osoby liczy Domain (nic nie zapisuje); „Ustaw dla wszystkich” zapisuje cenę,
  opcjonalnie także zamiast kwot indywidualnych.
- Koszt może mieć kilka wpłat (kwota w walucie kosztu, data). Zostało do zapłaty = max(0, kwota kosztu × osoby (przy „za osobę”) − suma wpłat).
  „Opłacone w całości” = wpłata na całą resztę z podaną datą. Wpłata na koszt w obcej walucie wymaga kwoty faktycznie
  zapłaconej w zł (ile pobrało z karty) – bez niej nie da się oznaczyć opłacenia. Koszt w budżecie = suma zapłaconych zł
  + nieopłacona reszta po bieżącym kursie (kurs zmienia tylko nieopłaconą część). Podsumowanie pokazuje koszty opłacone
  i do opłacenia (oba rodzaje wyjazdu).
- Koszt może mieć termin płatności i znacznik „płatność automatyczna” (np. karta w Bookingu; wtedy termin wymagany).
  Stan liczy Domain względem dzisiejszej daty: płatność automatyczna po terminie NIE jest oznaczana sama jako opłacona –
  czeka na „Opłatę pobrano” (= opłacone w całości z dniem pobrania); ręczna po terminie = zaległa.
  „Do opłacenia”: wymaga uwagi → najbliższe 30 dni → później → bez terminu; sumy: pobierze się automatycznie / do zapłacenia ręcznie.

- Lot: „na lotnisku najpóźniej” = wylot − 1,5 h. Przesiadka (inny lot przylatuje na lotnisko wylotu najwyżej 12 h wcześniej;
  po kodzie lotniska, bez kodów po mieście) – zamiast godziny czas przesiadki. Liczone dla każdego lecącego po jego lotach.
- Rezerwacje lotów: numer (PNR) + dowolne osoby + loty (bez lotów = wszystkie). Przy locie podpowiedź „bez rezerwacji”
  (tylko gdy wyjazd ma jakieś rezerwacje). Numery tylko dla organizatora i osób z rezerwacji (nie na WhatsAppa ani do wydruku dla grupy). Ubezpieczenie grupowe wyjazdu
  (ubezpieczyciel, polisa, telefon alarmowy) i opcjonalna własna polisa uczestnika.

## Funkcje (wzór: prototyp HTML)
1. Lista wyjazdów, dodawanie z wyborem rodzaju, usuwanie z potwierdzeniem.
2. Koszty: rodzaj (słownik: Loty, Nocleg, Paliwo i opłaty, Transport na miejscu, Bilety, Jedzenie,
   Ubezpieczenie, Inne + własne rodzaje dodawane przez użytkownika), własna nazwa (np. „Lot dla Andrzeja”),
   kwota, waluta (PLN, EUR i inne z NBP), za grupę lub za osobę. Edycja, usuwanie, sortowanie po rodzaju.
3. Uczestnicy (tylko wyjazd organizowany): imię i nazwisko, kwota do zapłaty, wpłaty.
   Lista pokazuje wpłacono / do zapłaty. Szczegóły uczestnika: edycja, przypięcie do lotów wyjazdu (kilka).
4. Szczegóły wyjazdu: loty (numer, trasa, data i godzina) i kilka hoteli (nazwa, miasto, adres, link do Map Google).
5. Kopiowanie na WhatsAppa: loty (przy każdym imiona i nazwiska lecących uczestników), hotele oraz cena od osoby.
   Nigdy kosztów, zysku, wpłat ani kwot uczestników.
6. Loty pobierane po numerze i dacie (AeroDataBox – odłożone: wymaga podpięcia karty, na razie loty wpisywane ręcznie), hotele wyszukiwane w Geoapify (adres i współrzędne
   = dokładna pinezka w Mapach Google; bez miniaturek). Tylko darmowe usługi bez podpinania karty.
   Klucze tylko w user-secrets. Zawsze możliwe wpisanie ręczne.

## Wygląd
- Ilustracje wyjazdów to własne SVG (`web/src/Scene.tsx`: stadion, góry, morze, miasto, wyspy, jezioro) – bez zdjęć z internetu,
  działają offline. Motyw dobiera Domain (`TripThemes`: słowa z nazwy, potem z planu i hoteli; domyślnie miasto), można go wybrać ręcznie.

## Panel uczestnika
- Link `#/u/{kod}`: kod 24 losowe bajty; w bazie skrót SHA-256 (wyszukiwanie) + kod zaszyfrowany (ponowne wysłanie). „Nowy link” unieważnia stary.
- API `/api/panel/{kod}` zwraca osobny, okrojony DTO (PanelContracts) – test pilnuje, że nie ma w nim kosztów, ceny wyjazdu, cudzych kwot,
  PESEL-u, numerów dokumentów ani cudzych rezerwacji. Wybór danych (najbliższy wyjazd, loty osoby, pokój, ostrzeżenia dokumentów,
  strona odprawy linii) liczy Domain.
- Własna dopłata w panelu: dopiero gdy wyjazd ma „Budżet potwierdzony” (domyślnie nie) – kwota do zapłaty − wpłaty (nie mniej niż 0)
  i suma wpłat; wcześniej „Do dopłaty: do potwierdzenia”. Organizator / rodzina organizatora – bez tej linii.
- „Inne wyjazdy” w panelu: to samo co strona gościa, bez wyjazdów osoby, z czerwonym „Nie jesteś zapisany”.

## Strona gościa
- Jeden wspólny link `#/g/{kod}` (jak link uczestnika: skrót SHA-256 + kod zaszyfrowany, „Nowy link” unieważnia stary).
- Widać wyjazdy organizowane z „Pokaż gościom” (domyślnie włączone przy organizowanych), nadchodzące i trwające: nazwa, daty,
  miasta i nazwy hoteli, cena dla gości, „zapisanych 8/20” (uczestnicy bez organizatorów / limit miejsc, domyślnie 20).
  Cena dla gości to tylko informacja – nie wchodzi do budżetu ani zysku. Nigdy imion, lotów, kosztów ani budżetu.
- Zapisów przez stronę nie ma – „Chcę jechać” otwiera WhatsAppa do organizatora.
- Strona jednego wyjazdu (`#/g/{kod}/t/{id}`, „Udostępnij”; w panelu „Inne wyjazdy” – `#/u/{kod}/o/{id}`): co w cenie, poza ceną,
  dokument (dowód / paszport), zapisy do, zaliczka (tylko informacja), typowa pogoda, program (godzina + tytuł punktu, bez opisów).
  Wolne miejsca liczy Domain: najwyżej 3 – „Zostały 2 miejsca” na czerwono; pełny – „Brak miejsc – lista rezerwowa”; po terminie – „Zapisy zakończone”.
  Uczestnik widzi zaliczkę przy swojej dopłacie.
- Strona główna panelu: lista wyjazdów, wyróżniony najbliższy (licznik dni, wylot, „bądź na lotnisku”).
- Odprawa online otwiera się wg linii (liczy Domain `CheckIns`): Ryanair (FR, RK) 72 h, Wizz Air (W6, W4, W9) 24 h, pozostałe 36 h przed wylotem;
  otwarta do wylotu. Status odprawy osobno dla każdej osoby i lotu. Uczestnik: link do linii + „Zaznacz: odprawa zrobiona”
  (NIE zaznacza się sama po kliknięciu linku), „cofnij”. Organizator: checklista przy lotach, „Wszyscy odprawieni”,
  przypomnienia (odprawa otwarta albo w ciągu 48 h i ktoś bez odprawy) na górze wyjazdu i na liście wyjazdów.
- Karta pokładowa tylko po odprawie (PDF/JPG/PNG/WEBP rozpoznane po zawartości, do 5 MB, w bazie w osobnej tabeli);
  uczestnik widzi i wgrywa tylko swoje; cofnięcie odprawy usuwa kartę. Karty usuwane 36 h po powrocie
  (później z: ostatni przylot, koniec ostatniego dnia) – po tym terminie niedostępne od razu, fizycznie kasowane co godzinę.
- Zbiórka (miejsce, dzień, godzina, opis) i ogłoszenia organizatora: zakładka Uczestnicy → „Dla uczestników”; w panelu na karcie
  najbliższego wyjazdu i na górze wyjazdu, nowe od ostatniej wizyty wyróżnione (pamięć telefonu). Ogłoszenie można skopiować na WhatsAppa.
- „Co zabrać”: lista organizatora (jedna rzecz w linii, „Podpowiedz” – pozycje do motywu, lotu i wyjazdu za granicę liczy Domain);
  w panelu zakładka „🎒 Co zabrać”, odhaczanie tylko w telefonie uczestnika (organizator go nie widzi).
- Bilety i vouchery: organizator wgrywa plik (PDF/JPG/PNG/WEBP rozpoznane po zawartości, do 5 MB, osobna tabela) dla jednej osoby
  albo dla wszystkich; uczestnik widzi i pobiera tylko swoje i wspólne. Usunięcie osoby usuwa jej bilety; pliki usuwane 36 h po powrocie (jak karty pokładowe).
- Wiadomości z panelu do organizatora (limit 20 na dobę na osobę; usunięcie osoby usuwa jej wiadomości); kontakt organizatora (imię, telefon → WhatsApp).
- Dopóki aplikacja nie jest na serwerze, link działa tylko w sieci domowej.

## Offline
- Dane offline w IndexedDB (`web/src/offline`), zmiany w kolejce wysyłanej po kolei; POST-y przyjmują Id z przeglądarki
  (powtórzenie nie tworzy duplikatu). Podgląd zmian niczego nie przelicza – kwoty i zysk liczy tylko serwer.
- Konflikty: na razie wygrywa ostatnia zmiana (wykrywanie konfliktów razem z historią zmian).

## Kolejność prac
1. ✅ Migracje EF zamiast `EnsureCreated`.
2. ✅ Szczegóły wyjazdu: cena, koszty, uczestnicy i wpłaty.
3. ✅ Loty, hotele, kopiowanie na WhatsAppa.
4. ✅ PWA i praca offline z synchronizacją.
5. ✅ Zakładka „Plan” – aplikacja całego wyjazdu (dla obu rodzajów wyjazdu):
   a) daty wyjazdu, dni, punkty planu (godzina, opis, rodzaj, pinezka), „Do zaplanowania”, „dodaj jako koszt”;
   b) ✅ atrakcje w pobliżu (Geoapify Places: osobne zapytanie na rodzaj, wyniki 24 h w pamięci API, bez drobnych
      tablic pamięci; odległość, hotel na dzień i „już w planie” liczy Domain);
      opisy z Wikipedii (Wikidane z OpenStreetMap: krótki opis na liście, wstęp i zdjęcie po „Co to jest?”; pl → en → język miejsca);
   c) ✅ mapa z pinezkami (Leaflet ładowany leniwie, kafelki Geoapify przez API – klucz zostaje na serwerze,
      kafelki w service workerze offline), trasa dnia w Mapach Google (liczy Domain: hotel → punkty → hotel);
   d) ✅ WhatsApp z planem dni (cały wyjazd / dzień / loty i noclegi), widok do druku / PDF (koszty tylko opcjonalnie),
      prompt dla Claude (bez imion i kwot) + import odpowiedzi JSON z podglądem, „dodaj / zastąp” i pinezkami z Geoapify
      (odrzucane dalej niż 150 km od hoteli i punktów wyjazdu) – bez płatnego API.
   e) ✅ import z Claude lotów, uczestników (dopasowanie do bazy osób, wpłaty, rezerwacje), hoteli z pokojami i kosztów z wpłatami:
      prompt bez imion i kwot, podgląd z odznaczaniem (istniejące pozycje pomijane), zapis zwykłymi zmianami z kolejki.
6. ✅ Wiele walut z kursami NBP (wpłaty w obcej walucie z kwotą w zł z karty); rezerwacje lotów, ubezpieczenie, „o której na lotnisku”.
7. ✅ Baza osób (imię, nazwisko, data urodzenia, PESEL, telefon, dokumenty z datą ważności – PESEL i numery szyfrowane),
   uczestnicy wybierani z bazy, przeniesienie obecnych uczestników.
8. ✅ Pokoje w hotelach (pokoje z liczbą miejsc, przypisanie osób, cena hotelu z pokoi), organizatorzy na liście uczestników.
9. ✅ Panel uczestnika przez osobisty link (bez hasła, wysyłany na WhatsAppa): najbliższy wyjazd na górze (wylot, „bądź na lotnisku”,
   hotel), potem kolejne wyjazdy i historia; loty z jego numerem rezerwacji i przyciskiem „Zrób odprawę” (strona odprawy linii
   lotniczej), noclegi i pokój, plan z mapą, ubezpieczenie, daty ważności jego dokumentów, imiona i nazwiska współuczestników.
   Nigdy kwot, PESEL-u ani numerów dokumentów. „Napisz do organizatora”.
10. Logowanie organizatora (✅ konto, sesja 90 dni, limity prób) i wystawienie na serwer (Google Cloud Run + Neon, bezpiecznik kosztów 5 zł).
11. Historia zmian (kto, co, kiedy) + wykrywanie konfliktów przy edycji offline.
12. Testy end-to-end frontendu (Playwright).

## Kalendarz (.ics)
- Liczy Domain (`TripCalendar`). Organizator: plik wyjazdu – loty (z lecącymi), noclegi, punkty planu z godziną, terminy płatności kosztów.
  Uczestnik: subskrypcja przez osobisty link (`/api/panel/{kod}/calendar.ics`, webcal na iPhone) albo plik – jego loty
  (przypomnienie 3 h przed, „bądź na lotnisku”, jego rezerwacja), otwarcie odprawy, noclegi, plan; nigdy kwot ani cudzych rezerwacji.
- Godziny lotów to czas lokalny lotniska: strefy z tabeli `AirportZones` (nieznane lotnisko – godzina bez strefy).
  Odprawa i „następny wylot” liczone w czasie polskim po przeliczeniu ze strefy lotniska.

## Pogoda
- Open-Meteo (darmowe, bez klucza), liczy Domain (`TripWeather`). Miejsca: hotele z pinezką i datami (bez nich – pierwszy punkt planu z pinezką).
  Do 15 dni przed pobytem – prognoza dzienna; wcześniej – typowa pogoda z 10 lat w te same dni (średnio w dzień / w nocy,
  dni z opadem ≥ 1 mm na 10, rekordy). Karta w zakładce Plan i w planie panelu uczestnika; wyniki w pamięci API (prognoza 3 h, archiwum 7 dni).

## Później
automatyczne układanie atrakcji w dni (wg odległości), godziny otwarcia,
PDF generowany na serwerze, eksport do Google My Maps (KML).