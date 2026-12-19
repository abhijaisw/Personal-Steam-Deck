# PersonalDeck example: opens a terminal in projectPath (settings.json) and runs: git add -A; git commit
$ErrorActionPreference = 'Stop'
$s = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'settings.json') | ConvertFrom-Json
if (-not (Test-Path -LiteralPath $s.projectPath -PathType Container)) { throw "projectPath not found: $($s.projectPath)" }
Start-Process powershell.exe -WorkingDirectory $s.projectPath -ArgumentList '-NoExit', '-Command', 'git add -A; git commit'
