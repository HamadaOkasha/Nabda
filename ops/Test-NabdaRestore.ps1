<#
.SYNOPSIS
    Restores a backup under another name, checks it, and drops it again. A backup that was never restored is only a hope.
.DESCRIPTION
    Run it every month on another server than the one in use. It never touches a database that exists already.
.EXAMPLE
    .\Test-NabdaRestore.ps1 -Server localhost -BackupFolder E:\Backup\Nabda-full-20270101-010000
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Server,
    [Parameter(Mandatory)] [string] $BackupFolder
)
$ErrorActionPreference = 'Stop'

function Invoke-Sql([string] $query, [string] $database = 'master') {
    $rows = sqlcmd -S $Server -E -C -b -I -h -1 -W -d $database -Q "SET NOCOUNT ON; $query"
    if ($LASTEXITCODE -ne 0) { throw "The database refused: $query`n$($rows -join "`n")" }
    return $rows
}

if (-not (Test-Path (Join-Path $BackupFolder 'complete.txt'))) { throw 'This backup is not whole.' }
$backup = (Get-ChildItem $BackupFolder -Filter '*.bak' | Select-Object -First 1).FullName
$disk = "DISK = N'$($backup.Replace("'", "''"))'"
$name = 'NabdaRestoreTest_' + (Get-Date).ToUniversalTime().ToString('yyyyMMddHHmmss')
$data = (Invoke-Sql "SELECT CONVERT(nvarchar(400), SERVERPROPERTY('InstanceDefaultDataPath'))" | Select-Object -First 1).Trim()
$watch = [Diagnostics.Stopwatch]::StartNew()
try {
    $moves = Invoke-Sql "RESTORE FILELISTONLY FROM $disk" | ForEach-Object {
        # Logical name, physical name, type: the names have no spaces
        $parts = $_ -split '\s+(?=[A-Za-z]:\\|/)|\s+(?=[DL]\s)'
        if ($parts.Count -ge 3) {
            $end = if ($parts[2].StartsWith('L')) { 'ldf' } else { 'mdf' }
            "MOVE N'$($parts[0])' TO N'$data$name.$end'"
        }
    }
    Invoke-Sql "RESTORE DATABASE [$name] FROM $disk WITH CHECKSUM, $($moves -join ', ')" | Out-Null
    $watch.Stop()
    Invoke-Sql "DBCC CHECKDB ([$name]) WITH NO_INFOMSGS" | Out-Host

    $paths = @(Invoke-Sql "SELECT CONCAT(StoragePath, '|', Size) FROM StoredFiles" $name | Where-Object { $_ })
    $missing = @($paths | Where-Object {
        $path, $size = $_.Trim() -split '\|'
        $found = Get-Item -LiteralPath (Join-Path $BackupFolder "files/$path") -ErrorAction SilentlyContinue
        # An encrypted file is 36 bytes longer than what it holds
        -not $found -or $found.Length -notin [long]$size, ([long]$size + 36)
    })
    $counts = Invoke-Sql ("SELECT CONCAT((SELECT COUNT(*) FROM Doctors), ' doctors, ', (SELECT COUNT(*) FROM Appointments), " +
        "' appointments, last booking ', (SELECT CONVERT(varchar(19), MAX(CreationTime), 120) FROM Appointments))") $name
    Write-Host "Restored in $([int]$watch.Elapsed.TotalSeconds) s. $counts. $($paths.Count) files, $($missing.Count) missing or not whole."
    if ($missing.Count) { throw "Files are missing or not whole, for example $($missing[0])." }
}
finally {
    Invoke-Sql "IF DB_ID('$name') IS NOT NULL BEGIN ALTER DATABASE [$name] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$name]; END" | Out-Null
}

