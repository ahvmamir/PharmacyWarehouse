<#
.SYNOPSIS
    Restore a PharmacyWarehouse database backup (a pharmacywarehouse-*.db file) over the live database.
.DESCRIPTION
    1. read the database path from InstallDir\appsettings.Production.json
    2. check the backup is a SQLite file
    3. stop the service
    4. move the current database (and its -wal/-shm files) to DataDir\pre-restore\<time>
    5. copy the backup in its place, migrate it (an older backup gets the new tables), start the service
    If a step after 4 fails, the moved files are put back and the service is started again.
.EXAMPLE
    .\restore-backup.ps1 -BackupFile D:\Backups\pharmacywarehouse-20261120-023000.db
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$BackupFile,
    [string]$InstallDir = 'C:\PharmacyWarehouse\app'
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'PharmacyWarehouse'
$Exe = Join-Path $InstallDir 'PharmacyWarehouse.Api.exe'

function Step([string]$text) { Write-Host "==> $text" -ForegroundColor Cyan }

# ---------- checks ----------
if (-not (Test-Path $Exe)) { throw "The program is not installed in $InstallDir." }
$BackupFile = [IO.Path]::GetFullPath($BackupFile.Trim('"'))
if (-not (Test-Path $BackupFile -PathType Leaf)) { throw "Backup file not found: $BackupFile" }

# Every SQLite file starts with these 16 bytes; anything else is not a database backup.
$header = New-Object byte[] 16
$stream = [IO.File]::OpenRead($BackupFile)
try { $read = $stream.Read($header, 0, 16) } finally { $stream.Dispose() }
if ($read -ne 16 -or [Text.Encoding]::ASCII.GetString($header, 0, 15) -ne 'SQLite format 3') {
    throw "$BackupFile is not a SQLite database file."
}

$settingsPath = Join-Path $InstallDir 'appsettings.Production.json'
if (-not (Test-Path $settingsPath)) { throw "Settings file not found: $settingsPath" }
$connection = (Get-Content $settingsPath -Raw -Encoding UTF8 | ConvertFrom-Json).ConnectionStrings.Default
if ($connection -notmatch 'Data Source=([^;]+)') { throw "No database path in $settingsPath." }
$Db = [IO.Path]::GetFullPath($Matches[1].Trim())
$DataDir = Split-Path $Db -Parent
if ($BackupFile -ieq $Db) { throw "The backup file is the live database itself. Choose a backup file." }

$Stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$SafetyDir = Join-Path $DataDir "pre-restore\$Stamp"
$names = @('', '-wal', '-shm') | ForEach-Object { (Split-Path $Db -Leaf) + $_ }

Write-Host "Live database : $Db"
Write-Host "Backup to use : $BackupFile ($((Get-Item $BackupFile).LastWriteTime))"
Write-Host "Current files are kept in: $SafetyDir"

# ---------- restore ----------
Step "Stopping service $ServiceName"
Stop-Service -Name $ServiceName
(Get-Service -Name $ServiceName).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60))

Step "Moving the current database to $SafetyDir"
New-Item -ItemType Directory -Path $SafetyDir -Force | Out-Null
$moved = @()
foreach ($n in $names) {
    $p = Join-Path $DataDir $n
    if (Test-Path $p) { Move-Item -Path $p -Destination $SafetyDir; $moved += $n }
}

try {
    Step "Copying the backup in place"
    # Copy-Item creates a new file, so it takes the locked-down permissions of the data folder.
    Copy-Item -Path $BackupFile -Destination $Db

    Step "Migrating the restored database"
    Push-Location $InstallDir
    try {
        & $Exe migrate
        if ($LASTEXITCODE -ne 0) { throw "migrate failed with exit code $LASTEXITCODE." }
    }
    finally { Pop-Location }
}
catch {
    Write-Warning "Restore failed: $($_.Exception.Message). Putting the previous database back."
    foreach ($n in $names) { Remove-Item -Path (Join-Path $DataDir $n) -Force -ErrorAction SilentlyContinue }
    foreach ($n in $moved) { Move-Item -Path (Join-Path $SafetyDir $n) -Destination $DataDir }
    Start-Service -Name $ServiceName
    throw
}

Step "Starting service $ServiceName"
Start-Service -Name $ServiceName
(Get-Service -Name $ServiceName).WaitForStatus('Running', [TimeSpan]::FromSeconds(60))
Write-Host "Restore finished. The previous database is in $SafetyDir" -ForegroundColor Green
