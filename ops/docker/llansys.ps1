<#
.SYNOPSIS
    LlanSys local Docker environment (compose group cg-llansys).

.DESCRIPTION
    start       Start the database and mail catcher, apply pending migrations, build and start the web app.
    update      What the git hooks run after a pull, merge or rebase: applies pending migrations and rebuilds the
                web container only when something relevant changed. Skips quietly if the stack was never started.
    migrate     Apply pending migrations now (does nothing if the database is up to date).
    status      Show containers and which migrations are applied or pending.
    logs        Follow the web container's logs.
    stop        Stop the containers (data is kept).
    setup-hooks Point git at .githooks so pulls run "update" automatically (once per clone).

.EXAMPLE
    pwsh ops/docker/llansys.ps1 start
#>
param(
    [Parameter(Position = 0)]
    [ValidateSet('start', 'update', 'migrate', 'status', 'logs', 'stop', 'setup-hooks', 'help')]
    [string]$Command = 'help'
)

$ErrorActionPreference = 'Stop'
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Compose = Join-Path $PSScriptRoot 'docker-compose.yml'
$MigrationsDir = Join-Path $RepoRoot 'src\LlanSys.Web\Persistence\Migrations'
$WebUrl = 'http://localhost:5080'

function Say([string]$Text, [string]$Colour = 'Gray') { Write-Host $Text -ForegroundColor $Colour }
function Ok([string]$Text) { Write-Host "  [OK]   $Text" -ForegroundColor Green }
function Warn([string]$Text) { Write-Host "  [WARN] $Text" -ForegroundColor Yellow }

function Invoke-Compose {
    & docker compose -f $Compose @args | Out-Host
    return $LASTEXITCODE
}

function Test-Docker {
    & docker info *> $null
    if ($LASTEXITCODE -ne 0) { Say 'Docker is not running. Start Docker Desktop and try again.' 'Red'; return $false }
    return $true
}

function Test-ContainerExists([string]$Name) {
    $id = & docker ps -a --filter "name=^$Name$" --format '{{.ID}}' 2>$null
    return [bool]$id
}

function Test-ContainerRunning([string]$Name) {
    $id = & docker ps --filter "name=^$Name$" --format '{{.ID}}' 2>$null
    return [bool]$id
}

function Get-CodeMigrations {
    # Migration IDs in the code: files like 20261119210000_InitialCatalogue.cs (not .Designer.cs or the snapshot).
    Get-ChildItem $MigrationsDir -Filter *.cs |
        Where-Object { $_.Name -match '^\d{14}_[^.]+\.cs$' } |
        ForEach-Object { $_.BaseName } |
        Sort-Object
}

function Invoke-DbSql([string]$Sql) {
    # SQL goes in on stdin: Windows argument passing mangles the double quotes EF's table names need.
    $out = $Sql | & docker compose -f $Compose exec -T db psql -U llansys -d llansys -tA -v ON_ERROR_STOP=1 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    # The leading comma stops PowerShell turning an empty result into $null ("could not read").
    return , @($out | Where-Object { $_ } | ForEach-Object { "$_".Trim() })
}

function Get-AppliedMigrations {
    # Returns $null if the database cannot be read, an empty list for a new database.
    $exists = Invoke-DbSql "select to_regclass('public.""__EFMigrationsHistory""') is not null;"
    if ($null -eq $exists) { return $null }
    if ($exists[0] -ne 't') { return , @() }
    $rows = Invoke-DbSql 'select "MigrationId" from "__EFMigrationsHistory" order by 1;'
    if ($null -eq $rows) { return $null }
    return , $rows
}

function Get-MigrationState {
    $code = @(Get-CodeMigrations)
    $applied = Get-AppliedMigrations
    if ($null -eq $applied) { return $null }
    [pscustomobject]@{
        Code    = $code
        Applied = $applied
        Pending = @($code | Where-Object { $_ -notin $applied })
        Unknown = @($applied | Where-Object { $_ -notin $code })   # applied but not in this branch's code
    }
}

function Start-Database {
    Say 'Starting database and mail catcher…' 'Cyan'
    if ((Invoke-Compose up -d --wait db mailpit) -ne 0) { throw 'The database did not start. See the output above.' }
    Ok 'Database ready'
}

