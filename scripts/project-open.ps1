# PersonalDeck example: opens projectPath (settings.json) in your editor (default: VS Code).
$ErrorActionPreference = 'Stop'
$s = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'settings.json') | ConvertFrom-Json
if (-not (Test-Path -LiteralPath $s.projectPath -PathType Container)) { throw "projectPath not found: $($s.projectPath)" }
Start-Process -FilePath $s.editor -ArgumentList ('"{0}"' -f $s.projectPath)
