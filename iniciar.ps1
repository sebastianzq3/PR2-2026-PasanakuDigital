<#
.SYNOPSIS
    Inicia Pasanaku Digital (API + página web) en este equipo y en la red local.

.DESCRIPTION
    - Crea o actualiza la base PasanakuDB con los datos de prueba (-InicializarBD).
    - Genera una clave JWT temporal para la sesión (no se guarda en ningún archivo).
    - Levanta la API por HTTP en todas las interfaces (0.0.0.0) y sirve la página
      desde la misma dirección: los demás equipos de la red solo abren http://<IP>:<Puerto>.
    Funciona tanto con el paquete de la Release (carpeta api\PasanakuAPI.exe)
    como desde el código fuente (usa "dotnet run").

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\iniciar.ps1 -InicializarBD
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\iniciar.ps1 -Instancia "localhost" -Puerto 8080
#>
param(
    [string]$Instancia = ".\SQLEXPRESS",
    [int]$Puerto = 5200,
    [switch]$InicializarBD,
    [string]$CadenaConexion,
    # Alertas por Telegram (opcional). Token del bot creado con @BotFather.
    # También puede venir de la variable de entorno Telegram__BotToken.
    [string]$TelegramToken
)

$ErrorActionPreference = "Stop"
$raiz = $PSScriptRoot

if (-not $CadenaConexion) {
    $CadenaConexion = "Server=$Instancia;Database=PasanakuDB;Trusted_Connection=True;TrustServerCertificate=True;"
}

# 1. Base de datos (los scripts son repetibles: no borran datos existentes)
if ($InicializarBD) {
    if (-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) {
        throw "No se encontró 'sqlcmd'. Instala las herramientas de SQL Server o ejecuta database\01_schema.sql y database\02_seed.sql desde SSMS."
    }
    foreach ($script in "01_schema.sql", "02_seed.sql", "06_telegram.sql") {
        Write-Host "Ejecutando database\$script en $Instancia..." -ForegroundColor Cyan
        & sqlcmd -S $Instancia -E -C -b -i (Join-Path $raiz "database\$script")
        if ($LASTEXITCODE -ne 0) { throw "Falló database\$script (código $LASTEXITCODE)." }
    }
}

# 2. Configuración por variables de entorno (solo para este proceso)
if (-not $env:Jwt__Key) {
    $bytes = New-Object byte[] 48
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $env:Jwt__Key = [Convert]::ToBase64String($bytes)
}
$env:ConnectionStrings__SqlServerConnection = $CadenaConexion
$env:ASPNETCORE_ENVIRONMENT = "Production"
$env:ASPNETCORE_URLS = "http://0.0.0.0:$Puerto"
$env:SoloHttp = "true"
if ($TelegramToken) { $env:Telegram__BotToken = $TelegramToken }

# 3. Direcciones para compartir con los demás equipos
$ips = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
    Where-Object { $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" } |
    Select-Object -ExpandProperty IPAddress

Write-Host ""
Write-Host "Pasanaku Digital" -ForegroundColor Green
Write-Host "  En este equipo:     http://localhost:$Puerto"
foreach ($ip in $ips) { Write-Host "  En la red local:    http://${ip}:$Puerto" }
Write-Host "  Estado de la API:   http://localhost:$Puerto/api/salud"
Write-Host "  Usuario de prueba:  valeria@pasanaku.bo / 123456"
if ($env:Telegram__BotToken) { Write-Host "  Alertas Telegram:   activadas" -ForegroundColor Green }
else { Write-Host "  Alertas Telegram:   desactivadas (usa -TelegramToken <token de @BotFather>)" -ForegroundColor DarkGray }
Write-Host ""
Write-Host "Si otro equipo no conecta, abre el puerto (PowerShell como administrador):" -ForegroundColor Yellow
Write-Host "  New-NetFirewallRule -DisplayName 'Pasanaku $Puerto' -Direction Inbound -Protocol TCP -LocalPort $Puerto -Action Allow -Profile Private"
Write-Host "Ctrl+C para detener." -ForegroundColor DarkGray
Write-Host ""

# 4. Ejecutar: paquete publicado o código fuente
$exe = Join-Path $raiz "api\PasanakuAPI.exe"
if (Test-Path $exe) {
    Push-Location (Split-Path $exe)
    try { & $exe } finally { Pop-Location }
} else {
    $proyecto = Join-Path $raiz "src\PasanakuAPI\PasanakuASPNET"
    if (-not (Test-Path $proyecto)) { throw "No se encontró api\PasanakuAPI.exe ni el código fuente." }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "Instala el SDK de .NET 10 o usa el paquete de la Release." }
    & dotnet run --project $proyecto --no-launch-profile
}
