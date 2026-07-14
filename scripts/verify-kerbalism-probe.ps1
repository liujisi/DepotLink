[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$artifactRoot = Join-Path $repoRoot 'artifacts\Kerbalism'
$dll = Join-Path $artifactRoot "$Configuration\DepotLinkKerbalism.dll"
if (-not (Test-Path -LiteralPath $dll)) { throw "Build output is missing: $dll" }

$stageRoot = Join-Path $artifactRoot 'package'
if (Test-Path -LiteralPath $stageRoot) { Remove-Item -LiteralPath $stageRoot -Recurse -Force }
$runtimeSource = Join-Path $repoRoot 'GameData\DepotLinkKerbalism'
$runtimeDestination = Join-Path $stageRoot 'GameData\DepotLinkKerbalism'
New-Item -ItemType Directory -Path $runtimeDestination -Force | Out-Null
Copy-Item -Path (Join-Path $runtimeSource '*') -Destination $runtimeDestination -Recurse -Force
$pluginDestination = Join-Path $runtimeDestination 'Plugins'
New-Item -ItemType Directory -Path $pluginDestination -Force | Out-Null
Copy-Item -LiteralPath $dll -Destination (Join-Path $pluginDestination 'DepotLinkKerbalism.dll') -Force

$forbiddenNames = @(
    'Assembly-CSharp.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
    'UnityEngine.IMGUIModule.dll', 'DepotLink.dll', 'Kerbalism.dll', '0Harmony.dll',
    'DepotLinkKerbalism.pdb')
$files = Get-ChildItem -LiteralPath $stageRoot -Recurse -File
$forbidden = $files | Where-Object {
    $_.Extension -in @('.pdb', '.mdb', '.cs', '.sln', '.csproj', '.log') -or $_.Name -in $forbiddenNames
}
if ($forbidden) { throw ('Forbidden package files: ' + (($forbidden | Select-Object -ExpandProperty FullName) -join ', ')) }

$invalid = $files | Where-Object { $_.Extension -notin @('.cfg', '.dll') }
if ($invalid) { throw ('Unexpected package files: ' + (($invalid | Select-Object -ExpandProperty FullName) -join ', ')) }

$manifest = $files | ForEach-Object { $_.FullName.Substring($stageRoot.Length + 1) } | Sort-Object
$manifest | Set-Content -LiteralPath (Join-Path $artifactRoot 'package-manifest.txt')
$stagedDll = Join-Path $pluginDestination 'DepotLinkKerbalism.dll'
$hash = Get-FileHash -LiteralPath $stagedDll -Algorithm SHA256
Write-Output "Package staged at $stageRoot"
Write-Output "DepotLinkKerbalism.dll SHA256 $($hash.Hash)"
$manifest
