<#
.SYNOPSIS
    Backs up the database of Nabda and its private files into one folder with the time in its name.
.DESCRIPTION
    Run it on the database server every night, and with -LogOnly every 15 minutes if the database uses the FULL recovery
    model. The files are copied after the database: files are only added, so each row of the backup has its file.
    The backup holds patient data. The target must be an encrypted disk, and must be copied to another place in Egypt.
.EXAMPLE
    .\Backup-Nabda.ps1 -Server localhost -Database NabdaDb -FilesPath D:\Nabda\Files -KeysPath D:\Nabda\Keys -TargetPath E:\Backup
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Server,
    [Parameter(Mandatory)] [ValidatePattern('^[A-Za-z0-9_]+$')] [string] $Database,
    [Parameter(Mandatory)] [string] $TargetPath,
    [string] $FilesPath,
    [string] $KeysPath,
    [ValidateRange(1, 365)] [int] $KeepDays = 14,
    [switch] $LogOnly
)
$ErrorActionPreference = 'Stop'
$time = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss')

function Invoke-Sql([string] $query) {
    sqlcmd -S $Server -E -C -b -I -Q $query | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "The database refused: $query" }
}

if ($LogOnly) {
    $folder = Join-Path $TargetPath 'log'
    New-Item -ItemType Directory -Force $folder | Out-Null
    $file = Join-Path $folder "$Database-$time.trn"
    Invoke-Sql "BACKUP LOG [$Database] TO DISK = N'$($file.Replace("'", "''"))' WITH CHECKSUM, INIT"
}
else {
    if (-not $FilesPath) { throw 'FilesPath is needed: the database is of no use without the files.' }
    $folder = Join-Path $TargetPath "full-$time"
    New-Item -ItemType Directory -Force $folder | Out-Null
    $file = Join-Path $folder "$Database.bak"
    $disk = "DISK = N'$($file.Replace("'", "''"))'"
    Invoke-Sql "BACKUP DATABASE [$Database] TO $disk WITH CHECKSUM, INIT"
    Invoke-Sql "RESTORE VERIFYONLY FROM $disk WITH CHECKSUM"

    $folders = @{ files = $FilesPath }
    if ($KeysPath) { $folders.keys = $KeysPath }
    foreach ($name in $folders.Keys) {
        robocopy $folders[$name] (Join-Path $folder $name) /E /R:2 /W:5 /NP /NFL /NDL /NJH /NJS | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Copying $($folders[$name]) failed with code $LASTEXITCODE." }
    }
    # Only a backup with this file is whole
    Set-Content (Join-Path $folder 'complete.txt') $time -Encoding ascii
}

# Old backups go only after a new one has worked, and never the newest whole ones
$oldest = (Get-Date).AddDays(-$KeepDays)
Get-ChildItem $TargetPath -Directory -Filter 'full-*' | Sort-Object Name -Descending | Select-Object -Skip 2 |
    Where-Object { $_.CreationTime -lt $oldest } | Remove-Item -Recurse -Force -Confirm:$false
$logs = Join-Path $TargetPath 'log'
if (Test-Path $logs) {
    Get-ChildItem $logs -Filter "$Database-*.trn" | Where-Object { $_.CreationTime -lt $oldest } |
        Remove-Item -Force -Confirm:$false
}
Write-Host "Done: $folder"

