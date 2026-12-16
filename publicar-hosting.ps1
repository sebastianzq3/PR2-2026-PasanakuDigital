<#
.SYNOPSIS
    Genera la carpeta y el ZIP listos para subir Pasanaku Digital a un hosting ASP.NET
    (MonsterASP.NET, SmarterASP.NET, etc.).

.DESCRIPTION
    - Publica la API con el frontend dentro (wwwroot).
    - Escribe en la copia publicada (NO en el repositorio) la cadena de conexión de la
      base de datos del hosting y una clave JWT aleatoria.
    - Crea PasanakuDigital_hosting.zip con todo el contenido listo para subir.
    Requiere el SDK de .NET 10 instalado en tu PC.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\publicar-hosting.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\publicar-hosting.ps1 -CadenaConexion "Server=...;Database=...;User Id=...;Password=...;TrustServerCertificate=True;"
#>
param(
    [string]$CadenaConexion,
    [string]$Salida = "publish_hosting"
)

$ErrorActionPreference = "Stop"
$raiz = $PSScriptRoot

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "Instala el SDK de .NET 10 (https://dotnet.microsoft.com/download) y vuelve a ejecutar."
}

if (-not $CadenaConexion) {
    $CadenaConexion = Read-Host "Pega la cadena de conexión de la base de datos del hosting"
}
if ([string]::IsNullOrWhiteSpace($CadenaConexion)) { throw "Falta la cadena de conexión." }

$destino = Join-Path $raiz $Salida
if (Test-Path $destino) { Remove-Item $destino -Recurse -Force }

Write-Host "Publicando..." -ForegroundColor Cyan
& dotnet publish (Join-Path $raiz "src\PasanakuAPI\PasanakuASPNET\PasanakuAPI.csproj") -c Release -o $destino
if ($LASTEXITCODE -ne 0) { throw "Falló dotnet publish (código $LASTEXITCODE)." }

if (-not (Test-Path (Join-Path $destino "wwwroot\index.html"))) {
    throw "El frontend no quedó dentro de wwwroot. Revisa la publicación."
}

# Configuración solo en la copia publicada (el repositorio no se modifica)
$bytes = New-Object byte[] 48
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
$claveJwt = [Convert]::ToBase64String($bytes)

$rutaCfg = Join-Path $destino "appsettings.json"
$cfg = Get-Content $rutaCfg -Raw -Encoding UTF8 | ConvertFrom-Json
$cfg.ConnectionStrings.SqlServerConnection = $CadenaConexion
$cfg.Jwt.Key = $claveJwt
[System.IO.File]::WriteAllText($rutaCfg, ($cfg | ConvertTo-Json -Depth 10), (New-Object System.Text.UTF8Encoding($false)))

# La configuración de desarrollo (BD local) no debe viajar al servidor
Remove-Item (Join-Path $destino "appsettings.Development.json") -ErrorAction SilentlyContinue

$zip = Join-Path $raiz "PasanakuDigital_hosting.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $destino "*") -DestinationPath $zip

Write-Host ""
Write-Host "Listo." -ForegroundColor Green
Write-Host "  Carpeta para subir: $destino"
Write-Host "  ZIP equivalente:    $zip"
Write-Host "  (Contienen tu cadena de conexión y la clave JWT: no los subas a GitHub.)" -ForegroundColor Yellow
