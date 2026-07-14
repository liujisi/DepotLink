[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$KspRoot,
    [string]$MSBuildPath,
    [switch]$RunTests = $true
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'common.ps1')
$resolvedKspRoot = Resolve-DepotLinkKspRoot -KspRoot $KspRoot
$msbuild = Resolve-DepotLinkMsBuild -MSBuildPath $MSBuildPath

& $msbuild (Join-Path $repoRoot 'DepotLink.sln') /m /restore /nologo "/p:Configuration=$Configuration" "/p:KspRoot=$resolvedKspRoot"
if ($LASTEXITCODE -ne 0) { throw "DepotLink $Configuration build failed with exit code $LASTEXITCODE." }

if ($RunTests) {
    $testExecutables = @(
        @{ Name = 'foundation'; Path = Join-Path $repoRoot "artifacts\Tests\$Configuration\DepotLink.Foundation.Tests.exe" },
        @{ Name = 'core'; Path = Join-Path $repoRoot "artifacts\CoreTests\$Configuration\DepotLink.Core.Tests.exe" },
        @{ Name = 'runtime'; Path = Join-Path $repoRoot "artifacts\RuntimeTests\$Configuration\DepotLink.Runtime.Tests.exe" },
        @{ Name = 'UI'; Path = Join-Path $repoRoot "artifacts\Tests\$Configuration\UI\DepotLink.UI.Tests.exe" }
    )

    foreach ($test in $testExecutables) {
        if (-not (Test-Path -LiteralPath $test.Path)) { throw "Test executable was not produced: $($test.Path)" }
        & $test.Path
        if ($LASTEXITCODE -ne 0) { throw "DepotLink $($test.Name) tests failed with exit code $LASTEXITCODE." }
    }

    & (Join-Path $repoRoot 'tests\DepotLink.Content.Tests\Verify-Content.ps1') -KspRoot $resolvedKspRoot
    if ($LASTEXITCODE -ne 0) { throw "DepotLink content tests failed with exit code $LASTEXITCODE." }
}
