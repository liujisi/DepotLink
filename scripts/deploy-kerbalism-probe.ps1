[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [string]$KspRoot
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'common.ps1')
$resolvedKspRoot = Resolve-DepotLinkKspRoot -KspRoot $KspRoot

$running = Get-Process -Name 'KSP_x64' -ErrorAction SilentlyContinue
if ($running) { throw 'Refusing deployment while KSP_x64 is running.' }

$verify = Join-Path $repoRoot 'scripts\verify-kerbalism-probe.ps1'
& $verify -Configuration $Configuration

$packageRoot = Join-Path $repoRoot 'artifacts\Kerbalism\package\GameData\DepotLinkKerbalism'
$sourceDll = Join-Path $repoRoot "artifacts\Kerbalism\$Configuration\DepotLinkKerbalism.dll"
$stagedDll = Join-Path $packageRoot 'Plugins\DepotLinkKerbalism.dll'
if (-not (Test-Path -LiteralPath $stagedDll)) { throw "Staged companion DLL is missing: $stagedDll" }
$sourceHash = (Get-FileHash -LiteralPath $sourceDll -Algorithm SHA256).Hash
$stagedHash = (Get-FileHash -LiteralPath $stagedDll -Algorithm SHA256).Hash
if ($sourceHash -ne $stagedHash) { throw "Companion DLL hash mismatch: source=$sourceHash staged=$stagedHash" }

$destination = Join-Path $resolvedKspRoot 'GameData\DepotLinkKerbalism'
New-Item -ItemType Directory -Path $destination -Force | Out-Null
Copy-Item -Path (Join-Path $packageRoot '*') -Destination $destination -Recurse -Force
Write-Output "Deployed DepotLinkKerbalism $Configuration to $destination"
Write-Output "DepotLinkKerbalism.dll SHA256 $sourceHash"
