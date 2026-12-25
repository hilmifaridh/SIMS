$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$webProject = Join-Path $repoRoot 'src\SIMS.Web'
$envPath = Join-Path $repoRoot '.env'

Push-Location $repoRoot
try {
    & docker info --format '{{.ServerVersion}}' *> $null
    if ($LASTEXITCODE -ne 0) {
        throw 'Docker Engine is unavailable. Start Docker Desktop and run this script again.'
    }

    $secretLines = & dotnet user-secrets list --project $webProject
    if ($LASTEXITCODE -ne 0) {
        throw 'Could not read .NET User Secrets for SIMS.Web.'
    }

    $connectionLine = $secretLines |
        Where-Object { $_ -match '^ConnectionStrings:SIMS\s*=' } |
        Select-Object -First 1
    if ($connectionLine -notmatch '^ConnectionStrings:SIMS\s*=\s*(.+)$') {
        throw 'ConnectionStrings:SIMS is missing. Configure it with dotnet user-secrets first.'
    }

    $connectionBuilder = [System.Data.Common.DbConnectionStringBuilder]::new()
    $connectionStringSetter = $connectionBuilder.GetType().GetMethod('set_ConnectionString')
    $null = $connectionStringSetter.Invoke($connectionBuilder, @($Matches[1]))
    foreach ($requiredKey in @('Database', 'Username', 'Password', 'Port')) {
        if (-not $connectionBuilder.ContainsKey($requiredKey) -or
            [string]::IsNullOrWhiteSpace([string]$connectionBuilder[$requiredKey])) {
            throw "The SIMS connection string must contain a non-empty $requiredKey value."
        }
    }

    $settings = @{}
    if (Test-Path $envPath) {
        foreach ($line in Get-Content $envPath) {
            if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*?)\s*$') {
                $settings[$Matches[1]] = $Matches[2]
            }
        }
    }

    $volumeName = $settings['POSTGRES_VOLUME_NAME']
    # comment hilmi da teu kapake
    # $containerId = & docker inspect --format '{{.Id}}' sims-postgres 2>$null
    $containerExists = $LASTEXITCODE -eq 0
    if ($containerExists) {
        $existingVolume = & docker inspect --format '{{range .Mounts}}{{if eq .Destination "/var/lib/postgresql/data"}}{{.Name}}{{end}}{{end}}' sims-postgres
        if (-not [string]::IsNullOrWhiteSpace($existingVolume)) {
            $volumeName = $existingVolume.Trim()
        }
    }
    if ([string]::IsNullOrWhiteSpace($volumeName)) {
        $volumeName = 'sims-postgres-data'
    }

    & docker volume inspect $volumeName *> $null
    if ($LASTEXITCODE -ne 0) {
        & docker volume create $volumeName *> $null
        if ($LASTEXITCODE -ne 0) {
            throw "Could not create Docker volume '$volumeName'."
        }
    }

    $postgresPort = if ($settings['POSTGRES_PORT']) { $settings['POSTGRES_PORT'] } else { [string]$connectionBuilder['Port'] }
    $webPort = if ($settings['SIMS_WEB_PORT']) { $settings['SIMS_WEB_PORT'] } else { '5276' }
    $environment = if ($settings['ASPNETCORE_ENVIRONMENT']) { $settings['ASPNETCORE_ENVIRONMENT'] } else { 'Development' }

    $envContent = @(
        "POSTGRES_DB=$($connectionBuilder['Database'])",
        "POSTGRES_USER=$($connectionBuilder['Username'])",
        "POSTGRES_PASSWORD=$($connectionBuilder['Password'])",
        "POSTGRES_VOLUME_NAME=$volumeName",
        "POSTGRES_PORT=$postgresPort",
        "SIMS_WEB_PORT=$webPort",
        "ASPNETCORE_ENVIRONMENT=$environment",
        'SIMS_APPLY_MIGRATIONS_ON_STARTUP=true',
        ''
    ) -join "`n"
    [System.IO.File]::WriteAllText($envPath, $envContent, [System.Text.UTF8Encoding]::new($false))

    if ($containerExists) {
        $isRunning = & docker inspect --format '{{.State.Running}}' sims-postgres
        if ($isRunning -eq 'true') {
            & docker stop sims-postgres *> $null
            if ($LASTEXITCODE -ne 0) {
                throw 'Could not stop the existing PostgreSQL container.'
            }
        }
        & docker rm sims-postgres *> $null
        if ($LASTEXITCODE -ne 0) {
            throw 'Could not replace the existing PostgreSQL container. Its data volume was not removed.'
        }
    }

    & docker compose --env-file $envPath up --detach --build --force-recreate
    if ($LASTEXITCODE -ne 0) {
        throw 'docker compose failed. The PostgreSQL data volume was preserved.'
    }

    Write-Host "SIMS is starting at http://localhost:$webPort"
    Write-Host 'The local .env was prepared and is excluded from Git.'
}
finally {
    Pop-Location
}
