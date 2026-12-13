# Kopiuje lokalną bazę (Docker) do bazy w chmurze (Neon). Uruchom sam: .\deploy\copy-db.ps1
# Adres bazy wklejasz w okno (nie trafia do historii poleceń ani do repozytorium).
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$secure = Read-Host 'Adres bazy Neon (postgresql://...sslmode=require)' -AsSecureString
$target = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
$dump = Join-Path $env:TEMP 'wyjazdy-do-chmury.dump'
Write-Host 'Kopia lokalnej bazy...'
docker compose exec -T db pg_dump -U postgres -d wyjazdy -Fc --no-owner --no-acl -f /tmp/wyjazdy.dump
docker compose cp db:/tmp/wyjazdy.dump $dump
Write-Host 'Wgrywanie do chmury (istniejące tabele w chmurze zostaną zastąpione)...'
docker run --rm -v "${env:TEMP}:/dump" postgres:17 pg_restore --no-owner --no-acl --clean --if-exists -d $target /dump/wyjazdy-do-chmury.dump
Remove-Item $dump
Write-Host 'Gotowe.'