function Invoke-PendingMigrations {
    $state = Get-MigrationState
    if ($null -eq $state) { throw 'Could not read the database to check migrations.' }

    if ($state.Unknown.Count) {
        Warn ("The database has migrations this code does not know: " + ($state.Unknown -join ', ') + '. Did you switch to an older branch?')
    }

    if (-not $state.Pending.Count) {
        Ok "Database is up to date ($($state.Applied.Count) migrations applied); migration skipped"
        return
    }

    Say ("Applying $($state.Pending.Count) pending migration(s): " + ($state.Pending -join ', ')) 'Cyan'
    if ((Invoke-Compose --profile migrate run --rm --build migrate) -ne 0) { throw 'A migration failed. See the output above.' }
    Ok 'Migrations applied'
}

function Start-Web {
    Say 'Building and starting the web app…' 'Cyan'
    if ((Invoke-Compose up -d --build --wait web) -ne 0) { throw 'The web app did not start. Run "llansys.ps1 logs" to see why.' }
    Ok "Web app running at $WebUrl   (admin: $WebUrl/admin, mail: http://localhost:8025)"
}

function Get-ChangedFiles {
    # Files changed by the pull / merge / rebase that triggered the hook.
    $range = if (git -C $RepoRoot rev-parse -q --verify ORIG_HEAD 2>$null) { 'ORIG_HEAD..HEAD' } else { $null }
    if (-not $range) { return $null }
    return @(git -C $RepoRoot diff --name-only $range 2>$null)
}

try {
    switch ($Command) {
        'start' {
            if (-not (Test-Docker)) { exit 1 }
            if (-not (Test-Path (Join-Path $PSScriptRoot 'llansys.env'))) {
                Warn 'ops/docker/llansys.env not found: no admin will be created. Copy llansys.env.example to set one.'
            }
            Start-Database
            Invoke-PendingMigrations
            Start-Web
        }

        'update' {
            if (-not (Test-Docker)) { Say 'LlanSys Docker update skipped: Docker is not running.'; exit 0 }
            if (-not (Test-ContainerExists 'CG-llansys-db')) {
                Say 'LlanSys Docker update skipped: the cg-llansys stack has not been started on this PC ("llansys.ps1 start").'
                exit 0
            }

            $changed = Get-ChangedFiles
            $migrationsChanged = $null -eq $changed -or [bool]($changed | Where-Object { $_ -like 'src/LlanSys.Web/Persistence/Migrations/*' })
            $appChanged = $null -eq $changed -or [bool]($changed | Where-Object { $_ -like 'src/*' -or $_ -like 'ops/docker/*' -or $_ -eq 'Directory.Build.props' })

            if (-not $appChanged -and -not $migrationsChanged) {
                Say 'LlanSys: no app or migration changes in this pull; Docker left as it is.'
                exit 0
            }

            Say 'LlanSys: checking the local Docker environment after this pull…' 'Cyan'
            Start-Database
            # Always compares the code with the database, so a migration missed earlier is caught too.
            Invoke-PendingMigrations

            if ($appChanged -and (Test-ContainerExists 'CG-llansys-web')) { Start-Web }
            elseif ($appChanged) { Say '  Web container not in use (running with "dotnet run"?); not rebuilt.' }
        }

        'migrate' {
            if (-not (Test-Docker)) { exit 1 }
            Start-Database
            Invoke-PendingMigrations
        }

        'status' {
            if (-not (Test-Docker)) { exit 1 }
            Invoke-Compose ps | Out-Null
            if (-not (Test-ContainerRunning 'CG-llansys-db')) { Warn 'Database is not running.'; exit 0 }
            $state = Get-MigrationState
            if ($null -eq $state) { Warn 'Could not read the database.'; exit 0 }
            Say ''
            foreach ($m in $state.Code) {
                if ($m -in $state.Applied) { Say "  [applied] $m" 'Green' } else { Say "  [pending] $m" 'Yellow' }
            }
            foreach ($m in $state.Unknown) { Say "  [unknown] $m (in the database, not in this code)" 'Yellow' }
        }

        'logs' { Invoke-Compose logs -f --tail 100 web | Out-Null }

        'stop' {
            Invoke-Compose stop | Out-Null
            Ok 'Stopped. Data is kept; "start" brings it back.'
        }

        'setup-hooks' {
            git -C $RepoRoot config --local core.hooksPath .githooks
            Ok 'Git hooks enabled: pulls, merges and rebases now run "llansys.ps1 update".'
        }

        default { Get-Help $PSCommandPath -Detailed }
    }
}
catch {
    Say $_.Exception.Message 'Red'
    exit 1
}
