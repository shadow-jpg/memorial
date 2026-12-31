param(
    [string]$HostName = "localhost",
    [int]$Port = 55432,
    [string]$Database = "memorial_dev",
    [string]$Username = "postgres",
    [string]$PgBinPath = (Join-Path $env:ProgramFiles "PostgreSQL\18\bin"),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot "..\artifacts\backups")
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

$pgDump = Get-PgTool "pg_dump"
$pgRestore = Get-PgTool "pg_restore"
$resolvedOutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
$null = New-Item -ItemType Directory -Path $resolvedOutputDirectory -Force
$timestamp = [DateTimeOffset]::UtcNow.ToString("yyyyMMddTHHmmssZ")
$backupPath = Join-Path $resolvedOutputDirectory "$Database-$timestamp.dump"

Invoke-Native $pgDump @(
    "--host=$HostName",
    "--port=$Port",
    "--username=$Username",
    "--no-password",
    "--format=custom",
    "--file=$backupPath",
    $Database
)

$archiveList = & $pgRestore --list $backupPath
if ($LASTEXITCODE -ne 0) {
    throw "pg_restore --list failed with exit code $LASTEXITCODE."
}

[pscustomobject]@{
    Status = "Backup and archive listing passed"
    BackupFile = $backupPath
    ArchiveEntries = @($archiveList | Where-Object { $_ -match '^\d+;' }).Count
}
