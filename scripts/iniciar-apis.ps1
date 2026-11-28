<#
.SYNOPSIS
    Inicia los tres microservicios (Notificaciones.Api, Usuarios.Api y Auth.Api)
    en ventanas de PowerShell independientes usando sus perfiles HTTPS locales.
#>

$root = Split-Path -Parent $PSScriptRoot

Write-Host "Iniciando Notificaciones.Api (https://localhost:7003)..." -ForegroundColor Cyan
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root'; dotnet run --project Notificaciones.Api --launch-profile https"

Start-Sleep -Seconds 2

Write-Host "Iniciando Usuarios.Api (https://localhost:7002)..." -ForegroundColor Cyan
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root'; dotnet run --project Usuarios.Api --launch-profile https"

Start-Sleep -Seconds 2

Write-Host "Iniciando Auth.Api (https://localhost:7001)..." -ForegroundColor Cyan
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root'; dotnet run --project Auth.Api --launch-profile https"

Write-Host "Los tres microservicios fueron lanzados. Portal mínimo: https://localhost:7001/index.html" -ForegroundColor Green
