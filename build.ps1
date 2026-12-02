# Builds BatteryTray and puts BatteryTray.exe next to this script (the copy that starts with Windows).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$running = Get-Process BatteryTray -ErrorAction SilentlyContinue
if ($running) { $running | Stop-Process -Force; Start-Sleep -Milliseconds 500 }

dotnet build (Join-Path $root 'src\BatteryTray.csproj') -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }

Copy-Item (Join-Path $root 'src\bin\Release\BatteryTray.exe') (Join-Path $root 'BatteryTray.exe') -Force
Write-Output "OK: $(Join-Path $root 'BatteryTray.exe')"

if ($running) { Start-Process (Join-Path $root 'BatteryTray.exe') }
