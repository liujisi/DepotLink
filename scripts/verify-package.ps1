[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$artifactRoot = Join-Path $repoRoot 'artifacts'
$stageRoot = Join-Path $artifactRoot 'package'
$expectedStageRoot = Join-Path $repoRoot 'artifacts\package'
if ($stageRoot -ne $expectedStageRoot) { throw "Unexpected package staging path: $stageRoot" }

$dll = Join-Path $artifactRoot "$Configuration\DepotLink.dll"
if (-not (Test-Path -LiteralPath $dll)) { throw "Build output is missing: $dll" }

if (Test-Path -LiteralPath $stageRoot) {
    Remove-Item -LiteralPath $stageRoot -Recurse -Force
}
$runtimeSource = Join-Path $repoRoot 'GameData\DepotLink'
$runtimeDestination = Join-Path $stageRoot 'GameData\DepotLink'
New-Item -ItemType Directory -Path $runtimeDestination | Out-Null
Copy-Item -Path (Join-Path $runtimeSource '*') -Destination $runtimeDestination -Recurse -Force
$pluginDestination = Join-Path $runtimeDestination 'Plugins'
New-Item -ItemType Directory -Path $pluginDestination | Out-Null
Copy-Item -LiteralPath $dll -Destination (Join-Path $pluginDestination 'DepotLink.dll') -Force

$forbiddenNames = @('Assembly-CSharp.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll', 'UnityEngine.IMGUIModule.dll')
$files = Get-ChildItem -LiteralPath $stageRoot -Recurse -File
$forbidden = $files | Where-Object { $_.Extension -in @('.pdb', '.mdb', '.cs', '.sln', '.csproj', '.log') -or $_.Name -in $forbiddenNames }
if ($forbidden) { throw ('Forbidden package files: ' + (($forbidden | Select-Object -ExpandProperty FullName) -join ', ')) }

$manifest = $files | ForEach-Object { $_.FullName.Substring($stageRoot.Length + 1) } | Sort-Object
$manifest | Set-Content -LiteralPath (Join-Path $artifactRoot 'package-manifest.txt')
$hash = Get-FileHash -LiteralPath (Join-Path $pluginDestination 'DepotLink.dll') -Algorithm SHA256
Write-Output "Package staged at $stageRoot"
Write-Output "DepotLink.dll SHA256 $($hash.Hash)"
$manifest
