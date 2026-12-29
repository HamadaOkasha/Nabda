<#
.SYNOPSIS
    Backs up the database of Nabda and its private files into one folder with the time in its name.
.DESCRIPTION
    Run it on the database server every night, and with -LogOnly every 15 minutes: the database must use the FULL
    recovery model. The files are copied after the database: files are only added, so each row of the backup has its
    file. A log backup adds the new files to the newest full backup.
    The backup holds patient data. The target must be an encrypted disk, and must be copied to another place in Egypt.
    Any failure ends the script with an error, and then nothing old is deleted.
.EXAMPLE
    .\Backup-Nabda.ps1 -Server localhost -Database Nabda -FilesPath D:\Nabda\Files -KeysPath D:\Nabda\Keys -TargetPath E:\Backup
.EXAMPLE
    .\Backup-Nabda.ps1 -Server localhost -Database Nabda -FilesPath D:\Nabda\Files -TargetPath E:\Backup -LogOnly
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Server,
    [Parameter(Mandatory)] [ValidatePattern('^[A-Za-z0-9_]+$')] [string] $Database,
    [Parameter(Mandatory)] [string] $TargetPath,
    [Parameter(Mandatory)] [string] $FilesPath,
    [string] $KeysPath,
    [ValidateRange(1, 365)] [int] $KeepDays = 14,
    [switch] $LogOnly
)
$ErrorActionPreference = 'Stop'
$time = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss')
$logs = Join-Path $TargetPath "$Database-log"

function Invoke-Sql([string] $query) {
    sqlcmd -S $Server -E -C -b -I -Q $query | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "The database refused: $query" }
}

# With -OnlyNew a file that is there already stays as it is, so a damaged one cannot replace its good copy
function Copy-Folder([string] $from, [string] $to, [switch] $OnlyNew) {
    if (-not (Test-Path -LiteralPath $from -PathType Container)) { throw "There is no folder $from." }
    $keep = if ($OnlyNew) { '/XC', '/XN', '/XO' } else { @() }
    robocopy $from $to /E @keep /R:2 /W:5 /NP /NFL /NDL /NJH /NJS | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copying $from failed with code $LASTEXITCODE." }
}

# An encrypted file is 36 bytes longer than what it holds
function Test-Whole([string] $path, [long] $size) {
    $found = Get-Item -LiteralPath $path -ErrorAction SilentlyContinue
    return $found -and $found.Length -in $size, ($size + 36)
}

# Rows saved before the backup began, whose file is not in the copy or does not have its length
function Assert-Files([string] $copy) {
    $rows = sqlcmd -S $Server -E -C -b -I -h -1 -W -d $Database -Q ("SET NOCOUNT ON; SELECT CONCAT(StoragePath, '|', Size) " +
        "FROM StoredFiles WHERE CreationTime < '$([datetime]::ParseExact($time, 'yyyyMMdd-HHmmss', $null).ToString('yyyy-MM-ddTHH:mm:ss'))'")
    if ($LASTEXITCODE -ne 0) { throw "The list of files cannot be read: $($rows -join "`n")" }
    foreach ($row in $rows | Where-Object { $_ }) {
        $path, $size = $row.Trim() -split '\|'
        if (Test-Whole (Join-Path $copy $path) $size) { continue }
        # It may have been copied while it was being written
        if (Test-Whole (Join-Path $FilesPath $path) $size) {
            New-Item -ItemType Directory -Force (Split-Path (Join-Path $copy $path)) | Out-Null
            Copy-Item -LiteralPath (Join-Path $FilesPath $path) (Join-Path $copy $path) -Force
        }
        if (-not (Test-Whole (Join-Path $copy $path) $size)) { throw "The file $path is missing or not whole. Is FilesPath right?" }
    }
}

# The full backups of this database that are whole, the newest first
function Get-Whole {
    if (Test-Path $TargetPath) {
        Get-ChildItem $TargetPath -Directory |
            Where-Object { $_.Name -match "^$Database-full-\d{8}-\d{6}$" -and (Test-Path (Join-Path $_.FullName 'complete.txt')) } |
            Sort-Object Name -Descending
    }
}

if ($LogOnly) {
    New-Item -ItemType Directory -Force $logs | Out-Null
    $file = Join-Path $logs "$Database-$time.trn"
    Invoke-Sql "BACKUP LOG [$Database] TO DISK = N'$($file.Replace("'", "''"))' WITH CHECKSUM, INIT"
    $newest = Get-Whole | Select-Object -First 1
    if (-not $newest) { throw 'There is no whole full backup, so this log cannot be used and new files are not copied.' }
    Copy-Folder $FilesPath (Join-Path $newest.FullName 'files') -OnlyNew
    Assert-Files (Join-Path $newest.FullName 'files')
    Write-Host "Done: $file"
    return
}

$folder = Join-Path $TargetPath "$Database-full-$time"
New-Item -ItemType Directory -Force $folder | Out-Null
$file = Join-Path $folder "$Database.bak"
$disk = "DISK = N'$($file.Replace("'", "''"))'"
Invoke-Sql "BACKUP DATABASE [$Database] TO $disk WITH CHECKSUM, INIT"
Invoke-Sql "RESTORE VERIFYONLY FROM $disk WITH CHECKSUM"
Copy-Folder $FilesPath (Join-Path $folder 'files')
if ($KeysPath) { Copy-Folder $KeysPath (Join-Path $folder 'keys') }
Assert-Files (Join-Path $folder 'files')
# Only a backup with this file is whole
Set-Content (Join-Path $folder 'complete.txt') $time -Encoding ascii

# Old backups go only after a full one has worked, and never the two newest whole ones. The age is in the name, because
# a copied folder has a new date.
$limit = (Get-Date).ToUniversalTime().AddDays(-$KeepDays).ToString('yyyyMMdd-HHmmss')
$whole = @(Get-Whole)
$kept = @($whole | Where-Object { $whole.IndexOf($_) -lt 2 -or $_.Name.Substring("$Database-full-".Length) -ge $limit })
$keptNames = @($kept | ForEach-Object { $_.Name })
Get-ChildItem $TargetPath -Directory | Where-Object {
    $_.Name -match "^$Database-full-(\d{8}-\d{6})$" -and $Matches[1] -lt $limit -and $_.Name -notin $keptNames
} | Remove-Item -Recurse -Force -Confirm:$false
# Each kept full backup keeps the logs after it
$oldest = $kept[-1].Name.Substring("$Database-full-".Length)
if (Test-Path $logs) {
    Get-ChildItem $logs -File | Where-Object { $_.Name -match "^$Database-(\d{8}-\d{6})\.trn$" -and $Matches[1] -lt $oldest } |
        Remove-Item -Force -Confirm:$false
}
Write-Host "Done: $folder"
