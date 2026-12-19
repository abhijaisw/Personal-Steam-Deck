# PersonalDeck example: opens apiUrl + swaggerPath (settings.json) in your default browser.
$ErrorActionPreference = 'Stop'
$s = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'settings.json') | ConvertFrom-Json
$url = $s.apiUrl.TrimEnd("/") + $s.swaggerPath
if ($url -notmatch '^https?://') { throw "Not an http(s) URL: $url" }
Start-Process $url
