# Uruchamia baze (Docker), API (dotnet watch) i frontend (Vite) w osobnych oknach.
#   .\start.cmd            - na komputerze: http://localhost:5173
#   .\start.cmd -Telefon   - dodatkowo dostep z telefonu w tej samej sieci Wi-Fi
#   .\start.cmd -Tailscale - dostep z telefonu przez Tailscale (https, takze poza domem; tylko Twoje urzadzenia)
#   .\start.cmd -Tailscale -Pwa - jw., ale wersja zbudowana: instalacja na ekranie glownym i dzialanie bez internetu
#                                 (zmiany w kodzie wymagaja ponownego uruchomienia)
# Zatrzymanie: zamknij okna "Wyjazdy - API" i "Wyjazdy - frontend" (baza dziala dalej w Dockerze).
param([switch]$Telefon, [switch]$Tailscale, [switch]$Pwa)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location $root

function Write-Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Stop-WithError($text) { Write-Host $text -ForegroundColor Red; exit 1 }
function Test-Port($port) { [bool](Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) }
function Wait-Port($port, $seconds) {
    for ($i = 0; $i -lt $seconds; $i++) { if (Test-Port $port) { return $true }; Start-Sleep -Seconds 1 }
    return $false
}

Write-Step 'Baza danych (Docker)'
docker info *> $null
if ($LASTEXITCODE -ne 0) { Stop-WithError 'Docker Desktop nie dziala. Uruchom go, poczekaj az wystartuje i sprobuj ponownie.' }
docker compose up -d
if ($LASTEXITCODE -ne 0) { Stop-WithError 'Nie udalo sie uruchomic bazy (docker compose up).' }
$ready = $false
for ($i = 0; $i -lt 30; $i++) {
    docker compose exec -T db pg_isready -U postgres *> $null
    if ($LASTEXITCODE -eq 0) { $ready = $true; break }
    Start-Sleep -Seconds 1
}
if (-not $ready) { Stop-WithError 'Baza nie odpowiada po 30 s. Sprawdz kontener w Docker Desktop.' }
Write-Host 'Baza gotowa.'

Write-Step 'Paczki frontendu'
$installed = Join-Path $root 'web\node_modules\.package-lock.json'
$lock = Join-Path $root 'web\package-lock.json'
if (-not (Test-Path $installed) -or (Get-Item $lock).LastWriteTime -gt (Get-Item $installed).LastWriteTime) {
    Write-Host 'Instaluje paczki (npm install)...'
    Push-Location (Join-Path $root 'web')
    npm install
    $code = $LASTEXITCODE
    Pop-Location
    if ($code -ne 0) { Stop-WithError 'npm install nie powiodl sie.' }
} else { Write-Host 'Aktualne.' }

Write-Step 'API (http://localhost:5000)'
if (Test-Port 5000) {
    Write-Host 'Port 5000 jest juz zajety - zakladam, ze API juz dziala.' -ForegroundColor Yellow
} else {
    # Przy zmianach, ktorych nie da sie wczytac "na zywo", dotnet watch sam uruchamia API od nowa (bez pytania).
    Start-Process powershell -WorkingDirectory $root -ArgumentList '-NoExit', '-Command',
        "`$host.UI.RawUI.WindowTitle = 'Wyjazdy - API'; `$env:DOTNET_WATCH_RESTART_ON_RUDE_EDIT = '1'; dotnet watch --project src/Api run --urls http://localhost:5000"
}

# -Pwa: wersja zbudowana (service worker) na porcie 4173; zwykle: serwer deweloperski na 5173.
$webPort = if ($Pwa) { 4173 } else { 5173 }
Write-Step "Frontend (http://localhost:$webPort)"
if (Test-Port $webPort) {
    Write-Host "Port $webPort jest juz zajety - zakladam, ze frontend juz dziala." -ForegroundColor Yellow
} else {
    $hostArg = if ($Telefon) { ' -- --host' } else { '' }
    $command = if ($Pwa) { "npm run build; if (`$LASTEXITCODE -eq 0) { npx vite preview --port 4173 --strictPort$($hostArg -replace ' -- ', ' ') }" }
               else { "npm run dev$hostArg" }
    Start-Process powershell -WorkingDirectory (Join-Path $root 'web') -ArgumentList '-NoExit', '-Command',
        "`$host.UI.RawUI.WindowTitle = 'Wyjazdy - frontend'; $command"
}

if (Wait-Port $webPort 120) {
    Start-Process "http://localhost:$webPort"
} else {
    Write-Host 'Frontend nie wystartowal w 2 min - sprawdz okno "Wyjazdy - frontend".' -ForegroundColor Yellow
}
if (-not (Wait-Port 5000 120)) {
    Write-Host 'API nie wystartowalo w 2 min - sprawdz okno "Wyjazdy - API".' -ForegroundColor Yellow
}

if ($Telefon) {
    $ips = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
        Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' -and $_.PrefixOrigin -ne 'WellKnown' } |
        Select-Object -ExpandProperty IPAddress
    Write-Step 'Telefon (ta sama siec Wi-Fi)'
    foreach ($ip in $ips) { Write-Host "  http://${ip}:$webPort" }
    Write-Host 'Jesli Windows zapyta o zapore: zezwol tylko w sieci prywatnej.'
}

if ($Tailscale) {
    Write-Step 'Tailscale (https, tylko Twoje urzadzenia)'
    if (-not (Get-Command tailscale -ErrorAction SilentlyContinue)) {
        Write-Host 'Nie znaleziono Tailscale. Zainstaluj go (tailscale.com/download) i zaloguj sie.' -ForegroundColor Red
    } else {
        # serve (nie funnel!) - adres dziala tylko w Twojej prywatnej sieci Tailscale, nie w internecie.
        tailscale serve --bg $webPort | Out-Null
        if ($LASTEXITCODE -ne 0) {
            Write-Host 'tailscale serve nie zadzialal. Wlacz MagicDNS i HTTPS Certificates w login.tailscale.com (DNS).' -ForegroundColor Red
        } else {
            $name = ((tailscale status --json | ConvertFrom-Json).Self.DNSName).TrimEnd('.')
            Write-Host "  https://$name" -ForegroundColor Green
            Write-Host '  Otworz ten adres na telefonie (z wlaczonym Tailscale). Wylaczenie: tailscale serve reset'
        }
    }
}

Write-Host "`nGotowe. Zmiany w kodzie wczytuja sie same. Zamknij oba okna, zeby zatrzymac." -ForegroundColor Green
