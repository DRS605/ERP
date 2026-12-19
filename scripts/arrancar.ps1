<#
    Arranca Core Evolution SIN Docker en Windows.

    Requisitos (se instalan una sola vez, sin virtualizacion ni reiniciar):
      1) .NET 8 SDK       ->  winget install --id Microsoft.DotNet.SDK.8 -e
      2) PostgreSQL 16    ->  winget install --id PostgreSQL.PostgreSQL.16 -e `
                                --custom "--mode unattended --unattendedmodeui none --superpassword postgres --serverport 5432 --disable-stackbuilder 1"

    Uso (en PowerShell, dentro de la carpeta del proyecto):
        .\scripts\arrancar.ps1                              # ERP en http://localhost:3400
        .\scripts\arrancar.ps1 -Puerto 8080                 # otro puerto
        .\scripts\arrancar.ps1 -PgPassword "MiClave"        # contrasena de PostgreSQL

    Si al instalar PostgreSQL pusiste una contrasena distinta de 'postgres',
    pasala con -PgPassword. La primera vez tarda un poco (descarga y compila).
    La base de datos se crea sola. Para parar el ERP: Ctrl+C en esta ventana.
#>
param([int]$Puerto = 3400, [string]$PgPassword = "postgres", [switch]$Recrear)

$ErrorActionPreference = "Stop"

# Ir a la raiz del repo (carpeta padre de \scripts).
$raiz = Split-Path -Parent $PSScriptRoot
Set-Location $raiz

Write-Host "Core Evolution - arranque sin Docker`n"

# 1) .NET 8 (el proyecto usa net8.0; otras versiones pueden dar errores).
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "Falta .NET 8. Instalalo con este comando y vuelve a intentarlo:" -ForegroundColor Yellow
    Write-Host "    winget install --id Microsoft.DotNet.SDK.8 -e"
    Write-Host "(cierra y abre PowerShell despues de instalar)"
    exit 1
}
$sdks8 = (& dotnet --list-sdks) | Where-Object { $_ -match "^8\." }
if (-not $sdks8) {
    Write-Host "Tienes .NET instalado, pero falta el SDK de .NET 8 (el que usa este proyecto)." -ForegroundColor Yellow
    Write-Host "Instalalo con este comando, cierra y abre PowerShell, y vuelve a intentarlo:"
    Write-Host "    winget install --id Microsoft.DotNet.SDK.8 -e"
    exit 1
}

# 2) PostgreSQL: servicio instalado y en marcha.
$svc = Get-Service -Name "postgresql*" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($null -eq $svc) {
    Write-Host "No encuentro PostgreSQL. Instalalo con este comando y vuelve a intentarlo:" -ForegroundColor Yellow
    Write-Host '    winget install --id PostgreSQL.PostgreSQL.16 -e --custom "--mode unattended --unattendedmodeui none --superpassword postgres --serverport 5432 --disable-stackbuilder 1"'
    Write-Host "Si aparece un asistente en vez de instalarse solo, pon la contrasena 'postgres' y el puerto 5432."
    exit 1
}
if ($svc.Status -ne "Running") {
    Write-Host "Arrancando PostgreSQL ($($svc.Name))..."
    Start-Service $svc.Name
}
Write-Host "PostgreSQL en marcha ($($svc.Name))."

# 2b) Verificar la contrasena del usuario 'postgres' (y pedirla si no es la de por defecto).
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
    Write-Host "La contrasena del usuario 'postgres' no es la de por defecto ('postgres')." -ForegroundColor Yellow
    Write-Host "Es la que pusiste al instalar PostgreSQL. Escribela (o Ctrl+C y relanza con -PgPassword 'TuClave')." -ForegroundColor Yellow
    $logrado = $false
    for ($i = 1; $i -le 5; $i++) {
        $sec = Read-Host "   Contrasena de PostgreSQL (usuario postgres)" -AsSecureString
        $PgPassword = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec))
        if (Probar-Clave $PgPassword) { Write-Host "Contrasena correcta." -ForegroundColor Green; $logrado = $true; break }
        Write-Host "   No coincide. Intento $i de 5." -ForegroundColor Yellow
    }
    if (-not $logrado) { Write-Host "No se pudo validar la contrasena. Relanza con  .\scripts\arrancar.ps1 -PgPassword 'TuClave'" -ForegroundColor Yellow; exit 1 }
}

# 2c) (opcional) Recrear la base 'alxor' desde cero (borra sus datos).
if ($Recrear) {
    if ($psql) {
        Write-Host "Recreando la base de datos 'alxor' desde cero (se pierden los datos actuales)..." -ForegroundColor Yellow
        $env:PGPASSWORD = $PgPassword
        & $psql -h localhost -p 5432 -U postgres -d postgres -w -c "DROP DATABASE IF EXISTS alxor WITH (FORCE);" *> $null
        Remove-Item Env:\PGPASSWORD -ErrorAction SilentlyContinue
        if ($LASTEXITCODE -eq 0) { Write-Host "Base 'alxor' eliminada (se crea limpia al arrancar)." -ForegroundColor Green }
        else { Write-Host "No se pudo eliminar la base; se intentara arrancar sobre la existente." -ForegroundColor Yellow }
    } else {
        Write-Host "No encuentro psql para recrear la base; se intentara arrancar sobre la existente." -ForegroundColor Yellow
    }
}

# 3) Configuracion y arranque.
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ASPNETCORE_URLS = "http://localhost:$Puerto"
$env:ConnectionStrings__AlxorCore = "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=$PgPassword"
$env:Jwt__ClaveSecreta = "clave-de-desarrollo-cambiar-en-produccion-32+"

Write-Host "`nArrancando el ERP en http://localhost:$Puerto  (Ctrl+C para parar)`n" -ForegroundColor Green
dotnet run --project src/AlxorCore.Api --no-launch-profile -p:EnforceCodeStyleInBuild=false
