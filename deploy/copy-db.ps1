# Kopiuje lokalna baze (Docker) do bazy w chmurze (Neon). Uruchom sam: .\deploy\copy-db.ps1
# Adres bazy wklejasz w okno (nie trafia do historii polecen ani do repozytorium).
# Kopia i wgrywanie dzieja sie w kontenerze bazy (pg_dump / pg_restore 17), bez plikow na dysku Windows.
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)

function Stop-OnError($what) {
    $code = $LASTEXITCODE
    if ($code -ne 0) {
        docker compose exec -T db rm -f /tmp/wyjazdy.dump | Out-Null
        Write-Host "BLAD: $what (kod $code). Nic nie zostalo zmienione w chmurze albo zmiana jest niepelna - uruchom skrypt ponownie." -ForegroundColor Red
        exit 1
    }
}

$secure = Read-Host 'Adres bazy Neon (postgresql://...sslmode=require)' -AsSecureString
$target = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)).Trim()
if (-not ($target -match '^postgres(ql)?://')) {
    Write-Host 'BLAD: adres musi zaczynac sie od postgresql:// (skopiuj go z Neon: Connect).' -ForegroundColor Red
    exit 1
}
if ($target -match '-pooler') {
    Write-Host 'BLAD: to adres z "Connection pooling". W Neon wylacz pooling w oknie Connect i skopiuj adres jeszcze raz.' -ForegroundColor Red
    exit 1
}

Write-Host 'Kopia lokalnej bazy...'
docker compose exec -T db pg_dump -U postgres -d wyjazdy -Fc --no-owner --no-acl -f /tmp/wyjazdy.dump
Stop-OnError 'kopia lokalnej bazy (czy Docker i baza dzialaja? uruchom start.cmd)'

Write-Host 'Wgrywanie do chmury (istniejace tabele w chmurze zostana zastapione)...'
docker compose exec -T db pg_restore --no-owner --no-acl --clean --if-exists --exit-on-error -d $target /tmp/wyjazdy.dump
Stop-OnError 'wgrywanie do Neon (sprawdz adres i polaczenie z internetem)'

docker compose exec -T db rm -f /tmp/wyjazdy.dump | Out-Null

Write-Host 'Sprawdzenie w chmurze...'
# Zapytanie przez stdin: PowerShell 5.1 gubi cudzyslowy w argumentach programow.
'SELECT ''wyjazdy: '' || count(*) FROM "Trips" UNION ALL SELECT ''osoby: '' || count(*) FROM "People" UNION ALL SELECT ''konta organizatora: '' || count(*) FROM "Accounts";' | docker compose exec -T db psql $target -tA
Stop-OnError 'sprawdzenie danych w chmurze'
Write-Host 'Gotowe.' -ForegroundColor Green
