# Copies the example scripts to C:\PersonalDeck\Scripts, where the starter actions expect them.
# Scripts and settings.json that are already there are kept; pass -Force to replace the scripts. Afterwards: edit settings.json, then open the dashboard's
# Actions page and press Enable on each script you want to use.
param([switch]$Force)
$ErrorActionPreference = 'Stop'
$target = 'C:\PersonalDeck\Scripts'
New-Item -ItemType Directory -Force -Path $target | Out-Null
Get-ChildItem -LiteralPath $PSScriptRoot -Filter *.ps1 |
    Where-Object { $_.Name -ne 'install-examples.ps1' -and ($Force -or -not (Test-Path -LiteralPath (Join-Path $target $_.Name))) } |
    Copy-Item -Destination $target -Force
$settings = Join-Path $target 'settings.json'
if (-not (Test-Path -LiteralPath $settings)) { Copy-Item (Join-Path $PSScriptRoot 'settings.json') $settings }
Write-Host "Scripts copied to $target. Edit $settings, then press Enable on the dashboard's Actions page."
Write-Host "Note: editing a script changes its hash, so press Enable again after any edit."
