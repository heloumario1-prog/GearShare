$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("gearshare-assets-" + [guid]::NewGuid())
try {
    npm install --prefix $temp --ignore-scripts --no-audit --no-fund '@microsoft/signalr@10.0.0'
    if ($LASTEXITCODE -ne 0) { throw 'npm install failed' }
    foreach ($app in @('GearShare.Admin','GearShare.Client')) {
        $target = Join-Path $root "$app/wwwroot/lib/signalr"
        New-Item -ItemType Directory -Force $target | Out-Null
        Copy-Item (Join-Path $temp 'node_modules/@microsoft/signalr/dist/browser/signalr.min.js') $target -Force
    }
} finally { Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue }
