# Pobiera baze z chmury (Neon) do lokalnej bazy w Dockerze – lokalnie beda te same dane co na produkcji.
# Uruchom sam: .\deploy\pull-cloud-db.ps1   (najpierw zamknij okno "Wyjazdy - API", potem uruchom start.cmd)
# Lokalna baza jest ZASTEPOWANA; wczesniej skrypt robi jej kopie w Desktop\wyjazdy-kopie. Adres Neon wklejasz w okno.
param([string]$Database = 'wyjazdy')
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)

function Stop-OnError($what) {
    $code = $LASTEXITCODE
    if ($code -ne 0) {
        docker compose exec -T db rm -f /tmp/chmura.dump /tmp/lokalna.dump | Out-Null
        Write-Host "BLAD: $what (kod $code)." -ForegroundColor Red
        exit 1
    }
}

$secure = Read-Host 'Adres bazy Neon (postgresql://...sslmode=require)' -AsSecureString
$source = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)).Trim()
if (-not ($source -match '^postgres(ql)?://')) {
    Write-Host 'BLAD: adres musi zaczynac sie od postgresql:// (skopiuj go z Neon: Connect).' -ForegroundColor Red
    exit 1
}

$dir = Join-Path ([Environment]::GetFolderPath('Desktop')) 'wyjazdy-kopie'
New-Item -ItemType Directory -Force $dir | Out-Null
$backup = Join-Path $dir ('lokalna-przed-pobraniem-' + (Get-Date -Format 'yyyy-MM-dd-HHmm') + '.dump')

Write-Host 'Kopia lokalnej bazy (na wszelki wypadek)...'
docker compose exec -T db pg_dump -U postgres -d $Database -Fc -f /tmp/lokalna.dump
Stop-OnError 'kopia lokalnej bazy (czy Docker dziala? uruchom start.cmd)'
docker compose cp db:/tmp/lokalna.dump $backup | Out-Null
Stop-OnError 'zapis kopii lokalnej bazy'
Write-Host "  zapisana: $backup"

Write-Host 'Zastepowanie lokalnej bazy danymi z chmury...'
# Rozlaczenie lokalnych polaczen (np. dzialajace API), baza od nowa.
docker compose exec -T db psql -U postgres -d postgres -v ON_ERROR_STOP=1 -c "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '$Database' AND pid <> pg_backend_pid();" | Out-Null
docker compose exec -T db dropdb -U postgres --if-exists $Database
Stop-OnError 'usuniecie starej lokalnej bazy'
docker compose exec -T db createdb -U postgres $Database
Stop-OnError 'utworzenie lokalnej bazy'
# Neon ma Postgres 18 – kopia i wgranie narzedziami 18 w tymczasowym kontenerze w sieci lokalnej bazy (host "db").
$net = docker inspect (docker compose ps -q db) --format '{{range $k, $v := .NetworkSettings.Networks}}{{$k}}{{end}}'
$env:WYJAZDY_SRC = $source
$env:WYJAZDY_DB = $Database
docker run --rm --network $net -e WYJAZDY_SRC -e WYJAZDY_DB -e PGPASSWORD=dev postgres:18 sh -c 'pg_dump -Fc --no-owner --no-acl -f /tmp/chmura.dump "$WYJAZDY_SRC" && pg_restore -h db -U postgres --no-owner --no-acl --exit-on-error -d "$WYJAZDY_DB" /tmp/chmura.dump'
$code = $LASTEXITCODE
Remove-Item Env:WYJAZDY_SRC, Env:WYJAZDY_DB
$global:LASTEXITCODE = $code
Stop-OnError "pobieranie z Neon i wgrywanie lokalnie (kopia sprzed zmiany: $backup)"
docker compose exec -T db rm -f /tmp/lokalna.dump | Out-Null

Write-Host 'Sprawdzenie lokalnie...'
# Zapytanie przez stdin: PowerShell 5.1 gubi cudzyslowy w argumentach programow.
'SELECT ''wyjazdy: '' || count(*) FROM "Trips" UNION ALL SELECT ''osoby: '' || count(*) FROM "People" UNION ALL SELECT ''konta organizatora: '' || count(*) FROM "Accounts";' | docker compose exec -T db psql -U postgres -d $Database -tA
Stop-OnError 'sprawdzenie danych'
Write-Host 'Gotowe. Uruchom start.cmd (API samo doda brakujace migracje).' -ForegroundColor Green
