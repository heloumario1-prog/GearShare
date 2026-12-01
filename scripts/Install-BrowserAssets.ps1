$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("gearshare-assets-" + [guid]::NewGuid())
try {
    npm install --prefix $temp --ignore-scripts --no-audit --no-fund '@microsoft/signalr@10.0.0' 'chart.js@4.4.7'
    if ($LASTEXITCODE -ne 0) { throw 'npm install failed' }
    # Chart.js renders the Admin report charts; served locally, no CDN at runtime.
    $chartTarget = Join-Path $root 'GearShare.Admin/wwwroot/lib/chartjs'
    New-Item -ItemType Directory -Force $chartTarget | Out-Null
    Copy-Item (Join-Path $temp 'node_modules/chart.js/dist/chart.umd.js') $chartTarget -Force
    foreach ($app in @('GearShare.Admin','GearShare.Client')) {
        $target = Join-Path $root "$app/wwwroot/lib/signalr"
        New-Item -ItemType Directory -Force $target | Out-Null
        Copy-Item (Join-Path $temp 'node_modules/@microsoft/signalr/dist/browser/signalr.min.js') $target -Force
    }
} finally { Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue }
