# Kopia bazy w chmurze (Neon) na dysk: C:\Users\<ty>\Desktop\wyjazdy-kopie\neon-RRRR-MM-DD-GGMM.dump
# Uruchom sam przed wgraniem nowej wersji z migracja: .\deploy\backup-cloud-db.ps1
# Adres bazy wklejasz w okno (nie trafia do historii polecen ani do repozytorium). Potrzebny dzialajacy Docker (kontener bazy).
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
docker compose exec -T db pg_dump -Fc --no-owner --no-acl -f /tmp/neon-kopia.dump $source
if ($LASTEXITCODE -ne 0) { Write-Host "BLAD: kopia z Neon (kod $LASTEXITCODE). Sprawdz adres, internet i czy Docker dziala (start.cmd)." -ForegroundColor Red; exit 1 }
docker compose cp db:/tmp/neon-kopia.dump $file | Out-Null
$code = $LASTEXITCODE
docker compose exec -T db rm -f /tmp/neon-kopia.dump | Out-Null
if ($code -ne 0 -or -not (Test-Path $file)) { Write-Host 'BLAD: nie udalo sie zapisac pliku kopii.' -ForegroundColor Red; exit 1 }
Write-Host ("Kopia zapisana: $file (" + [math]::Round((Get-Item $file).Length / 1KB) + ' KB)') -ForegroundColor Green
