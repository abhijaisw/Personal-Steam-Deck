# PersonalDeck example: opens a terminal in projectPath (settings.json) and runs: docker compose logs -f --tail 200
$ErrorActionPreference = 'Stop'
$s = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'settings.json') | ConvertFrom-Json
if (-not (Test-Path -LiteralPath $s.projectPath -PathType Container)) { throw "projectPath not found: $($s.projectPath)" }
Start-Process powershell.exe -WorkingDirectory $s.projectPath -ArgumentList '-NoExit', '-Command', 'docker compose logs -f --tail 200'
