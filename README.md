# Wyjazdy

Wymagane: .NET SDK 10, Node.js 22+, Docker Desktop.

    docker compose up -d
    dotnet test tests/Tests
    dotnet run --project src/Api --urls http://localhost:5000
    cd web && npm install && npm run dev

Uwaga: brak logowania — nie wystawiaj na serwer publiczny.

Dalej: logowanie i zespoły, koszty (rodzaje, edycja), uczestnicy i wpłaty, loty i hotele,
historia zmian, tryb offline (PWA + synchronizacja), testy API i frontendu.
