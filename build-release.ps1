$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1')
$dist = Join-Path $PSScriptRoot 'dist'
$stage = Join-Path $dist 'RamCacheCleaner-v1.0.1'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
foreach ($name in @('RamCacheCleaner.exe', 'README.md', 'README.ru.md')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $stage $name) -Force
}
$hash = (Get-FileHash -LiteralPath (Join-Path $stage 'RamCacheCleaner.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText((Join-Path $stage 'SHA256SUMS.txt'), "$hash  RamCacheCleaner.exe`r`n", [System.Text.Encoding]::ASCII)
$zip = Join-Path $dist 'RamCacheCleaner-v1.0.1-windows.zip'
$files = 'RamCacheCleaner.exe', 'README.md', 'README.ru.md', 'SHA256SUMS.txt'
$paths = foreach ($name in $files) { Join-Path $stage $name }
Compress-Archive -LiteralPath $paths -DestinationPath $zip -Force
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($zip)
try {
    if ($archive.Entries.Count -ne $files.Count -or
        (Compare-Object -ReferenceObject $files -DifferenceObject $archive.Entries.FullName -CaseSensitive)) {
        throw 'Unexpected release archive contents.'
    }
} finally { $archive.Dispose() }
Write-Host "Release archive: $zip"
