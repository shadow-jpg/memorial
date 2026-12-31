param(
    [Parameter(Mandatory = $true)]
    [string]$BackupFile,
    [string]$HostName = "localhost",
    [int]$Port = 55432,
    [string]$Username = "postgres",
    [string]$PgBinPath = (Join-Path $env:ProgramFiles "PostgreSQL\18\bin")
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Get-PgTool([string]$Name) {
    $path = Join-Path $PgBinPath "$Name.exe"
    if (-not (Test-Path $path -PathType Leaf)) {
        throw "PostgreSQL tool not found: $path"
    }
    return $path
}

function Invoke-Native([string]$FilePath, [string[]]$Arguments) {
    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$FilePath failed with exit code $LASTEXITCODE."
    }
}

function Invoke-PsqlScalar([string]$DatabaseName, [string]$Sql) {
    $result = $Sql | & $psql @(
        "--host=$HostName",
        "--port=$Port",
        "--username=$Username",
        "--no-password",
        "--dbname=$DatabaseName",
        "--set=ON_ERROR_STOP=1",
        "--tuples-only",
        "--no-align"
    )
    if ($LASTEXITCODE -ne 0) {
        throw "psql failed with exit code $LASTEXITCODE."
    }
    return ($result | Out-String).Trim()
}

$pgRestore = Get-PgTool "pg_restore"
$psql = Get-PgTool "psql"
$resolvedBackup = (Resolve-Path $BackupFile).Path
$temporaryDatabase = "memorial_restore_test_$([Guid]::NewGuid().ToString('N'))"

Invoke-Native $pgRestore @("--list", $resolvedBackup) | Out-Null
Invoke-PsqlScalar "postgres" "CREATE DATABASE `"$temporaryDatabase`"" | Out-Null

try {
    Invoke-Native $pgRestore @(
        "--host=$HostName",
        "--port=$Port",
        "--username=$Username",
        "--no-password",
        "--exit-on-error",
        "--no-owner",
        "--no-privileges",
        "--dbname=$temporaryDatabase",
        $resolvedBackup
    )

    $tableCount = [int](Invoke-PsqlScalar $temporaryDatabase "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public'")
    $historyTable = Invoke-PsqlScalar $temporaryDatabase "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_name IN ('__EFMigrationsHistory', '__ef_migrations_history') LIMIT 1"
    if ([string]::IsNullOrWhiteSpace($historyTable)) {
        throw "The restored database has no EF migrations history table."
    }

    $historyIdColumn = Invoke-PsqlScalar $temporaryDatabase "SELECT column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name = '$historyTable' AND column_name IN ('MigrationId', 'migration_id') LIMIT 1"
    $migrationCount = [int](Invoke-PsqlScalar $temporaryDatabase "SELECT COUNT(*) FROM `"$historyTable`" WHERE `"$historyIdColumn`" LIKE '%_InitialCreate'")

    [pscustomobject]@{
        Status = "Restore rehearsal passed"
        BackupFile = $resolvedBackup
        RestoredTables = $tableCount
        InitialCreateMigrations = $migrationCount
        TemporaryDatabaseRemoved = $true
    }
}
finally {
    Invoke-PsqlScalar "postgres" "DROP DATABASE IF EXISTS `"$temporaryDatabase`" WITH (FORCE)" | Out-Null
}
