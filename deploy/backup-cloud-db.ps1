# Kopia bazy w chmurze (Neon) na dysk: C:\Users\<ty>\Desktop\wyjazdy-kopie\neon-RRRR-MM-DD-GGMM.dump
# Uruchom sam przed wgraniem nowej wersji z migracja: .\deploy\backup-cloud-db.ps1
# Adres bazy wklejasz w okno (nie trafia do historii polecen ani do repozytorium). Potrzebny dzialajacy Docker Desktop.
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)

$secure = Read-Host 'Adres bazy Neon (postgresql://...sslmode=require)' -AsSecureString
$source = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)).Trim()
if (-not ($source -match '^postgres(ql)?://')) {
    Write-Host 'BLAD: adres musi zaczynac sie od postgresql:// (skopiuj go z Neon: Connect).' -ForegroundColor Red
    exit 1
}

$dir = Join-Path ([Environment]::GetFolderPath('Desktop')) 'wyjazdy-kopie'
New-Item -ItemType Directory -Force $dir | Out-Null
$file = Join-Path $dir ('neon-' + (Get-Date -Format 'yyyy-MM-dd-HHmm') + '.dump')

Write-Host 'Pobieranie kopii z chmury...'
# Narzedzia Postgres 18 (jak w Neon) w osobnym, tymczasowym kontenerze; adres przez zmienna srodowiskowa.
docker rm -f wyjazdy-pgtool 2>$null | Out-Null
$env:WYJAZDY_SRC = $source
docker run --name wyjazdy-pgtool -e WYJAZDY_SRC postgres:18 sh -c 'pg_dump -Fc --no-owner --no-acl -f /tmp/kopia.dump "$WYJAZDY_SRC"'
$code = $LASTEXITCODE
Remove-Item Env:WYJAZDY_SRC
if ($code -ne 0) { docker rm -f wyjazdy-pgtool | Out-Null; Write-Host "BLAD: kopia z Neon (kod $code). Sprawdz adres, internet i czy Docker dziala." -ForegroundColor Red; exit 1 }
docker cp wyjazdy-pgtool:/tmp/kopia.dump $file | Out-Null
$code = $LASTEXITCODE
docker rm -f wyjazdy-pgtool | Out-Null
if ($code -ne 0 -or -not (Test-Path $file)) { Write-Host 'BLAD: nie udalo sie zapisac pliku kopii.' -ForegroundColor Red; exit 1 }
Write-Host ("Kopia zapisana: $file (" + [math]::Round((Get-Item $file).Length / 1KB) + ' KB)') -ForegroundColor Green
