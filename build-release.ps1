$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1')
$dist = Join-Path $PSScriptRoot 'dist'
$stage = Join-Path $dist 'RamCacheCleaner-v1.0.0'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
foreach ($name in @('RamCacheCleaner.exe', 'README.md', 'README.ru.md')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $stage $name) -Force
}
$hash = (Get-FileHash -LiteralPath (Join-Path $stage 'RamCacheCleaner.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText((Join-Path $stage 'SHA256SUMS.txt'), "$hash  RamCacheCleaner.exe`r`n", [System.Text.Encoding]::ASCII)
$zip = Join-Path $dist 'RamCacheCleaner-v1.0.0-windows.zip'
Compress-Archive -LiteralPath (Get-ChildItem -LiteralPath $stage -File | Select-Object -ExpandProperty FullName) -DestinationPath $zip -Force
Write-Host "Release archive: $zip"
