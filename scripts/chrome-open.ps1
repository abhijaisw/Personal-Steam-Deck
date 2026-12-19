# PersonalDeck example: opens every URL in chromeUrls (settings.json) as tabs in a new Chrome window.
$ErrorActionPreference = 'Stop'
$s = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'settings.json') | ConvertFrom-Json
$urls = @($s.chromeUrls)
if ($urls.Count -eq 0 -or $null -eq $urls[0]) { throw 'Add a "chromeUrls" list to settings.json.' }
foreach ($u in $urls) { if ($u -notmatch '^https?://[^\s"]+$') { throw "Not an http(s) URL: $u" } }
# 'chrome' resolves through Windows' App Paths, so no install folder is hard-coded.
Start-Process chrome -ArgumentList (@('--new-window') + $urls)
