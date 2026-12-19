<#
    Core Evolution — instalar y arrancar TODO de una (Windows), desde el propio repo.

    Hace solo:
      1) Instala si falta: .NET 8 SDK y PostgreSQL 16 (via winget, desatendido).
      2) Arranca el ERP (la base de datos se crea sola) y abre el navegador.
      3) (opcional)  -Demo  rellena datos de demostracion.

    Uso (dentro de la carpeta del repo):
        .\scripts\instalar.ps1
        .\scripts\instalar.ps1 -Demo
        .\scripts\instalar.ps1 -PgPassword "TuClave"
        .\scripts\instalar.ps1 -Recrear               # borra la base 'alxor' y la crea limpia
        .\scripts\instalar.ps1 -Puerto 8080

    La primera vez tarda (instala .NET/PostgreSQL y compila). Para parar: Ctrl+C.
#>
param(
    [int]$Puerto = 3400,
    [string]$PgPassword = "postgres",
    [switch]$Demo,
    [switch]$Recrear,
    [switch]$Elevado
)

$ErrorActionPreference = "Stop"
function Info($m){ Write-Host $m -ForegroundColor Cyan }
function Ok($m){ Write-Host $m -ForegroundColor Green }
function Aviso($m){ Write-Host $m -ForegroundColor Yellow }

$raiz = Split-Path -Parent $PSScriptRoot

