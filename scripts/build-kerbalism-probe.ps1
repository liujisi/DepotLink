[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$KspRoot,
    [string]$MSBuildPath,
    [switch]$RunTests
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'common.ps1')
$resolvedKspRoot = Resolve-DepotLinkKspRoot -KspRoot $KspRoot
$msbuild = Resolve-DepotLinkMsBuild -MSBuildPath $MSBuildPath

$coreDll = Join-Path $repoRoot "artifacts\$Configuration\DepotLink.dll"
$kerbalismDll = Join-Path $resolvedKspRoot 'GameData\Kerbalism\Kerbalism.dll'
$harmonyDll = Join-Path $resolvedKspRoot 'GameData\000_Harmony\0Harmony.dll'
foreach ($dependency in @($coreDll, $kerbalismDll, $harmonyDll)) {
    if (-not (Test-Path -LiteralPath $dependency)) { throw "Required dependency is missing: $dependency" }
}

$project = Join-Path $repoRoot 'src\DepotLinkKerbalism\DepotLinkKerbalism.csproj'
& $msbuild $project /m /restore /nologo "/p:Configuration=$Configuration" "/p:KspRoot=$resolvedKspRoot" "/p:DepotLinkDll=$coreDll" "/p:KerbalismDll=$kerbalismDll" "/p:HarmonyDll=$harmonyDll"
if ($LASTEXITCODE -ne 0) { throw "DepotLinkKerbalism $Configuration build failed with exit code $LASTEXITCODE." }

if ($RunTests) {
    $testProject = Join-Path $repoRoot 'tests\DepotLinkKerbalism.Probe.Tests\DepotLinkKerbalism.Probe.Tests.csproj'
    & $msbuild $testProject /m /restore /nologo "/p:Configuration=$Configuration" "/p:KspRoot=$resolvedKspRoot"
    if ($LASTEXITCODE -ne 0) { throw "DepotLinkKerbalism production tests build failed with exit code $LASTEXITCODE." }
    $testExe = Join-Path $repoRoot "artifacts\KerbalismTests\$Configuration\DepotLinkKerbalism.Tests.exe"
    if (-not (Test-Path -LiteralPath $testExe)) { throw "Production test executable was not produced: $testExe" }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "DepotLinkKerbalism production tests failed with exit code $LASTEXITCODE." }
}

$output = Join-Path $repoRoot "artifacts\Kerbalism\$Configuration\DepotLinkKerbalism.dll"
if (-not (Test-Path -LiteralPath $output)) { throw "Companion output was not produced: $output" }
$hash = Get-FileHash -LiteralPath $output -Algorithm SHA256
Write-Output "DepotLinkKerbalism $Configuration output: $output"
Write-Output "DepotLinkKerbalism.dll SHA256 $($hash.Hash)"
