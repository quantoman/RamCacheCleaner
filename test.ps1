$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'build.ps1')
& $outputFile --check
if ($LASTEXITCODE -ne 0) { throw 'Diagnostic failed' }
$testSource = Join-Path $PSScriptRoot 'Tests.cs'
foreach ($platform in 'anycpu', 'x86') {
    $testExe = Join-Path $PSScriptRoot "Tests-$platform.exe"
    & $compiler /nologo /target:exe "/platform:$platform" /main:Tests /codepage:65001 "/out:$testExe" $source $testSource
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'Test failed' }
}