# --- Elevacion: instalar programas y arrancar el servicio necesita admin ---
$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltinRole]::Administrator)
if (-not $esAdmin -and -not $Elevado) {
    Aviso "Relanzando como administrador (para instalar .NET/PostgreSQL)..."
    $a = @("-NoProfile","-ExecutionPolicy","Bypass","-File","`"$PSCommandPath`"","-Elevado","-Puerto",$Puerto,"-PgPassword","`"$PgPassword`"")
    if ($Demo) { $a += "-Demo" }
    if ($Recrear) { $a += "-Recrear" }
    Start-Process -FilePath "powershell.exe" -Verb RunAs -ArgumentList $a
    return
}

Write-Host ""
Info "========== Core Evolution: instalar y arrancar =========="
Ok "Proyecto en $raiz"

function Refrescar-Path {
    $m = [Environment]::GetEnvironmentVariable("Path","Machine")
    $u = [Environment]::GetEnvironmentVariable("Path","User")
    $env:Path = "$m;$u"
}

# --- .NET 8 SDK ---
function Hay-Net8 {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { return $false }
    return [bool]((& dotnet --list-sdks) | Where-Object { $_ -match "^8\." })
}
if (-not (Hay-Net8)) {
    Info "Instalando .NET 8 SDK (winget)..."
    winget install --id Microsoft.DotNet.SDK.8 -e --accept-source-agreements --accept-package-agreements --silent
    Refrescar-Path
}
if (-not (Hay-Net8)) { Aviso "No se pudo preparar .NET 8. Instalalo a mano: winget install --id Microsoft.DotNet.SDK.8 -e ; reinicia PowerShell y repite."; return }
Ok ".NET 8 listo."

# --- PostgreSQL 16 ---
$svc = Get-Service -Name "postgresql*" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($null -eq $svc) {
    Info "Instalando PostgreSQL 16 (winget, desatendido, clave 'postgres', puerto 5432)..."
    winget install --id PostgreSQL.PostgreSQL.16 -e --accept-source-agreements --accept-package-agreements --silent `
        --custom "--mode unattended --unattendedmodeui none --superpassword postgres --serverport 5432 --disable-stackbuilder 1"
    Start-Sleep -Seconds 5
    $svc = Get-Service -Name "postgresql*" -ErrorAction SilentlyContinue | Select-Object -First 1
}
if ($null -eq $svc) { Aviso "No se pudo preparar PostgreSQL. Instalalo a mano (ver LEEME) y repite."; return }
if ($svc.Status -ne "Running") { Info "Arrancando PostgreSQL ($($svc.Name))..."; Start-Service $svc.Name }
Ok "PostgreSQL en marcha ($($svc.Name))."

# --- Verificar la contrasena del usuario 'postgres' (y pedirla si no es la de por defecto) ---
function Buscar-Psql {
    $c = Get-Command psql -ErrorAction SilentlyContinue
    if ($c) { return $c.Source }
    foreach ($b in @(
        "$env:ProgramFiles\PostgreSQL\16\bin\psql.exe",
        "$env:ProgramFiles\PostgreSQL\15\bin\psql.exe",
        "$env:ProgramFiles\PostgreSQL\17\bin\psql.exe",
        "${env:ProgramFiles(x86)}\PostgreSQL\16\bin\psql.exe")) {
        if (Test-Path $b) { return $b }
    }
    $g = Get-ChildItem "$env:ProgramFiles\PostgreSQL" -Filter psql.exe -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($g) { return $g.FullName }
    return $null
}
$psql = Buscar-Psql
function Probar-Clave($clave) {
    if (-not $psql) { return $true }  # sin psql no podemos verificar: confiamos y seguimos
    $env:PGPASSWORD = $clave
    & $psql -h localhost -p 5432 -U postgres -d postgres -w -t -c "SELECT 1" *> $null
    $ok = ($LASTEXITCODE -eq 0)
    Remove-Item Env:\PGPASSWORD -ErrorAction SilentlyContinue
    return $ok
}
if (-not (Probar-Clave $PgPassword)) {
    Aviso "La contrasena del usuario 'postgres' no es la de por defecto ('postgres')."
    Aviso "Es la que pusiste al instalar PostgreSQL. Escribela (o Ctrl+C y relanza con -PgPassword 'TuClave')."
    $logrado = $false
    for ($i = 1; $i -le 5; $i++) {
        $sec = Read-Host "   Contrasena de PostgreSQL (usuario postgres)" -AsSecureString
        $PgPassword = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec))
        if (Probar-Clave $PgPassword) { Ok "Contrasena correcta."; $logrado = $true; break }
        Aviso "   No coincide. Intento $i de 5."
    }
    if (-not $logrado) { Aviso "No se pudo validar la contrasena. Relanza con  .\scripts\instalar.ps1 -PgPassword 'TuClave'"; return }
}

# --- (opcional) Recrear la base de datos 'alxor' desde cero ---
# Util si una instalacion anterior dejo la base a medias o con un esquema antiguo
# (p. ej. error 42701 'ya existe la columna ...' al migrar). Borra TODOS los datos de 'alxor'.
if ($Recrear) {
    if ($psql) {
        Aviso "Recreando la base de datos 'alxor' desde cero (se pierden los datos actuales)..."
        $env:PGPASSWORD = $PgPassword
        & $psql -h localhost -p 5432 -U postgres -d postgres -w -c "DROP DATABASE IF EXISTS alxor WITH (FORCE);" *> $null
        Remove-Item Env:\PGPASSWORD -ErrorAction SilentlyContinue
        if ($LASTEXITCODE -eq 0) { Ok "Base 'alxor' eliminada (se crea limpia al arrancar)." }
        else { Aviso "No se pudo eliminar la base; se intentara arrancar sobre la existente." }
    } else {
        Aviso "No encuentro psql para recrear la base; se intentara arrancar sobre la existente."
    }
}

# --- Arrancar el ERP y abrir el navegador ---
Set-Location $raiz
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ASPNETCORE_URLS        = "http://localhost:$Puerto"
$env:ConnectionStrings__AlxorCore = "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=$PgPassword"
$env:Jwt__ClaveSecreta      = "clave-de-desarrollo-cambiar-en-produccion-32+"

$url = "http://localhost:$Puerto"
$watcher = Start-Job -ArgumentList $url, $raiz, $Demo.IsPresent -ScriptBlock {
    param($url, $raiz, $demo)
    for ($i=0; $i -lt 180; $i++) {
        try { Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 3 | Out-Null; break } catch { Start-Sleep -Seconds 2 }
    }
    Start-Process $url
    if ($demo) { try { & (Join-Path $raiz "scripts\datos-demo.ps1") -BaseUrl $url } catch { } }
}

Write-Host ""
Ok "Arrancando el ERP en $url"
Write-Host "   Usuario demo:  demo@coreevolution.es    Contrasena:  Demo1234!" -ForegroundColor Green
Write-Host "   (La primera vez compila: 1-2 min antes de abrir el navegador.) Ctrl+C para parar.`n" -ForegroundColor DarkGray

try {
    dotnet run --project src/AlxorCore.Api --no-launch-profile -p:EnforceCodeStyleInBuild=false
} finally {
    Stop-Job $watcher -ErrorAction SilentlyContinue | Out-Null
    Remove-Job $watcher -ErrorAction SilentlyContinue | Out-Null
}
