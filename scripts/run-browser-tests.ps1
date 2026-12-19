param([string]$EdgePath)

$ErrorActionPreference = 'Stop'
if (-not $EdgePath) {
    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft\Edge\Application\msedge.exe'),
        (Join-Path $env:ProgramFiles 'Microsoft\Edge\Application\msedge.exe'),
        (Join-Path $env:LOCALAPPDATA 'Microsoft\Edge\Application\msedge.exe')
    )
    $EdgePath = $candidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (-not $EdgePath -or -not (Test-Path -LiteralPath $EdgePath -PathType Leaf)) {
    throw 'Microsoft Edge was not found. Pass its executable path with -EdgePath.'
}

$previousEdge = $env:WAREHOUSE_TEST_EDGE
try {
    $env:WAREHOUSE_TEST_EDGE = (Resolve-Path -LiteralPath $EdgePath).Path
    $project = Join-Path $PSScriptRoot '..\tests\PharmacyWarehouse.Api.Tests\PharmacyWarehouse.Api.Tests.csproj'
    dotnet test $project -c Release --nologo --filter 'FullyQualifiedName~BrowserSmokeTests'
    if ($LASTEXITCODE -ne 0) { throw "Browser tests exited with code $LASTEXITCODE." }
}
finally {
    $env:WAREHOUSE_TEST_EDGE = $previousEdge
}
