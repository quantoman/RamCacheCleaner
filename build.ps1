$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Не найден компилятор .NET Framework.' }
$source = Join-Path $PSScriptRoot 'RamCacheCleaner.cs'
$native = Join-Path $PSScriptRoot 'Win32.cs'
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$outputFile = Join-Path $PSScriptRoot 'RamCacheCleaner.exe'
& $compiler /nologo /target:exe /platform:anycpu /optimize+ /codepage:65001 "/win32manifest:$manifest" "/out:$outputFile" $source $native
if ($LASTEXITCODE -ne 0) { throw "Ошибка компиляции: $LASTEXITCODE" }
Write-Host "Готово: $outputFile"
