# Run once on a clean Docker SQL Server volume, or rerun after adding EF migrations.
# Requires Docker Desktop, .NET 10 SDK, and dotnet-ef 10.x on Windows.
# Does not touch your normal Windows SQL Server databases.

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $repoRoot
$previousConnection = [Environment]::GetEnvironmentVariable('ConnectionStrings__DefaultConnection', 'Process')

try {
    if (-not (Test-Path '.env')) {
        throw 'Missing .env. Copy .env.example to .env and configure private credentials first.'
    }

    $passwordLine = Get-Content '.env' |
        Where-Object { $_ -match '^\s*SQL_SA_PASSWORD\s*=' } |
        Select-Object -First 1

    if (-not $passwordLine) {
        throw 'SQL_SA_PASSWORD was not found in .env.'
    }

    $sqlPassword = ($passwordLine -split '=', 2)[1].Trim().Trim('"', "'")

    if ($sqlPassword -match '(^ReplaceWith|[;\r\n])' -or [string]::IsNullOrWhiteSpace($sqlPassword)) {
        throw 'Set a private strong SQL_SA_PASSWORD without semicolons before initialization.'
    }

    # Compose's --wait option waits for both health checks to become healthy.
    & docker compose up -d --wait --wait-timeout 240 sqlserver rabbitmq
    if ($LASTEXITCODE -ne 0) { throw 'Docker SQL Server/RabbitMQ failed to become healthy.' }

    & dotnet ef --version
    if ($LASTEXITCODE -ne 0) { throw 'Install dotnet-ef 10.x before running migrations.' }

    foreach ($db in @(
        @{ Name='GearShareAdmin'; Project='GearShare.Admin' },
        @{ Name='GearShareClient'; Project='GearShare.Client' }
    )) {
        $env:ConnectionStrings__DefaultConnection = "Server=127.0.0.1,14333;Database=$($db.Name);User Id=sa;Password=$sqlPassword;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=true"

        Write-Host "Applying migrations to $($db.Name)..."
        & dotnet ef database update --project $db.Project --startup-project $db.Project
        if ($LASTEXITCODE -ne 0) { throw "EF Core migration failed for $($db.Name)." }
    }

    Write-Host 'Both Docker databases are ready.' -ForegroundColor Green
}
finally {
    if ($null -eq $previousConnection) {
        Remove-Item 'Env:ConnectionStrings__DefaultConnection' -ErrorAction SilentlyContinue
    }
    else {
        $env:ConnectionStrings__DefaultConnection = $previousConnection
    }
    Remove-Variable sqlPassword -ErrorAction SilentlyContinue
    Pop-Location
}
