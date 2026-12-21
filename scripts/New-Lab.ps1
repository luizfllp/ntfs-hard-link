[CmdletBinding()]
param(
    [ValidateRange(1, 5500000000)]
    [long]$Bytes = 100000,
    [ValidateRange(0, 1000)]
    [int]$Links = 5
)

$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..\lab'
$folder = Join-Path $root ([Guid]::NewGuid().ToString('N'))
$dir = New-Item -ItemType Directory -Path $folder
$drive = [System.IO.DriveInfo]::new($dir.Root.FullName)
if ($drive.DriveFormat -ne 'NTFS' -or $drive.AvailableFreeSpace -lt ($Bytes + 1MB)) {
    throw 'Use an NTFS volume with enough free space for the requested file.'
}

$file = Join-Path $dir.FullName 'arquivo.bin'
$stream = [IO.File]::Open($file, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
try {
    $stream.SetLength($Bytes)
} finally {
    $stream.Dispose()
}

for ($i = 1; $i -le $Links; $i++) {
    $null = New-Item -ItemType HardLink -Path (Join-Path $dir.FullName "arquivo$i.bin") -Target $file
}
$dir.FullName
